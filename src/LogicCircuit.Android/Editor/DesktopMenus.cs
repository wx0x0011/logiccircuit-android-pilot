// SPDX-License-Identifier: GPL-3.0-only
using Android.App;
using Android.Content;
using Android.Views;
using Android.Widget;
using LogicCircuit.Editor;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace LogicCircuit.AndroidPilot;

internal sealed record DesktopMenuEntry(string Label, string? Command = null, Action? Execute = null,
    bool Enabled = true, string? Shortcut = null, IReadOnlyList<DesktopMenuEntry>? Children = null)
{
    internal static DesktopMenuEntry Divider { get; } = new("", Enabled: false);
    internal bool IsDivider => ReferenceEquals(this, Divider);
    internal string DisplayLabel => Command switch
    {
        "CommandOpenRecent" => Label, // The document name belongs to the user.
        null when Children != null => SubmenuLabel(Label),
        null => Label,
        "CommandNew" => UiLanguage.Key("CommandFileNew", Label),
        "CommandOpen" => UiLanguage.Key("CommandFileOpen", Label),
        "CommandSave" => UiLanguage.Key("CommandFileSave", Label),
        "CommandSaveAs" => UiLanguage.Key("CommandFileSaveAs", Label),
        "CommandImport" => UiLanguage.Key("CommandFileFileImport", Label),
        "CommandExportImage" => UiLanguage.Key("CommandFileExportImage", Label),
        "CommandExportHdl" => UiLanguage.Key("CommandFileExportHdl", Label),
        "CommandClose" => UiLanguage.Key("CommandFileClose", Label),
        "CommandUndo" => UiLanguage.Key("CommandEditUndo", Label),
        "CommandRedo" => UiLanguage.Key("CommandEditRedo", Label),
        "CommandCut" => UiLanguage.Key("CommandEditCut", Label),
        "CommandCopy" => UiLanguage.Key("CommandEditCopy", Label),
        "CommandPaste" => UiLanguage.Key("CommandEditPaste", Label),
        "CommandDelete" => UiLanguage.Key("CommandEditDelete", Label),
        "CommandSelectAll" => UiLanguage.Key("CommandEditSelectAll", Label),
        "CommandSelectAllWires" => UiLanguage.Key("CommandEditSelectAllWires", Label),
        "CommandSelectFreeWires" => UiLanguage.Key("CommandEditSelectFreeWires", Label),
        "CommandSelectHiddenWires" => UiLanguage.Key("CommandEditSelectHiddenWires", Label),
        "CommandSelectFloatingSymbols" => UiLanguage.Key("CommandEditSelectFloatingSymbols", Label),
        "CommandSelectAllButWires" => UiLanguage.Key("CommandEditSelectAllButWires", Label),
        "CommandUnselectAllWires" => UiLanguage.Key("CommandEditUnselectAllWires", Label),
        "CommandUnselectAllButWires" => UiLanguage.Key("CommandEditUnselectAllButWires", Label),
        "CommandSelectAllProbes" => UiLanguage.Key("CommandEditSelectAllProbes", Label),
        "CommandSelectAllProbesWithWire" => UiLanguage.Key("CommandEditSelectAllProbesWithWire", Label),
        "CommandRotateLeft" => UiLanguage.Key("CommandEditRotateLeft", Label),
        "CommandRotateRight" => UiLanguage.Key("CommandEditRotateRight", Label),
        "CommandFind" => UiLanguage.Key("CommandEditFind", Label),
        "CommandPower" => UiLanguage.Key("CommandCircuitPower", Label),
        "CommandReport" => UiLanguage.Key("CommandToolsReport", Label),
        "CommandOscilloscope" => UiLanguage.Key("CommandToolsOscilloscope", Label),
        "CommandIronPython" => UiLanguage.Key("CommandToolsIronPython", Label),
        "CommandOptions" => UiLanguage.Key("CommandToolsOptions", Label),
        "CommandHelp" => UiLanguage.Key("CommandHelpView", Label),
        "CommandAbout" => UiLanguage.Key("CommandHelpAbout", Label),
        _ => UiLanguage.Key(Command, Label)
    };

    internal static string SubmenuLabel(string label) =>
        UiLanguage.Key(label == "Open Recent" ? "CommandFileOpenRecent" : "MenuHeader" + label, label);
}

