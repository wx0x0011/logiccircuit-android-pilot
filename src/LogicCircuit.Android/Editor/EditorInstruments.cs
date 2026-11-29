using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Widget;
using LogicCircuit.Editor;
using System.IO.Compression;
using System.Text;
using Orientation = Android.Widget.Orientation;

namespace LogicCircuit.AndroidPilot;

internal sealed partial class EditorInstruments {
    private readonly Activity activity;
    private CircuitSimulation? observed;
    private Guid observedSheet;
    private CircuitSimulation.Instance? observedInstance;
    private ScopeTrace sheetTrace = new(Array.Empty<CircuitSimulation.ScopeChannel>());
    private ScopeTrace? probeTrace;
    private ScopeTrace DisplayedTrace => probeTrace ?? sheetTrace;
    private ListView? scope;
    private const int Capacity = 128;

    private sealed class ScopeTrace(IReadOnlyList<CircuitSimulation.ScopeChannel> channels) {
        public IReadOnlyList<CircuitSimulation.ScopeChannel> Channels { get; } = channels;
        public Queue<string[]> History { get; } = new();
        private string[][]? snapshot;
        public string[][] Frames => snapshot ??= History.ToArray();

        public void Sample(CircuitSimulation simulation) {
            if (Channels.Count == 0) return;
            if (History.Count >= Capacity) History.Dequeue();
            History.Enqueue(Channels.Select(c => simulation.ReadSymbol(c.RuntimeId)).ToArray());
            snapshot = null;
        }
    }

    public EditorInstruments(Activity activity) { this.activity = activity; }

    public void Sample(CircuitDocument document, Guid sheetId, CircuitSimulation? simulation,bool redraw=true) {
        if (simulation == null || !simulation.IsValid) return;
        if (!ReferenceEquals(observedInstance,simulation.CurrentInstance) || !ReferenceEquals(observed, simulation) || observedSheet != sheetId) {
            observed = simulation;
            observedSheet = sheetId;
            observedInstance=simulation.CurrentInstance;
            var channels = document.FindSheet(sheetId)?.Elements
                .Where(e => e.Kind is "Probe" or "OutputPin" or "Led" or "SevenSegment")
                .Select(e => new CircuitSimulation.ScopeChannel(e.Id,e.Label)).ToArray();
            sheetTrace = new ScopeTrace(channels ?? Array.Empty<CircuitSimulation.ScopeChannel>());
        }
        sheetTrace.Sample(simulation);
        probeTrace?.Sample(simulation);
        if(redraw)RefreshScope();
    }

    public void Show(CircuitDocument document, Guid sheetId, CircuitSimulation? simulation) {
        new AlertDialog.Builder(activity)
            .SetTitle(UiLanguage.Text("Instruments and Export"))!
            .SetItems(new[] {
                UiLanguage.Key("CommandTruthTable", "Truth Table"),
                UiLanguage.Key("CommandToolsOscilloscope", "Oscilloscope"),
                UiLanguage.Text("Export Verilog"),
                UiLanguage.Text("Export Nand2Tetris HDL"),
                UiLanguage.Text("Export Sheet as PNG"),
                UiLanguage.Key("CommandToolsIronPython", "Python Console")
            }, (_, choice) => {
                if (choice.Which == 0) ShowTruthTable(document, sheetId);
                else if (choice.Which == 1) ShowScope(document, sheetId, simulation);
                else if (choice.Which is 2 or 3) ShowHdl(document, sheetId, choice.Which == 2);
                else if (choice.Which == 4) ExportPng(document, sheetId, simulation);
                else ScriptConsoleActivity.Open(activity, document);
            })!.SetNegativeButton(UiLanguage.Key("TitleClose", "Close"), (_, _) => {})!.Show();
    }

    private int Dp(float value) => (int)(value * (activity.Resources?.DisplayMetrics?.Density ?? 1) + 0.5f);

