// SPDX-License-Identifier: Apache-2.0
using Android.Content;
using Android.Graphics;
using Android.Views;
using LogicCircuit.Editor;

namespace LogicCircuit.AndroidPilot;

public enum CanvasTool { Select, Wire, Place, Pan, Simulate, Marquee }

/// <summary>A grid-space view. Changes to the project are committed by the host at gesture end.</summary>
public sealed partial class CircuitCanvas : View
{
    private sealed record SymbolView(CircuitElement Element, CircuitBounds Bounds,
        IReadOnlyList<CircuitTerminal> Pins, DisplayNode[] Children);

    private readonly float density;
    private readonly int touchSlop;
    private readonly CircuitViewport view;
    private SymbolView[] symbols = [];
    private CircuitWire[] wires = [];
    private GridPoint[] junctions = [];
    private CircuitSimulation? simulation;
    private Guid? sheetId;
    private Guid? selected;
    private readonly HashSet<Guid> selection = [];
    private bool fitPending;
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
        touchSlop = ViewConfiguration.Get(context)?.ScaledTouchSlop ?? (int)(8 * density);
        view = new CircuitViewport(density);
        view.ZoomChanged+=percent=>ZoomPercentChanged?.Invoke(percent);
        Clickable = true;
        Focusable = true;
        ContentDescription = "电路画布";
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
            lastTap = null;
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
        bool changed = sheetId != sheet.Id;
        if (changed)
        {
            CancelGesture();
            route.Clear();
            lastTap = null;
        }
        sheetId = sheet.Id;
        portLabels.Clear(); portLabelIds.Clear();
        ReleaseNotes();
        if (changed || !ReferenceEquals(this.simulation, simulation)) ReleaseBitmaps();
        this.simulation = simulation;
        symbols = sheet.Elements.Select(e => new SymbolView(e, CircuitGeometry.Bounds(e), CircuitGeometry.Pins(e),
            DisplayChildren(e, []))).ToArray();
        wires = sheet.Wires.ToArray();
        var branches = new Dictionary<GridPoint, int>();
        void Count(GridPoint p) => branches[p] = branches.GetValueOrDefault(p) + 1;
        foreach (var wire in wires) { Count(wire.A); Count(wire.B); }
        foreach (var symbol in symbols) foreach (var pin in symbol.Pins) Count(pin.Point);
        junctions = branches.Where(pair => pair.Value >= 3).Select(pair => pair.Key).ToArray();
        diagramBounds=ContentBounds();
        PreviewPaletteDrop(null);
        if (changed) SelectedId = null;
        else if (selection.Count > 0)
            SetSelection(symbols.Select(s => s.Element.Id).Concat(wires.Select(w => w.Id)).Where(selection.Contains));
        ContentDescription = $"电路画布，{sheet.Name}，{symbols.Length} 个元件，{wires.Length} 段导线";
        if (changed) FitToContent();
        Invalidate();
    }

    public void SetSimulation(CircuitSimulation? snapshot)
    {
        if (!ReferenceEquals(simulation, snapshot)) ReleaseBitmaps();
        simulation = snapshot;
        Invalidate();
    }

    public void FitToContent()
    {
        if (Width <= 0 || Height <= 0) { fitPending = true; return; }
        fitPending = false;
        if (symbols.Length==0 && wires.Length==0) view.Reset();
        else view.Fit(diagramBounds.Left,diagramBounds.Top,diagramBounds.Right,diagramBounds.Bottom,Width,Height);
        Invalidate();
    }

    private (float Left, float Top, float Right, float Bottom) ContentBounds()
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
            var b = symbol.Bounds;
            Include(b.X, b.Y); Include((float)b.X + b.Width, (float)b.Y + b.Height);
            foreach (var pin in symbol.Pins) Include(pin.Point.X, pin.Point.Y);
        }
        foreach (var wire in wires) { Include(wire.A.X, wire.A.Y); Include(wire.B.X, wire.B.Y); }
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
        if (fitPending || oldw <= 0 || oldh <= 0) FitToContent();
        else view.Pan((w - oldw) / 2f, (h - oldh) / 2f);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { ReleaseBitmaps(); ReleaseNotes(); ReleaseShaders(); paint.Dispose(); gatePath.Dispose(); }
        base.Dispose(disposing);
    }
}
