// SPDX-License-Identifier: GPL-3.0-only
using Android.Content;
using Android.Graphics;
using Android.Views;
using LogicCircuit.Editor;
using System.Globalization;

namespace LogicCircuit.AndroidPilot;

public enum CanvasTool { Select, Wire, Place, Pan, Simulate, Marquee }

/// <summary>A grid-space view. Changes to the project are committed by the host at gesture end.</summary>
public sealed partial class CircuitCanvas : View
{
    private sealed record SymbolView(CircuitElement Element, CircuitBounds Bounds,
        IReadOnlyList<CircuitTerminal> Pins, DisplayNode[] Children);

    private readonly float density;
    private readonly int touchSlop;
    private readonly int doubleTapSlop;
    private readonly CircuitViewport view;
    private SymbolView[] symbols = [];
    private CircuitWire[] wires = [];
    private GridPoint[] junctions = [];
    private readonly Dictionary<GridPoint,CircuitWire> freeWireEnds=[];
    private GridPoint[] contactPoints=[];
    private CircuitSimulation? simulation;
    private Guid? sheetId;
    private Guid? selected;
    private readonly HashSet<Guid> selection = [];
    private bool fitPending;
    private bool automaticViewPending, framedRun;
    private (float Scale,float X,float Y)? fittedViewport;
    private float? sourceZoomPercent;
    private object? instance;
    private CircuitDocument? currentDocument;
    private (float Scale,float X,float Y) ViewportPosition => (view.Scale,view.OffsetX,view.OffsetY);
    private CanvasTool tool;
    private readonly Paint paint = new(PaintFlags.AntiAlias);
    private readonly global::Android.Graphics.Path gatePath = new();

    public event Action<Guid?>? SelectionChanged;
    public event Action<Guid, int, int>? MoveRequested;
    public event Action<IReadOnlyCollection<Guid>, int, int>? MoveSelectionRequested;
    public event Action<int, int, int, int>? WireRequested;
    public event Action<IReadOnlyList<GridPoint>>? PolylineRequested;
    public event Action<Guid, bool, int, int>? WireEndRequested;
    public event Action<int, int>? PlaceRequested;
    public event Action<Guid, bool>? InputChanged;
    public event Action<Guid>? OpenRequested;
    public event Action<float>? ZoomPercentChanged;
    public float ZoomPercent => view.ZoomPercent;

    public CircuitCanvas(Context context) : this(context, null) { }

    private CircuitCanvas(Context context, float? renderDensity) : base(context)
    {
        density = renderDensity ?? Resources?.DisplayMetrics?.Density ?? 1;
        var configuration=ViewConfiguration.Get(context);
        touchSlop=configuration?.ScaledTouchSlop ?? (int)(8*density);
        doubleTapSlop=configuration?.ScaledDoubleTapSlop ?? (int)(100*density);
        view = new CircuitViewport(density);
        view.ZoomChanged+=percent=>ZoomPercentChanged?.Invoke(percent);
        Clickable = true;
        Focusable = true;
        ContentDescription = UiLanguage.Text("Circuit canvas");
        paint.StrokeCap = Paint.Cap.Round;
        paint.StrokeJoin = Paint.Join.Round;
    }

    public CanvasTool Tool
    {
        get => tool;
        set
        {
            if (tool == value) return;
            CancelGesture();
            route.Clear();
            pendingReconnect=null;
            ForgetTaps();
            tool = value;
            Invalidate();
        }
    }

    public Guid? SelectedId
    {
        get => selected;
        set
        {
            SetSelection(value is Guid id ? [id] : Array.Empty<Guid>());
        }
    }

    public IReadOnlyCollection<Guid> SelectedIds => selection;

    public void SetSelection(IEnumerable<Guid> ids)
    {
        var next = ids.Distinct().ToArray();
        if (selection.SetEquals(next)) return;
        CancelSelectionHold();
        pendingReconnect=null;
        selection.Clear(); selection.UnionWith(next);
        selected = next.Length == 0 ? null : next[0];
        SelectionChanged?.Invoke(selected);
        Invalidate();
    }