public sealed partial class MainActivity {
    private PopupMenu? desktopPopup;
    private IReadOnlyList<DesktopMenuEntry> BuildDesktopMenu(string menuName)
    {
        bool editing = simulation == null;
        var divider = DesktopMenuEntry.Divider;
        static DesktopMenuEntry Command(string id, string label, Action execute, bool enabled = true, string? shortcut = null) =>
            new(label, "Command" + id, execute, enabled, shortcut);
        static DesktopMenuEntry Submenu(string label, IReadOnlyList<DesktopMenuEntry> items) =>
            new(label, Enabled: items.Count != 0, Children: items);

        switch (menuName)
        {
            case "File":
                var recent = RecentDocuments().Select(entry =>
                    Command("OpenRecent", entry.Name, () => RequestReplace("recent:" + entry.Uri))).ToArray();
                bool exportable = VisibleSheet.Elements.Count > 0 || VisibleSheet.Wires.Count > 0;
                return [
                    Command("New", "New", () => RequestReplace("new"), shortcut: "Ctrl+N"),
                    Command("Open", "Open", () => RequestReplace("open"), shortcut: "Ctrl+O"),
                    Submenu("Open Recent", recent),
                    divider,
                    Command("Save", "Save", () => Save(false), shortcut: "Ctrl+S"),
                    Command("SaveAs", "Save As...", () => Save(true)),
                    divider,
                    Command("Import", "Import...", PickSubcircuitProject, editing),
                    Command("ExportImage", "Export Image", () => instruments.DesktopExportImage(document, VisibleSheet.Id, simulation), exportable),
                    Command("ExportHdl", "Export HDL...", ChooseHdlFormat, exportable),
                    divider,
                    Command("Close", "Exit", () => RequestReplace("exit"), shortcut: "Alt+F4")
                ];
            case "Edit":
                var selection = canvas.SelectedIds.ToHashSet();
                bool hasSelection = editing && selection.Count > 0;
                var selectedElements = Sheet.Elements.Where(e => selection.Contains(e.Id)).ToArray();
                var wires = Sheet.Wires.Select(w => w.Id);
                var elements = Sheet.Elements.Select(e => e.Id);
                bool rotatable = editing && selection.Count == 1 && selectedElements.Length == 1;
                bool horizontal = editing && CanAlignDesktop(selectedElements, true);
                bool vertical = editing && CanAlignDesktop(selectedElements, false);
                return [
                    Command("Undo", "Undo", () => UndoOrRedo(undo, redo), editing && undo.Count != 0, "Ctrl+Z"),
                    Command("Redo", "Redo", () => UndoOrRedo(redo, undo), editing && redo.Count != 0, "Ctrl+Y"),
                    divider,
                    Command("Cut", "Cut", () => CopySelected(true), hasSelection, "Ctrl+X"),
                    Command("Copy", "Copy", () => CopySelected(false), hasSelection, "Ctrl+C"),
                    Command("Paste", "Paste", PasteAtPoint, editing && clipboard != null, "Ctrl+V"),
                    Command("Delete", "Delete", DeleteSelection, hasSelection, "Delete"),
                    divider,
                    Submenu("Select", [
                        Command("SelectAll", "Select All", () => SelectObjects(elements.Concat(wires)), editing, "Ctrl+A"),
                        Command("SelectAllWires", "Select All Wires", () => SelectObjects(wires), editing),
                        Command("SelectFreeWires", "Select Free Wires", () => SelectObjects(FreeWires()), editing),
                        Command("SelectHiddenWires", "Select Hidden Wires", () => SelectObjects(HiddenWires()), editing),
                        Command("SelectFloatingSymbols", "Select Floating Symbols", () => SelectObjects(FloatingSymbols()), editing),
                        Command("SelectAllButWires", "Select All But Wires", () => SelectObjects(elements), editing),
                        Command("UnselectAllWires", "Unselect All Wires", () => SelectObjects(selection.Except(wires), true), hasSelection),
                        Command("UnselectAllButWires", "Unselect All But Wires", () => SelectObjects(selection.Intersect(wires), true), hasSelection),
                        divider,
                        Command("SelectAllProbes", "Select All Probes", () => SelectObjects(ProbeIds(false)), editing),
                        Command("SelectAllProbesWithWire", "Select All Probes and Connected Wire", () => SelectObjects(ProbeIds(true)), editing)
                    ]),
                    divider,
                    Submenu("Rotate", [
                        Command("RotateLeft", "Rotate Left", () => RotateDesktop(selectedElements, 3), rotatable, "Ctrl+L"),
                        Command("RotateRight", "Rotate Right", () => RotateDesktop(selectedElements, 1), rotatable, "Ctrl+R")
                    ]),
                    Submenu("Align", [
                        Command("AlignTop", "Align Top", () => AlignDesktop(selectedElements, true, -1), horizontal),
                        Command("AlignMiddle", "Align Middle Horizontally", () => AlignDesktop(selectedElements, true, 0), horizontal),
                        Command("AlignBottom", "Align Bottom", () => AlignDesktop(selectedElements, true, 1), horizontal),
                        divider,
                        Command("AlignLeft", "Align Left", () => AlignDesktop(selectedElements, false, -1), vertical),
                        Command("AlignCenter", "Align Center Vertically", () => AlignDesktop(selectedElements, false, 0), vertical),
                        Command("AlignRight", "Align Right", () => AlignDesktop(selectedElements, false, 1), vertical)
                    ])
                ];
            case "Circuit":
                return [
                    Command("CircuitProject", "Project", ProjectProperties, editing),
                    Command("CircuitCurrent", "Logical Circuit", SheetProperties, editing),
                    Command("CircuitNew", "New Logical Circuit", () => NameDialog(UiLanguage.Key("CommandCircuitNew", "New Logical Circuit"), "", name => Edit(() =>
                    {
                        document.ActiveSheet = document.AddSheet(name);
                        canvas.SelectedId = null;
                    })), editing),
                    Command("CircuitDelete", "Delete Current Circuit", () => ConfirmDeletion(FormatUiText("Delete “{0}”?",Sheet.Name),
                        () => Edit(() => document.DeleteSheet(Sheet.Id))), editing && document.Sheets.Count > 1),
                    Command("CircuitUsage", "Used By...", ShowCircuitUsage, editing),
                    Command("Find", "Find", SearchDialog, editing, "Ctrl+F"),
                    divider,
                    Command("TruthTable", "Truth Table", ShowDesktopTruth, shortcut: "Ctrl+T"),
                    Command("Power", "Switch Power", RunOrStop, shortcut: "Ctrl+W")
                ];
            case "Tools":
                return [
                    Command("Report", "Project Report", ShowDesktopReport),
                    Command("Oscilloscope", "Oscilloscope", () => instruments.OpenDesktopProbeScope(simulation!), instruments.CanOpenDesktopScope(simulation)),
                    Command("IronPython", "IronPython Console", () => ScriptConsoleActivity.Open(this, document)),
                    Command("Options", "Options", DesktopOptions)
                ];
            case "Help":
                return [
                    Command("Help", "View Help", ShowDesktopHelp, shortcut: "F1"),
                    divider,
                    Command("About", "About", () => Message(UiLanguage.Key("TitleAbout","About"), FormatUiText("LogicCircuit for Android {0}",
                        (PackageManager?.GetPackageInfo(PackageName!, global::Android.Content.PM.PackageManager.PackageInfoFlags.Of(0L))?.VersionName ?? "")) +
                        "\n\nAndroid port: GNU GPL v3.0 only (GPL-3.0-only)" +
                        "\nCopyright (C) 2026 Rui and the Android port contributors." +
                        "\nNo warranty. Redistribution is permitted under GPL v3.0." +
                        "\nhttps://www.gnu.org/licenses/gpl-3.0.html" +
                        "\n\n" + UiLanguage.Text("Desktop LogicCircuit by LogicCircuit.org.") + "\nApache License 2.0 · aec3418"))
                ];
            default:
                return [];
        }
    }