    private void ShowTruthTable(CircuitDocument document, Guid sheetId, bool externalPinsOnly = false) {
        string snapshot = document.ToXml();
        var body = new LinearLayout(activity) { Orientation = Orientation.Vertical };
        body.SetPadding(Dp(16), Dp(8), Dp(16), 0);
        var pager = new LinearLayout(activity) { Orientation = Orientation.Horizontal };
        var previous = new Button(activity) { Text = UiLanguage.Text("Previous"), Enabled = false };
        var next = new Button(activity) { Text = UiLanguage.Text("Next"), Enabled = false };
        var count = new TextView(activity) { Text = UiLanguage.Text("Calculating…"), Gravity = global::Android.Views.GravityFlags.Center };
        pager.AddView(previous);
        pager.AddView(count, new LinearLayout.LayoutParams(0, -2, 1));
        pager.AddView(next);
        body.AddView(pager);
        var text = new TextView(activity) { TextSize = 14, Typeface = Typeface.Monospace };
        text.SetTextIsSelectable(true);
        var horizontal = new HorizontalScrollView(activity);
        horizontal.AddView(text);
        var scroll = new ScrollView(activity);
        scroll.AddView(horizontal);
        body.AddView(scroll, new LinearLayout.LayoutParams(-1, Dp(300)));
        var dialog = new AlertDialog.Builder(activity).SetTitle(UiLanguage.Key("CommandTruthTable", "Truth Table"))!.SetView(body)!
            .SetPositiveButton(UiLanguage.Key("TitleClose", "Close"), (_, _) => {})!.Show()!;
        var cancellation = new CancellationTokenSource();
        dialog.DismissEvent += (_, _) => cancellation.Cancel();
        CircuitTruthTable? table = null;
        const int size = 32;
        int first = 0;
        async Task Render() {
            next.Enabled = previous.Enabled = false;
            try {
                var token = cancellation.Token;
                string result = await Task.Run(() => {
                    table ??= new CircuitTruthTable(CircuitDocument.Parse(snapshot), sheetId, externalPinsOnly);
                    return table.Page(first, size, token);
                }, token);
                if (token.IsCancellationRequested || !dialog.IsShowing) return;
                text.Text = result;
                count.Text = $"{first + 1}–{Math.Min(first + size, table!.RowCount)} / {table.RowCount}";
                previous.Enabled = first > 0;
                next.Enabled = first + size < table.RowCount;
                scroll.ScrollTo(0, 0);
            } catch (OperationCanceledException) { }
            catch (Exception e) { if (dialog.IsShowing) { count.Text = ""; text.Text = e.Message; } }
        }
        previous.Click += async (_, _) => { first -= size; await Render(); };
        next.Click += async (_, _) => { first += size; await Render(); };
        _ = Render();
    }

    private void ShowScope(CircuitDocument document, Guid sheetId, CircuitSimulation? simulation) {
        if (simulation != null && (!ReferenceEquals(observedInstance,simulation.CurrentInstance) || !ReferenceEquals(observed, simulation) || observedSheet != sheetId))
            Sample(document, sheetId, simulation);
        if (simulation == null || !simulation.IsValid || observedSheet != sheetId || sheetTrace.Channels.Count == 0) {
            Message(UiLanguage.Key("CommandToolsOscilloscope", "Oscilloscope"), simulation?.Error ?? UiLanguage.Text("Place a probe or an output on the sheet, then start the simulation."));
            return;
        }
        OpenScope();
    }

    private const int SaveExportRequest = 4167;
    private string PendingExport => System.IO.Path.Combine(activity.CacheDir!.AbsolutePath, $"circuit-export-{activity.TaskId}.bin");