    public void Reveal(Guid id)
    {
        var s = symbols.FirstOrDefault(symbol => symbol.Element.Id == id);
        if (s != null)
        {
            var b = s.Bounds;
            view.Fit(b.X - 4f,b.Y - 4f,(float)b.X + b.Width + 4,(float)b.Y + b.Height + 4,Width,Height);
        }
        else if (wires.FirstOrDefault(w => w.Id == id) is { } wire)
        {
            view.Fit(Math.Min(wire.A.X,wire.B.X)-4f,Math.Min(wire.A.Y,wire.B.Y)-4f,
                Math.Max(wire.A.X,wire.B.X)+4f,Math.Max(wire.A.Y,wire.B.Y)+4f,Width,Height);
        }
        else return;
        SelectedId = id;
        Invalidate();
    }

    public void SetScene(CircuitDocument document, CircuitSheet sheet, CircuitSimulation? simulation = null)
    {
        bool changed = sheetId != sheet.Id || !ReferenceEquals(currentDocument,document);
        bool instanceChanged=!ReferenceEquals(instance,simulation?.CurrentInstance);
        bool enterRun=this.simulation==null && simulation!=null;
        bool frameRun=enterRun && !framedRun && fittedViewport==ViewportPosition;
        if (changed || instanceChanged)
        {
            CancelRuntimeTouch();
        }
        if (changed) framedRun=false;
        currentDocument=document;
        sourceZoomPercent=float.TryParse(document.GetProperty("Zoom"),NumberStyles.Float,CultureInfo.InvariantCulture,out var z) && float.IsFinite(z) && z>0
            ? Math.Clamp(z*100,10,300) : null;
        sheetId = sheet.Id;
        portLabels.Clear(); portLabelIds.Clear(); jamLabels.Clear();
        ReleaseNotes();
        if (changed || instanceChanged || !ReferenceEquals(this.simulation, simulation)) ReleaseBitmaps();
        this.simulation = simulation;
        instance=simulation?.CurrentInstance;
        symbols = sheet.Elements.Select(e => new SymbolView(e, CircuitGeometry.Bounds(e), CircuitGeometry.Pins(e),
            DisplayChildren(e, []))).ToArray();
        wires = sheet.Wires.ToArray();
        var branches = new Dictionary<GridPoint, int>();
        void Count(GridPoint p) => branches[p] = branches.GetValueOrDefault(p) + 1;
        foreach (var wire in wires) { Count(wire.A); Count(wire.B); }
        foreach (var symbol in symbols) foreach (var pin in symbol.Pins) Count(pin.Point);
        junctions = branches.Where(pair => pair.Value >= 3).Select(pair => pair.Key).ToArray();
        contactPoints=branches.Keys.ToArray();
        freeWireEnds.Clear();
        foreach (var wire in wires)
        {
            if (branches[wire.A]==1) freeWireEnds.Add(wire.A,wire);
            if (branches[wire.B]==1) freeWireEnds.Add(wire.B,wire);
        }
        pendingReconnect=null;
        diagramBounds=ContentBounds();
        PreviewPaletteDrop(null);
        if (changed || instanceChanged) SelectedId = null;
        else if (selection.Count > 0)
            SetSelection(symbols.Select(s => s.Element.Id).Concat(wires.Select(w => w.Id)).Where(selection.Contains));
        DescribeSheet(sheet);
        if (changed || frameRun) FitAutomatic(simulation!=null);
        Invalidate();
    }

    private void DescribeSheet(CircuitSheet? sheet)
    {
        ContentDescription = sheet == null
            ? UiLanguage.Text("Circuit canvas")
            : string.Format(UiLanguage.Text("Circuit canvas, {0}. Components: {1}. Wire segments: {2}."),
                sheet.Name, symbols.Length, wires.Length);
    }

    internal void RefreshLanguage()
    {
        ReleaseNotes();
        DescribeSheet(sheetId is Guid id ? currentDocument?.FindSheet(id) : null);
        Invalidate();
    }