    private sealed record RecentDocument(string Name,string Uri);
    private RecentDocument[] RecentDocuments() {
        var settings=GetPreferences(FileCreationMode.Private)!;
        var result=new List<RecentDocument>();
        for(int i=0;i<12;i++) {
            string? uri=settings.GetString("recent-uri-"+i,null);
            if(string.IsNullOrWhiteSpace(uri))break;
            result.Add(new RecentDocument(settings.GetString("recent-name-"+i,null)??uri,uri));
        }
        return result.ToArray();
    }
    private void RememberRecent(string uri) {
        var recent=RecentDocuments().Where(x=>x.Uri!=uri).Prepend(new RecentDocument(document.Name,uri)).Take(12).ToArray();
        var settings=GetPreferences(FileCreationMode.Private)!.Edit()!;
        for(int i=0;i<recent.Length;i++) {
            settings.PutString("recent-name-"+i,recent[i].Name);
            settings.PutString("recent-uri-"+i,recent[i].Uri);
        }
        settings.Apply();
    }

    private void CopySelected(bool cut) {
        var ids=canvas.SelectedIds.ToArray();
        if(simulation!=null || ids.Length==0)return;
        clipboard=Sheet.CopySelection(ids);
        if(cut) DeleteSelection();
        Notify(cut
            ? (ids.Length==1 ? UiLanguage.Text("Cut 1 object.") : FormatUiText("Cut {0} objects.",ids.Length))
            : (ids.Length==1 ? UiLanguage.Text("Copied 1 object.") : FormatUiText("Copied {0} objects.",ids.Length)));
    }
    private void PasteAtPoint() {
        if(simulation!=null || clipboard==null)return;
        placingKind=null;placingSheet=null;pasting=true;
        canvas.SetSelection([]);SetTool(CanvasTool.Place);
    }
    private void SelectObjects(IEnumerable<Guid> ids,bool replace=false) {
        if(simulation!=null)return;
        var result=(replace ? ids : canvas.SelectedIds.Concat(ids)).Distinct().ToArray();
        SetTool(CanvasTool.Select);canvas.SetSelection(result);RefreshControls();
    }
    private IEnumerable<Guid> FreeWires() {
        var ends=Sheet.Wires.SelectMany(w=>new[]{w.A,w.B}).Concat(Sheet.Elements.SelectMany(CircuitGeometry.Pins).Select(p=>p.Point))
            .GroupBy(p=>p).Where(g=>g.Count()==1).Select(g=>g.Key).ToHashSet();
        return Sheet.Wires.Where(w=>ends.Contains(w.A)||ends.Contains(w.B)).Select(w=>w.Id);
    }
    private IEnumerable<Guid> FloatingSymbols() {
        var ends=Sheet.Wires.SelectMany(w=>new[]{w.A,w.B}).ToHashSet();
        return Sheet.Elements.Where(e=>CircuitGeometry.Pins(e).Any(pin=>!ends.Contains(pin.Point))).Select(e=>e.Id);
    }
    private IEnumerable<Guid> ProbeIds(bool withWire) {
        var probes=Sheet.Elements.Where(e=>e.Kind=="Probe").ToArray();
        var ids=probes.Select(e=>e.Id);
        if(!withWire)return ids;
        var pins=probes.SelectMany(CircuitGeometry.Pins).Select(p=>p.Point).ToHashSet();
        return ids.Concat(Sheet.Wires.Where(w=>pins.Contains(w.A)||pins.Contains(w.B)).Select(w=>w.Id));
    }
    private IEnumerable<Guid> HiddenWires() {
        var wires=Sheet.Wires;
        var ends=wires.SelectMany(w=>new[]{w.A,w.B}).ToLookup(p=>p);
        var bounds=Sheet.Elements.Where(e=>e.Kind!="TextNote").Select(CircuitGeometry.Bounds).ToArray();
        var hidden=new HashSet<Guid>();
        static decimal Distance(CircuitWire w)=>Math.Abs((decimal)w.A.X-w.B.X)+Math.Abs((decimal)w.A.Y-w.B.Y);
        static (long X,long Y,decimal Offset) Line(CircuitWire w) {
            long dx=(long)w.B.X-w.A.X,dy=(long)w.B.Y-w.A.Y;
            long a=Math.Abs(dx),b=Math.Abs(dy);
            while(b!=0)(a,b)=(b,a%b);
            if(a==0)return (0,0,0);
            if(dx<0 || dx==0 && dy<0)a=-a;
            dx/=a;dy/=a;
            return (dx,dy,(decimal)dx*w.A.Y-(decimal)dy*w.A.X);
        }
        static bool Within(CircuitBounds b,GridPoint p,int inset)=>p.X>=(long)b.X+inset && p.X<=(long)b.X+b.Width-inset &&
            p.Y>=(long)b.Y+inset && p.Y<=(long)b.Y+b.Height-inset;
        // Only collinear segments can obscure one another. Group before comparing long drawings.
        foreach(var group in wires.GroupBy(Line)) {
          var sameLine=group.ToArray();
          for(int i=0;i<sameLine.Length;i++) {
            var w=sameLine[i];
            if(hidden.Contains(w.Id))continue;
            for(int j=i+1;j<sameLine.Length;j++) {
                var v=sameLine[j];
                if(hidden.Contains(v.Id))continue;
                bool horizontal=w.A.X!=w.B.X;
                int Axis(GridPoint p)=>horizontal?p.X:p.Y;
                int lo=Math.Max(Math.Min(Axis(w.A),Axis(w.B)),Math.Min(Axis(v.A),Axis(v.B)));
                int hi=Math.Min(Math.Max(Axis(w.A),Axis(w.B)),Math.Max(Axis(v.A),Axis(v.B)));
                if(lo>hi)continue;
                if(lo==hi && ends[Axis(w.A)==lo?w.A:w.B].Count()>2)continue;
                if(lo<hi && Distance(w)<Distance(v)){hidden.Add(w.Id);break;}
                hidden.Add(v.Id);
            }
            if(bounds.Any(b=>Within(b,w.A,1)||Within(b,w.B,1)||Within(b,w.A,0)&&Within(b,w.B,0)))hidden.Add(w.Id);
          }
        }
        return hidden;
    }