    private void SaveAs(string suggestedName, string mime, Action<Stream> write) {
        var path = PendingExport;
        try {
            using (var output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None)) write(output);
            using var picker = new Intent(Intent.ActionCreateDocument);
            picker.AddCategory(Intent.CategoryOpenable);
            picker.SetType(mime);
            picker.PutExtra(Intent.ExtraTitle, suggestedName);
            activity.StartActivityForResult(picker, SaveExportRequest);
        } catch (Exception e) {
            File.Delete(path);
            Message(UiLanguage.Text("Export failed"), e.Message);
        }
    }

    internal bool HandleActivityResult(int request, Result result, Intent? data) {
        if (request != SaveExportRequest) return false;
        var path = PendingExport;
        try {
            if (result == Result.Ok && data?.Data is { } uri) {
                using var input = File.OpenRead(path);
                using var output = activity.ContentResolver!.OpenOutputStream(uri, "wt") ?? throw new IOException(UiLanguage.Text("Could not write to the selected location."));
                input.CopyTo(output);
                output.Flush();
                Toast.MakeText(activity, UiLanguage.Text("Export complete."), ToastLength.Short)?.Show();
            }
        } catch (Exception e) { Message(UiLanguage.Text("Export failed"), e.Message); }
        finally { File.Delete(path); }
        return true;
    }

    private void ExportPng(CircuitDocument document, Guid sheetId, CircuitSimulation? simulation) {
        if (document.FindSheet(sheetId) is not { } sheet) return;
        SaveAs(sheet.Name + ".png", "image/png", output => CircuitCanvas.WritePng(activity,document,sheet,simulation,output));
    }

    private void ShowHdl(CircuitDocument document, Guid sheetId, bool verilog) {
        try {
            var sheet = document.FindSheet(sheetId) ?? throw new InvalidDataException(UiLanguage.Text("Sheet not found."));
            var files = verilog ? null : CircuitNand2Tetris.ExportProject(document, sheetId);
            string source = verilog ? CircuitVerilog.Export(document, sheetId) : CircuitNand2Tetris.Export(document, sheetId);
            string title = verilog ? "Verilog" : "Nand2Tetris HDL";
            bool archive = files?.Count > 1;
            string fileName = verilog ? sheet.Name + ".v" : archive ? sheet.Name + ".zip" : files!.Keys.Single();
            void Write(Stream output) {
                if (!archive) {
                    output.Write(Encoding.UTF8.GetBytes(source));
                    return;
                }
                using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
                foreach (var file in files!) {
                    using var entry = zip.CreateEntry(file.Key).Open();
                    entry.Write(Encoding.UTF8.GetBytes(file.Value));
                }
            }
            var text = new TextView(activity) { Text = source, Typeface = Typeface.Monospace, TextSize = 13 };
            text.SetPadding(Dp(12), Dp(8), Dp(12), Dp(8));
            text.SetTextIsSelectable(true);
            var scroll = new ScrollView(activity);
            var horizontal = new HorizontalScrollView(activity);
            horizontal.AddView(text); scroll.AddView(horizontal);
            new AlertDialog.Builder(activity).SetTitle(archive ? string.Format(UiLanguage.Text("{0} · {1} files"), title, files!.Count) : title)!.SetView(scroll)!
                .SetNegativeButton(UiLanguage.Key("TitleClose", "Close"), (_, _) => {})!
                .SetPositiveButton(archive ? UiLanguage.Text("Save ZIP") : UiLanguage.Key("CommandFileSave", "Save"), (_, _) => SaveAs(fileName,
                    archive ? "application/zip" : "text/plain", Write))!
                .SetNeutralButton(UiLanguage.Key("CommandEditCopy", "Copy"), (_, _) => {
                    var clipboard = (ClipboardManager?)activity.GetSystemService(Context.ClipboardService);
                    if (clipboard != null) clipboard.PrimaryClip = ClipData.NewPlainText(title, source);
                })!.Show();
        } catch (Exception e) { Message(UiLanguage.Text("Could not export HDL"), e.Message); }
    }

    private void Message(string title, string message) =>
        new AlertDialog.Builder(activity).SetTitle(title)!.SetMessage(message)!.SetPositiveButton(UiLanguage.Key("TitleOK", "OK"), (_, _) => {})!.Show();

}