    public void SetSimulation(CircuitSimulation? snapshot)
    {
        if (!ReferenceEquals(simulation,snapshot) || !ReferenceEquals(instance,snapshot?.CurrentInstance))
        {
            CancelRuntimeTouch(); ReleaseBitmaps(); portLabels.Clear(); portLabelIds.Clear();
        }
        instance=snapshot?.CurrentInstance;
        simulation = snapshot;
        Invalidate();
    }

    internal void CancelRuntimeTouch()
    {
        CancelGesture(); route.Clear(); pendingReconnect=null; ForgetTaps();
    }

    public void FitToContent()
    {
        automaticViewPending=false;
        if (Width <= 0 || Height <= 0) { fitPending = true; return; }
        fitPending = false;
        if (symbols.Length==0 && wires.Length==0) view.Reset();
        else view.Fit(diagramBounds.Left,diagramBounds.Top,diagramBounds.Right,diagramBounds.Bottom,Width,Height);
        fittedViewport=ViewportPosition;
        Invalidate();
    }

    private void FitAutomatic(bool running)
    {
        automaticViewPending=true;
        if (Width<=0 || Height<=0) { fitPending=true; return; }
        fitPending=false;
        if (symbols.Length==0 && wires.Length==0) view.Reset();
        else
        {
            var bounds=running ? ContentBounds(onlyElectrical:true) : diagramBounds;
            view.Fit(bounds.Left,bounds.Top,bounds.Right,bounds.Bottom,Width,Height);
            if (sourceZoomPercent is float saved && view.ZoomPercent>saved)
                view.SetZoomPercent(saved,Width/2f,Height/2f);
        }
        if (running) framedRun=true;
        fittedViewport=ViewportPosition;
        Invalidate();
    }

    private (float Left, float Top, float Right, float Bottom) ContentBounds(bool onlyElectrical=false)
    {
        float left = float.PositiveInfinity, top = float.PositiveInfinity;
        float right = float.NegativeInfinity, bottom = float.NegativeInfinity;
        void Include(float x, float y)
        {
            left = Math.Min(left, x); top = Math.Min(top, y);
            right = Math.Max(right, x); bottom = Math.Max(bottom, y);
        }
        foreach (var symbol in symbols)
        {
            if (onlyElectrical && symbol.Element.Kind=="TextNote") continue;
            var b = symbol.Bounds;
            Include(b.X, b.Y); Include((float)b.X + b.Width, (float)b.Y + b.Height);
            foreach (var pin in symbol.Pins) Include(pin.Point.X, pin.Point.Y);
        }
        foreach (var wire in wires) { Include(wire.A.X, wire.A.Y); Include(wire.B.X, wire.B.Y); }
        if (float.IsInfinity(left) && onlyElectrical) return diagramBounds;
        if (float.IsInfinity(left)) { left = -5; right = 5; top = -4; bottom = 4; }
        return (left, top, right, bottom);
    }

    public void ZoomBy(float factor)
    {
        float cx = Width / 2f, cy = Height / 2f;
        view.Pinch(cx, cy, cx, cy, factor);
        Invalidate();
    }

    public void SetZoomPercent(float percent)
    {
        view.SetZoomPercent(percent,Width/2f,Height/2f);
        Invalidate();
    }

    protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
    {
        base.OnSizeChanged(w, h, oldw, oldh);
        if (fitPending || oldw<=0 || oldh<=0 || fittedViewport==ViewportPosition)
        {
            if (automaticViewPending) FitAutomatic(simulation!=null);
            else FitToContent();
        }
        else view.Pan((w - oldw) / 2f, (h - oldh) / 2f);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (probeInspection!=null) { RemoveCallbacks(probeInspection); probeInspection.Dispose(); probeInspection=null; }
            CancelSelectionHold();
            selectionHold?.Dispose(); selectionHold=null;
            ReleaseBitmaps(); ReleaseNotes(); ReleaseShaders(); paint.Dispose(); gatePath.Dispose();
        }
        base.Dispose(disposing);
    }
}