    private void RotateDesktop(CircuitElement[] elements,int turns) => Edit(()=>{
        foreach(var element in elements)for(int n=0;n<turns;n++)Sheet.Rotate(element.Id);
    });
    private static bool CanAlignDesktop(CircuitElement[] elements,bool horizontal) {
        if(elements.Length<2)return false;
        var ranges=elements.Select(CircuitGeometry.Bounds)
            .Select(b=>horizontal ? (start:b.X,end:(long)b.X+b.Width) : (start:b.Y,end:(long)b.Y+b.Height))
            .OrderBy(x=>x.start).ToArray();
        for(int i=1;i<ranges.Length;i++)if(ranges[i-1].end>ranges[i].start)return false;
        return true;
    }
    private void AlignDesktop(CircuitElement[] elements,bool horizontal,int position) => Edit(()=>{
        if(!CanAlignDesktop(elements,horizontal))return;
        var points=elements.Select(e=>{
            var b=CircuitGeometry.Bounds(e);
            long size=horizontal?b.Height:b.Width, origin=horizontal?b.Y:b.X;
            return (element:e,point:origin+(position<0?0:position==0?size/2:size));
        }).ToArray();
        long target=position<0?points.Min(p=>p.point):position>0?points.Max(p=>p.point):
            (long)Math.Round(points.Average(p=>p.point),MidpointRounding.AwayFromZero);
        foreach(var (e,point) in points) {
            int delta=checked((int)(target-point));
            if(delta!=0)Sheet.Move(e.Id,new GridPoint(checked(e.Position.X+(horizontal?0:delta)),checked(e.Position.Y+(horizontal?delta:0))));
        }
    });
    private void ShowCircuitUsage() {
        var hits=document.Sheets.SelectMany(s=>s.Elements.Where(e=>e.Kind=="Subcircuit" && e.DefinitionId==Sheet.Id)
            .Select(e=>(s,e))).ToArray();
        if(hits.Length==0){Message(UiLanguage.Key("TitleCircuitUsage","Logical Circuit Usage"),UiLanguage.Key("TitleName","Name:")+" "+Sheet.Name+"\n\n"+UiLanguage.Key("MessageNotUsed","This logical circuit is not used anywhere."));return;}
        Menu(UiLanguage.Key("TitleCircuitUsage","Logical Circuit Usage"),hits.Select(hit=>(hit.s.Name+"  ("+hit.e.Position.X+", "+hit.e.Position.Y+")",
            (Action)(()=>{SelectSheet(hit.s);canvas.Reveal(hit.e.Id);}))).ToList(), UiLanguage.Key("TitleName","Name:")+" "+Sheet.Name);
    }
    private void ShowDesktopReport() {
        var counts=new Dictionary<Guid,Dictionary<string,BigInteger>>();
        var active=new HashSet<Guid>();
        Dictionary<string,BigInteger> Tally(CircuitSheet sheet) {
            if(counts.TryGetValue(sheet.Id,out var known))return known;
            if(active.Count>=256 || !active.Add(sheet.Id))throw new InvalidDataException(UiLanguage.Text("The circuit hierarchy is too deep or contains a recursive reference."));
            var tally=new Dictionary<string,BigInteger>();
            foreach(var part in sheet.Elements) {
                if(part.Kind=="Subcircuit" && document.FindSheet(part.DefinitionId) is {} child)
                    foreach(var pair in Tally(child))tally[pair.Key]=tally.GetValueOrDefault(pair.Key)+pair.Value;
                else if(part.Kind is not ("InputPin" or "OutputPin" or "TextNote")) {
                    string kind=part.Kind is "And" or "Or" or "Xor" or "Not" ? part.Label : part.Kind;
                    tally[kind]=tally.GetValueOrDefault(kind)+1;
                }
            }
            active.Remove(sheet.Id);counts.Add(sheet.Id,tally);
            return tally;
        }
        var root=simulation?.RootInstance.Sheet ?? Sheet;
        var inventory=Tally(root);
        int categories=document.Sheets.Select(s=>s.GetProperty("Category")).Distinct().Count();
        long projectParts=document.Sheets.Sum(s=>(long)s.Elements.Count(e=>e.Kind!="TextNote"));
        long projectWires=document.Sheets.Sum(s=>(long)s.Wires.Count);
        var report=new StringBuilder().AppendLine(document.Name);
        string description=document.GetProperty("Note");
        if(!string.IsNullOrWhiteSpace(description))report.AppendLine(description);
        report.AppendLine(FormatUiText("Logical circuits: {0} · Categories: {1}\nComponents: {2} · Wire segments: {3}",document.Sheets.Count,categories,projectParts,projectWires))
            .AppendLine().AppendLine(root.Name)
            .AppendLine(FormatUiText("Components: {0} · Wire segments: {1}",root.Elements.Count(e=>e.Kind!="TextNote"),root.Wires.Count))
            .AppendLine(FormatUiText("Distinct logical circuits in this hierarchy: {0}",counts.Count)).AppendLine();
        foreach(var pair in inventory.OrderBy(p=>p.Key,StringComparer.CurrentCulture))
            report.Append(pair.Key).Append("    ").AppendLine(pair.Value.ToString(CultureInfo.InvariantCulture));
        Message(UiLanguage.Key("CommandToolsReport", "Project Report"),report.ToString().TrimEnd());
    }
    private void ToggleClock() {automaticClock=!automaticClock;ScheduleClock();}
    private void ShowAndroidTools()
    {
        if (busy) return;
        var tools = new List<(string,Action)>();
        if (simulation == null) tools.Add((UiLanguage.Text("Touch editing"), ShowTouchEditing));
        tools.Add((UiLanguage.Text("Simulation"), ShowSimulationTools));
        tools.Add((UiLanguage.Text("Workspace"), ShowWorkspaceTools));
        tools.Add((UiLanguage.Text("Examples"), ExamplesMenu));
        tools.Add((UiLanguage.Text("Core Checks"), () => StartActivity(typeof(CoreChecksActivity))));
        Menu(UiLanguage.Text("Android tools"), tools);
    }

