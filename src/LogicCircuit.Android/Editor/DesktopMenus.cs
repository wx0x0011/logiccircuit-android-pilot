// SPDX-License-Identifier: Apache-2.0
using Android.App;
using Android.Content;
using Android.Views;
using Android.Widget;
using LogicCircuit.Editor;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace LogicCircuit.AndroidPilot;

public sealed partial class MainActivity {
    private PopupMenu? desktopPopup;
    private void ShowDesktopMenu(View anchor,string menuName) {
        if(busy)return;
        desktopPopup?.Dismiss();
        var popup=new PopupMenu(new ContextThemeWrapper(this,global::Android.Resource.Style.ThemeMaterialLight),anchor);
        var handlers=new Dictionary<int,Action>();
        int nextId=1;
        void Item(IMenu parent,string label,Action action,bool enabled=true,bool? check=null) {
            int id=nextId++;
            var item=parent.Add(0,id,0,label)!;
            item.SetEnabled(enabled);
            if(check.HasValue) { item.SetCheckable(true); item.SetChecked(check.Value); }
            handlers.Add(id,action);
        }
        IMenu Sub(IMenu parent,string label,bool enabled=true) {
            var sub=parent.AddSubMenu(0,nextId++,0,label)!;
            sub.Item!.SetEnabled(enabled);
            return sub;
        }
        var menu=popup.Menu!;
        bool editing=simulation==null;
        var selected=canvas.SelectedIds.ToHashSet();
        var symbols=Sheet.Elements.Where(e=>selected.Contains(e.Id)).ToArray();
        bool hasSelection=editing && selected.Count>0;
        switch(menuName) {
        case "File":
            Item(menu,"New",()=>RequestReplace("new"));
            Item(menu,"Open",()=>RequestReplace("open"));
            var recent=RecentDocuments();
            var recentMenu=Sub(menu,"Open Recent",recent.Length!=0);
            foreach(var entry in recent) Item(recentMenu,entry.Name,()=>RequestReplace("recent:"+entry.Uri));
            Item(menu,"Save",()=>Save(false));
            Item(menu,"Save As…",()=>Save(true));
            Item(menu,"Import…",PickSubcircuitProject,editing);
            Item(menu,"Export Image",()=>instruments.DesktopExportImage(document,VisibleSheet.Id,simulation));
            var hdl=Sub(menu,"Export HDL…");
            Item(hdl,"Verilog",()=>instruments.DesktopExportHdl(document,VisibleSheet.Id,true));
            Item(hdl,"Nand2Tetris HDL",()=>instruments.DesktopExportHdl(document,VisibleSheet.Id,false));
            Item(menu,"Examples",ExamplesMenu);
            Item(menu,"Exit",()=>RequestReplace("exit"));
            break;
        case "Edit":
            Item(menu,"Undo",()=>UndoOrRedo(undo,redo),editing && undo.Count>0);
            Item(menu,"Redo",()=>UndoOrRedo(redo,undo),editing && redo.Count>0);
            Item(menu,"Cut",()=>CopySelected(true),hasSelection);
            Item(menu,"Copy",()=>CopySelected(false),hasSelection);
            Item(menu,"Paste",PasteAtPoint,editing && clipboard!=null);
            Item(menu,"Delete",DeleteSelection,hasSelection);
            var select=Sub(menu,"Select",editing);
            var wires=Sheet.Wires.Select(w=>w.Id);
            var components=Sheet.Elements.Select(e=>e.Id);
            Item(select,"Select All",()=>SelectObjects(components.Concat(wires)));
            Item(select,"Select All Wires",()=>SelectObjects(wires));
            Item(select,"Select Free Wires",()=>SelectObjects(FreeWires()));
            Item(select,"Select Hidden Wires",()=>SelectObjects(HiddenWires()));
            Item(select,"Select Floating Symbols",()=>SelectObjects(FloatingSymbols()));
            Item(select,"Select All But Wires",()=>SelectObjects(components));
            Item(select,"Unselect All Wires",()=>SelectObjects(selected.Except(wires),true),hasSelection);
            Item(select,"Unselect All But Wires",()=>SelectObjects(selected.Intersect(wires),true),hasSelection);
            Item(select,"Select All Probes",()=>SelectObjects(ProbeIds(false)));
            Item(select,"Select All Probes and Connected Wire",()=>SelectObjects(ProbeIds(true)));
            Item(select,"Clear Selection",()=>SelectObjects([],true),hasSelection);
            var rotate=Sub(menu,"Rotate",editing && symbols.Length>0);
            Item(rotate,"Rotate Left",()=>RotateDesktop(symbols,3));
            Item(rotate,"Rotate Right",()=>RotateDesktop(symbols,1));
            var align=Sub(menu,"Align",editing && symbols.Length>1);
            bool horizontal=CanAlignDesktop(symbols,true), vertical=CanAlignDesktop(symbols,false);
            Item(align,"Align Top",()=>AlignDesktop(symbols,true,-1),horizontal);
            Item(align,"Align Middle Horizontally",()=>AlignDesktop(symbols,true,0),horizontal);
            Item(align,"Align Bottom",()=>AlignDesktop(symbols,true,1),horizontal);
            Item(align,"Align Left",()=>AlignDesktop(symbols,false,-1),vertical);
            Item(align,"Align Center Vertically",()=>AlignDesktop(symbols,false,0),vertical);
            Item(align,"Align Right",()=>AlignDesktop(symbols,false,1),vertical);
            Item(menu,"Properties…",Properties,hasSelection);
            Item(menu,"Selection Tool",()=>SetTool(CanvasTool.Select),editing,editing && tool==CanvasTool.Select);
            Item(menu,"Rectangle Selection",()=>SetTool(CanvasTool.Marquee),editing,editing && tool==CanvasTool.Marquee);
            Item(menu,"Wire Tool",()=>SetTool(CanvasTool.Wire),editing,editing && tool==CanvasTool.Wire);
            Item(menu,"Place Component…",Palette,editing);
            break;
        case "Circuit":
            Item(menu,"Project",ProjectProperties,editing);
            Item(menu,"Logical Circuit",SheetProperties,editing);
            Item(menu,"New Logical Circuit",()=>NameDialog("新建电路图","",name=>Edit(()=>{
                document.ActiveSheet=document.AddSheet(name);canvas.SelectedId=null;
            })),editing);
            Item(menu,"Delete Current Circuit",()=>ConfirmDeletion("删除「"+Sheet.Name+"」？",()=>Edit(()=>document.DeleteSheet(Sheet.Id))),
                editing && document.Sheets.Count>1);
            Item(menu,"Used By…",ShowCircuitUsage,editing);
            Item(menu,"Find",SearchDialog,editing);
            Item(menu,"Truth Table",()=>instruments.DesktopTruth(document,VisibleSheet.Id));
            Item(menu,"Switch Power",RunOrStop,true,!editing);
            Item(menu,"Logical Circuits…",ShowActiveCircuitBrowser);
            Item(menu,"Clock Step",()=>{simulation?.Tick();SignalsChanged();},!editing);
            Item(menu,"Automatic Clock",ToggleClock,true,automaticClock);
            break;
        case "Tools":
            Item(menu,"Project Report",ShowDesktopReport);
            Item(menu,"Oscilloscope",()=>instruments.DesktopScope(document,VisibleSheet.Id,simulation));
            Item(menu,"IronPython Console",()=>ScriptConsoleActivity.Open(this,document));
            Item(menu,"Options",DesktopOptions);
            Item(menu,"Project Panel",ToggleProjectPane,true,projectPaneVisible);
            Item(menu,"Zoom to Fit",()=>canvas.FitToContent());
            Item(menu,"Zoom In",()=>canvas.ZoomBy(1.25f));
            Item(menu,"Zoom Out",()=>canvas.ZoomBy(.8f));
            break;
        case "Help":
            Item(menu,"View Help",()=>Message("LogicCircuit · 使用帮助",
                "从 File 新建或打开工程。在元件库选择元件后点按网格放置，拖动元件可移动位置。\n\n选择工具：在空白处轻点一次，紧接着在同一处按住并拖动，松手完成框选。长按已选元件或导线可打开设置或删除所选。Edit → Undo 可撤销。\n\n从引脚拖出导线后，按住末端空心圆继续拖动，即可添加下一段。用 Edit → Wire Tool 可依次点线端、拐点和目标引脚。\n\n单指拖动空白处平移，双指缩放。屏幕方向可在 Tools → Options 中更改。\n\nCircuit → Switch Power 启停仿真。运行时可点按输入或操作面板按钮，Tools → Oscilloscope 可查看波形。"));
            Item(menu,"Core Checks",()=>StartActivity(typeof(CoreChecksActivity)));
            Item(menu,"About",()=>Message("About LogicCircuit","LogicCircuit for Android "+
                (PackageManager?.GetPackageInfo(PackageName!,global::Android.Content.PM.PackageManager.PackageInfoFlags.Of(0L))?.VersionName ?? "")+"\n\nDesktop LogicCircuit by LogicCircuit.org.\nApache License 2.0 · aec3418"));
            break;
        default: return;
        }
        popup.MenuItemClick+=(_,args)=>{
            if(args.Item!=null && handlers.TryGetValue(args.Item.ItemId,out var action)) {
                args.Handled=true;
                try { action(); } catch(Exception ex) { Message(menuName,ex.Message); }
            }
        };
        desktopPopup=popup;
        popup.DismissEvent+=(_,_)=>{ if(ReferenceEquals(desktopPopup,popup)) desktopPopup=null; };
        popup.Show();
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
        Notify($"已{(cut ? "剪切" : "复制")} {ids.Length} 个对象");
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
        if(hits.Length==0){Message("Used By","当前电路没有被其他电路图引用。");return;}
        Menu("Used By · "+Sheet.Name,hits.Select(hit=>(hit.s.Name+"  ("+hit.e.Position.X+", "+hit.e.Position.Y+")",
            (Action)(()=>{SelectSheet(hit.s);canvas.Reveal(hit.e.Id);}))).ToList());
    }
    private void ShowDesktopReport() {
        var counts=new Dictionary<Guid,Dictionary<string,BigInteger>>();
        var active=new HashSet<Guid>();
        Dictionary<string,BigInteger> Tally(CircuitSheet sheet) {
            if(counts.TryGetValue(sheet.Id,out var known))return known;
            if(active.Count>=256 || !active.Add(sheet.Id))throw new InvalidDataException("电路层级过深或存在递归引用。");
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
        report.AppendLine($"工程共 {document.Sheets.Count} 张图、{categories} 个分类、{projectParts} 个元件、{projectWires} 段导线。")
            .AppendLine().AppendLine(root.Name)
            .AppendLine($"当前图元件 {root.Elements.Count(e=>e.Kind!="TextNote")}，导线 {root.Wires.Count}")
            .AppendLine($"逐层展开使用 {counts.Count} 张不同的图纸。").AppendLine();
        foreach(var pair in inventory.OrderBy(p=>p.Key,StringComparer.CurrentCulture))
            report.Append(pair.Key).Append("    ").AppendLine(pair.Value.ToString(CultureInfo.InvariantCulture));
        Message("Project Report",report.ToString().TrimEnd());
    }
    private void ToggleClock() {automaticClock=!automaticClock;ScheduleClock();}
    private AlertDialog? desktopOptionsDialog;
    private void DesktopOptions() {
        if(desktopOptionsDialog?.IsShowing==true)return;
        var box=Form();
        var modes=Enum.GetValues<WorkbenchOrientation>();
        box.AddView(Label("屏幕方向",13,Muted));
        var orientation=SettingsSpinner(box,"Screen orientation",modes.Select(OrientationTitle).ToArray());
        orientation.SetSelection(Array.IndexOf(modes,workbenchOrientation));
        var clock=new CheckBox(this){Text="运行时自动推进时钟",Checked=automaticClock};
        box.AddView(clock);
        var frequency=Input(box,"项目时钟频率（Hz）",ClockFrequency.ToString(CultureInfo.InvariantCulture));
        frequency.Enabled=simulation==null;
        var dialog=FormDialog("Options",box,()=>{
            if(!int.TryParse(frequency.Text,out int hz)||hz is <1 or >50)throw new ArgumentException("频率须为 1–50 Hz。");
            if(simulation==null && hz!=ClockFrequency)
                Edit(()=>document.SetProjectProperty("Frequency",hz.ToString(CultureInfo.InvariantCulture)));
            if(automaticClock!=clock.Checked) {automaticClock=clock.Checked; ScheduleClock();}
            var mode=modes[orientation.SelectedItemPosition];
            if(mode!=workbenchOrientation) SetWorkbenchOrientation(mode);
        });
        desktopOptionsDialog=dialog;
        dialog.DismissEvent+=(_,_)=>{if(ReferenceEquals(desktopOptionsDialog,dialog))desktopOptionsDialog=null;};
    }
}

internal sealed partial class EditorInstruments {
    internal void DesktopExportImage(CircuitDocument project,Guid sheet,CircuitSimulation? run)=>ExportPng(project,sheet,run);
    internal void DesktopExportHdl(CircuitDocument project,Guid sheet,bool verilog)=>ShowHdl(project,sheet,verilog);
    internal void DesktopTruth(CircuitDocument project,Guid sheet)=>ShowTruthTable(project,sheet);
    internal void DesktopScope(CircuitDocument project,Guid sheet,CircuitSimulation? run)=>ShowScope(project,sheet,run);
}
