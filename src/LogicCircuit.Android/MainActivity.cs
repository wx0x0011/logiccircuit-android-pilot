// SPDX-License-Identifier: Apache-2.0
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Android.Widget;
using LogicCircuit.Editor;

namespace LogicCircuit.AndroidPilot;

[Activity(Label = "LogicCircuit", MainLauncher = true, Exported = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout |
        ConfigChanges.KeyboardHidden,
    Theme = "@style/LogicCircuitDesktopTheme")]
public sealed partial class MainActivity : Activity
{
    private CircuitDocument document = null!;
    private CircuitSheet Sheet => document.ActiveSheet;
    private CircuitSimulation? simulation;
    private CircuitCanvas canvas = null!;
    private EditorInstruments instruments = null!;
    private DeviceInteractions devices = null!;
    private readonly List<HistoryEntry> undo = new();
    private readonly List<HistoryEntry> redo = new();
    private sealed record HistoryEntry(string Xml, long Revision, Guid? Selected);
    private long revision, lastSavedRevision, nextRevision;
    private bool changed => revision != lastSavedRevision;
    private bool busy, resumed, automaticClock=true;
    private string? sourceUri;
    private string? placingKind;
    private Guid? placingSheet;
    private CanvasTool tool = CanvasTool.Select;
    private readonly Handler clockHandler = new(Looper.MainLooper!);
    private Java.Lang.Runnable? clockWork;

    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        instruments = new EditorInstruments(this);
        devices = new DeviceInteractions(this);
        string? error = null;
        try { if (!RestoreDraft()) document = CircuitDocument.New("Circuit Project"); }
        catch (Exception ex) { document = CircuitDocument.New("无标题"); error = ex.Message; }
        BuildWorkbench(state);
        canvas.SelectionChanged += _ => RefreshControls();
        canvas.MoveRequested += (id,x,y) => Edit(() => Sheet.Move(id,new(x,y)));
        canvas.MoveSelectionRequested += (ids,dx,dy) => Edit(()=>Sheet.MoveSelection(ids,dx,dy));
        canvas.PolylineRequested += points=>Edit(()=>{for(int i=1;i<points.Count;i++) Sheet.AddWire(points[i-1],points[i]);});
        canvas.WireRequested += (x,y,xx,yy) => Edit(() => Sheet.AddWire(new(x,y),new(xx,yy)));
        canvas.WireEndRequested += (id,first,x,y) => Edit(() => Sheet.MoveWireEnd(id,first,new(x,y)));
        canvas.PlaceRequested += Place;
        canvas.InputChanged += (id,down) => SimulateInput(id,down);
        canvas.OpenRequested += OpenSymbol;
        clockWork = new Java.Lang.Runnable(Clock);
        RefreshScene();
        if (state != null) {
            pending = state.GetString("after-save");
            Guid.TryParse(state.GetString("memory-file-target"),out memoryTarget);
            Guid.TryParse(state.GetString("memory-file-sheet"),out memorySheet);
        }
        if (error != null) Message("草稿读取失败", error);
    }

    protected override void OnResume()
    {
        base.OnResume();
        resumed = true;
        devices.SetAudio(simulation?.SoundActive == true);
        ScheduleClock();
    }

    protected override void OnPause()
    {
        resumed = false;
        devices.Deactivate();
        if (clockWork != null) clockHandler.RemoveCallbacks(clockWork);
        base.OnPause();
    }

    protected override void OnSaveInstanceState(Bundle state)
    {
        base.OnSaveInstanceState(state);
        state.PutString("after-save", pending);
        state.PutString("memory-file-target",memoryTarget.ToString());
        state.PutString("memory-file-sheet",memorySheet.ToString());
        state.PutBoolean("project-pane-visible", projectPaneVisible);
        state.PutFloat("project-pane-fraction", preferredProjectFraction);
    }

    protected override void OnDestroy()
    {
        if (clockWork != null) clockHandler.RemoveCallbacks(clockWork);
        devices.Deactivate();
        base.OnDestroy();
    }

    private void RefreshScene()
    {
        canvas.SetScene(document, Sheet, simulation);
        canvas.Tool = simulation != null ? CanvasTool.Simulate : tool;
        RefreshControls();
    }

    private void SetTool(CanvasTool value)
    {
        if (busy || simulation != null) return;
        tool = value;
        if (value != CanvasTool.Place) { pasting = false; placingKind = null; placingSheet = null; }
        canvas.Tool = value;
        RefreshControls();
    }

    private void Edit(Action mutation)
    {
        if (busy || simulation != null) return;
        var before = new HistoryEntry(document.ToXml(), revision, canvas.SelectedId);
        try
        {
            mutation();
            if (document.ToXml() == before.Xml) { RefreshScene(); return; }
            Remember(undo,before);
            redo.Clear();
            revision = ++nextRevision;
            RefreshScene();
            SaveDraft();
        }
        catch (Exception ex)
        {
            document = CircuitDocument.Parse(before.Xml);
            revision = before.Revision;
            RefreshScene();
            Message("未完成编辑", ex.Message);
        }
    }

    private static void Remember(List<HistoryEntry> history, HistoryEntry item)
    {
        history.Add(item);
        long characters = 0;
        int keep = history.Count;
        for (int n = history.Count - 1; n >= 0; n--)
        {
            characters += history[n].Xml.Length;
            if (n != history.Count - 1 && (characters > 8_000_000 || history.Count - n > 60)) { keep = n + 1; break; }
            keep = n;
        }
        if (keep > 0) history.RemoveRange(0,keep);
    }

    private void UndoOrRedo(List<HistoryEntry> from, List<HistoryEntry> to)
    {
        if (busy || simulation != null || from.Count == 0) return;
        var item = from[^1];
        var restored = CircuitDocument.Parse(item.Xml);
        Remember(to, new(document.ToXml(),revision,canvas.SelectedId));
        from.RemoveAt(from.Count-1);
        document = restored;
        revision = item.Revision;
        RefreshScene();
        canvas.SelectedId = item.Selected;
        SaveDraft();
    }

    private void Replace(CircuitDocument newDocument, string? uri)
    {
        StopSimulation();
        document = newDocument;
        sourceUri = uri;
        revision = ++nextRevision;
        lastSavedRevision = revision;
        undo.Clear(); redo.Clear();
        placingKind = null; placingSheet = null; tool = CanvasTool.Select;
        canvas.SelectedId = null;
        RefreshScene();
        canvas.FitToContent();
        SaveDraft();
    }

    private void SelectSheet(CircuitSheet sheet)
    {
        StopSimulation();
        document.ActiveSheet = sheet;
        tool = CanvasTool.Select;
        canvas.SelectedId = null;
        RefreshScene();
        canvas.FitToContent();
        SaveDraft();
    }

    private void RunOrStop()
    {
        if (busy) return;
        if (simulation != null) { StopSimulation(); RefreshScene(); return; }
        try
        {
            var candidate = new CircuitSimulation(document,Sheet.Id);
            if (!candidate.IsValid) { Message("电路无法运行", candidate.Error ?? "请检查连线与元件配置。"); return; }
            tool = CanvasTool.Select;
            simulation = candidate;
            canvas.SelectedId = null;
            RefreshScene();
            instruments.Sample(document,Sheet.Id,simulation);
        devices.SetAudio(resumed && simulation.SoundActive);
            ScheduleClock();
        }
        catch (Exception ex) { simulation = null; RefreshScene(); Message("电路无法运行",ex.Message); }
    }

    private void StopSimulation()
    {
        if (clockWork != null) clockHandler.RemoveCallbacks(clockWork);
        if (simulation == null) return;
        devices.Deactivate();
        var before = new HistoryEntry(document.ToXml(),revision,canvas.SelectedId);
        simulation.Stop();
        simulation = null;
        if (document.ToXml() != before.Xml)
        {
            Remember(undo,before); redo.Clear(); revision = ++nextRevision; SaveDraft();
        }
    }

    private void SimulateInput(Guid id, bool down)
    {
        if (simulation == null || busy) return;
        var element = simulation.ResolveElement(id);
        if (element == null) return;
        if (down && element.Kind is "Memory" or "GraphicsArray") { LiveMemory(id,element);return; }
        if (element.Kind == "Sensor" && down) { devices.OpenSensor(element,simulation,SignalsChanged,id); return; }
        if (element.Kind == "Button") simulation.SetButtonPressed(id,down);
        else if (down && element.Kind is "InputPin" or "Constant") {
            if(int.TryParse(element.Get("BitWidth","1"),out int width) && width>1) { BusInput(id,element.Label,Math.Clamp(width,1,32));return; }
            simulation.ToggleInput(id);
        }
        else return;
        SignalsChanged();
    }

    private void SignalsChanged()
    {
        if (simulation == null) return;
        if (!simulation.IsValid)
        {
            string error = simulation.Error ?? "电路无法稳定。";
            StopSimulation(); RefreshScene(); Message("仿真已停止",error); return;
        }
        instruments.Sample(document,Sheet.Id,simulation);
        devices.SetAudio(resumed && simulation.SoundActive);
        canvas.SetSimulation(simulation);
    }

    private void Clock()
    {
        if (simulation == null || !resumed || !automaticClock || busy) return;
        simulation.Tick();
        SignalsChanged();
        ScheduleClock();
    }

    private void ScheduleClock()
    {
        if (clockWork == null) return;
        clockHandler.RemoveCallbacks(clockWork);
        if (resumed && simulation != null && automaticClock && !busy)
            clockHandler.PostDelayed(clockWork,500 / (int.TryParse(document.GetProperty("Frequency"),out int hz)?Math.Clamp(hz,1,50):2));
    }

    private void Message(string title,string message) =>
        new AlertDialog.Builder(this).SetTitle(title)!.SetMessage(message)!.SetPositiveButton("确定",(_,_)=>{})!.Show();

    private void Notify(string message) => Toast.MakeText(this,message,ToastLength.Short)!.Show();

    private void OpenSymbol(Guid id)
    {
        if (busy || simulation != null) return;
        var e = Sheet.Elements.FirstOrDefault(x=>x.Id==id);
        if (e == null) return;
        if (e.Kind == "Subcircuit" && document.FindSheet(e.DefinitionId) is { } sheet)
            SelectSheet(sheet);
        else Properties();
    }
}