    private void ShowTouchEditing()
    {
        if (simulation != null) return;
        var actions = new List<(string,Action)>
        {
            (UiLanguage.Text("Selection Tool"), () => SetTool(CanvasTool.Select)),
            (UiLanguage.Text("Rectangle Selection"), () => SetTool(CanvasTool.Marquee)),
            (UiLanguage.Text("Wire Tool"), () => SetTool(CanvasTool.Wire)),
            (UiLanguage.Text("Place Component…"), Palette)
        };
        if (canvas.SelectedIds.Count > 0)
        {
            actions.Add((UiLanguage.Text("Properties…"), Properties));
            actions.Add((UiLanguage.Text("Clear Selection"), () => SelectObjects([], true)));
        }
        Menu(UiLanguage.Text("Touch editing"), actions);
    }

    private void ShowSimulationTools()
    {
        var actions = new List<(string,Action)> { (UiLanguage.Text("Logical Circuits…"), ShowActiveCircuitBrowser) };
        if (simulation != null)
            actions.Add((UiLanguage.Text("Clock Step"), () => { simulation?.Tick(); SignalsChanged(); }));
        actions.Add(((automaticClock ? "✓  " : "") + UiLanguage.Text("Automatic Clock"), ToggleClock));
        actions.Add((UiLanguage.Text("Signal table"), () => instruments.DesktopTruth(document, VisibleSheet.Id)));
        if (simulation != null)
            actions.Add((UiLanguage.Text("Current circuit waveforms"), () => instruments.DesktopScope(document, VisibleSheet.Id, simulation)));
        Menu(UiLanguage.Text("Simulation"), actions);
    }

    private void ShowWorkspaceTools() => Menu(UiLanguage.Text("Workspace"), new (string,Action)[]
    {
        (UiLanguage.Text("Project Panel"), ToggleProjectPane),
        (UiLanguage.Text("Zoom to Fit"), () => canvas.FitToContent()),
        (UiLanguage.Text("Zoom In"), () => canvas.ZoomBy(1.25f)),
        (UiLanguage.Text("Zoom Out"), () => canvas.ZoomBy(.8f)),
        (UiLanguage.Text("Screen orientation…"), DesktopOptions)
    });

    private void ShowDesktopHelp() => Message(UiLanguage.Text("LogicCircuit Help"),
        UiLanguage.Text("To create or open a project, tap File. Select a component in the Project panel and tap the grid to place it. Drag a component to move it.") + "\n\n" +
        UiLanguage.Text("With the Selection Tool active, tap an empty spot, then touch and drag to select a rectangle. Touch and hold a selected component or wire to change its settings or delete it. Choose Edit → Undo to undo the change.") + "\n\n" +
        UiLanguage.Text("Drag from a pin to draw a wire. To add another segment, drag from the open circle at its free end. With the Wire Tool, you can also tap the starting point, each bend, and the destination.") + "\n\n" +
        UiLanguage.Text("Drag an empty area with one finger to pan. Pinch with two fingers to zoom. Open Tools → Options to change screen orientation. Tap Android tools… in Options, or touch and hold Tools, to find touch tools, step the clock, open examples, or run checks.") + "\n\n" +
        UiLanguage.Text("Choose Circuit → Switch Power to start or stop the simulation. While it runs, tap buttons to operate them or open Tools → Oscilloscope to view probe waveforms."));

    private void ShowDesktopTruth()
    {
        var sheet = VisibleSheet;
        if (!sheet.Elements.Any(e => e.Kind == "InputPin") || !sheet.Elements.Any(e => e.Kind == "OutputPin"))
        {
            Message(UiLanguage.Key("CommandTruthTable", "Truth Table"), UiLanguage.Text("Add at least one input pin and one output pin to this logical circuit to generate a truth table."));
            return;
        }
        instruments.DesktopTruth(document, sheet.Id, externalPinsOnly: true);
    }

    private void ChooseHdlFormat() => Menu(UiLanguage.Key("TitleExportHdl", "Export HDL"), new (string,Action)[]
    {
        ("Verilog", () => instruments.DesktopExportHdl(document, VisibleSheet.Id, true)),
        ("Nand2Tetris HDL", () => instruments.DesktopExportHdl(document, VisibleSheet.Id, false))
    });

    private AlertDialog? desktopOptionsDialog;
    private void DesktopOptions() {
        if(desktopOptionsDialog?.IsShowing==true)return;
        var box=Form();
        string languageCaption=GetString(global::LogicCircuit.Android.Resource.String.lc_language)!;
        box.AddView(Label(languageCaption,13,Muted));
        var language=new Spinner(this)
        {
            ContentDescription=languageCaption, Tag="desktop-language",
            DropDownWidth=ViewGroup.LayoutParams.MatchParent
        };
        var names=UiLanguage.Names.Append(UiLanguage.Text("Follow system")).ToArray();
        var languageRows=new ArrayAdapter<string>(this,global::LogicCircuit.Android.Resource.Layout.lc_language_option,names);
        languageRows.SetDropDownViewResource(global::LogicCircuit.Android.Resource.Layout.lc_language_option);
        language.Adapter=languageRows;
        box.AddView(language,new LinearLayout.LayoutParams(-1,-2));
        language.SetSelection(UiLanguage.SelectionIndex(this));
        box.AddView(ActionButton(UiLanguage.Text("Android tools…"), UiLanguage.Text("Android tools…"), () =>
        {
            desktopOptionsDialog?.Dismiss();
            ShowAndroidTools();
        }));
        var modes=Enum.GetValues<WorkbenchOrientation>();
        box.AddView(Label(UiLanguage.Text("Screen orientation"),13,Muted));
        var orientation=SettingsSpinner(box,UiLanguage.Text("Screen orientation"),modes.Select(OrientationTitle).ToArray());
        orientation.SetSelection(Array.IndexOf(modes,workbenchOrientation));
        var clock=new CheckBox(this){Text=UiLanguage.Text("Run clock automatically"),Checked=automaticClock};
        box.AddView(clock);
        var frequency=Input(box,UiLanguage.Text("Project clock frequency (Hz)"),ClockFrequency.ToString(CultureInfo.InvariantCulture));
        frequency.Enabled=simulation==null;
        var dialog=FormDialog(UiLanguage.Key("TitleOptions", "Options"),box,()=>{
            if(!int.TryParse(frequency.Text,out int hz)||hz is <1 or >50)throw new ArgumentException(UiLanguage.Text("Enter a frequency from 1 to 50 Hz."));
            if(simulation==null && hz!=ClockFrequency)
                Edit(()=>document.SetProjectProperty("Frequency",hz.ToString(CultureInfo.InvariantCulture)));
            if(automaticClock!=clock.Checked) {automaticClock=clock.Checked; ScheduleClock();}
            var mode=modes[orientation.SelectedItemPosition];
            if(mode!=workbenchOrientation) SetWorkbenchOrientation(mode);
            UiLanguage.Apply(this,language.SelectedItemPosition);
        });
        desktopOptionsDialog=dialog;
        dialog.DismissEvent+=(_,_)=>{if(ReferenceEquals(desktopOptionsDialog,dialog))desktopOptionsDialog=null;};
    }
}

internal sealed partial class EditorInstruments {
    internal void DesktopExportImage(CircuitDocument project,Guid sheet,CircuitSimulation? run)=>ExportPng(project,sheet,run);
    internal void DesktopExportHdl(CircuitDocument project,Guid sheet,bool verilog)=>ShowHdl(project,sheet,verilog);
    internal void DesktopTruth(CircuitDocument project,Guid sheet,bool externalPinsOnly=false)=>ShowTruthTable(project,sheet,externalPinsOnly);
    internal void DesktopScope(CircuitDocument project,Guid sheet,CircuitSimulation? run)=>ShowScope(project,sheet,run);
}
