// SPDX-License-Identifier: Apache-2.0
using Android.Views;
using LogicCircuit.Editor;
using static LogicCircuit.AndroidPilot.CircuitTouchMath;

namespace LogicCircuit.AndroidPilot;

public sealed partial class CircuitCanvas
{
    private enum Gesture { None, Canvas, Symbol, Pin, Wire, WireEnd, Place, Pan, Scale, Input, Marquee, MoveGroup, Scrollbar }
    private Gesture gesture;
    private int pointer, scalePointer;
    private float downX, downY, lastX, lastY, span;
    private bool moved, firstEnd;
    private SymbolView? grabbed;
    private CircuitWire? grabbedWire;
    private GridPoint anchor, cursor;
    private int deltaX, deltaY;
    private readonly List<GridPoint> route = [];
    private readonly HashSet<GridPoint> movingPins = [];
    private Guid? pressedInput, lastTap;
    private (Guid Id,string Kind)? interaction;
    private long lastTapTime;

    private GridPoint Snap(float x, float y) => new(RoundGrid(view.GridX(x)), RoundGrid(view.GridY(y)));

    private SymbolView? BodyAt(float x, float y)
    {
        float gx = view.GridX(x), gy = view.GridY(y);
        for (int i = symbols.Length - 1; i >= 0; i--)
        {
            var b = symbols[i].Bounds;
            if (gx >= b.X && gx <= (float)b.X + b.Width && gy >= b.Y && gy <= (float)b.Y + b.Height)
                return symbols[i];
        }
        foreach (var label in portLabels)
            if (label.Box.Contains(x,y)) return label.Symbol;
        return null;
    }

    private bool NearestPin(float x, float y, out SymbolView? owner, out GridPoint pin)
    {
        owner = null; pin = default;
        // At high density adjacent pins must still be individually addressable.
        float best = Math.Min(16 * density, Math.Max(3 * density, view.Scale * 0.56f));
        foreach (var symbol in symbols)
        {
            foreach (var terminal in symbol.Pins)
            {
                var p = terminal.Point;
                float d = Distance(view.X(p.X) - x, view.Y(p.Y) - y);
                if (d >= best) continue;
                best = d; pin = p; owner = symbol;
            }
        }
        return owner != null;
    }

    private float SegmentDistance(CircuitWire wire, float x, float y)
    {
        return CircuitTouchMath.SegmentDistance(x, y, view.X(wire.A.X), view.Y(wire.A.Y),
            view.X(wire.B.X), view.Y(wire.B.Y));
    }

    private CircuitWire? WireAt(float x, float y)
    {
        float best = Math.Min(11 * density, Math.Max(3 * density, view.Scale * 0.45f));
        CircuitWire? result = null;
        foreach (var wire in wires)
        {
            float d = SegmentDistance(wire, x, y);
            if (d >= best) continue;
            best = d; result = wire;
        }
        return result;
    }

    private GridPoint Magnet(float x, float y)
    {
        if (NearestPin(x, y, out _, out GridPoint pin)) return pin;
        float best = Math.Min(13 * density, view.Scale * 0.62f);
        GridPoint point = Snap(x, y);
        foreach (var wire in wires)
        {
            void Consider(GridPoint p)
            {
                float d = Distance(view.X(p.X) - x, view.Y(p.Y) - y);
                if (d < best) { best = d; point = p; }
            }
            Consider(wire.A); Consider(wire.B);
            if (SegmentDistance(wire,x,y) < best)
            {
                // Snap to an integer lattice point on the line; a rounded point off a diagonal is disconnected.
                long dx=(long)wire.B.X-wire.A.X, dy=(long)wire.B.Y-wire.A.Y;
                long a=Math.Abs(dx), b=Math.Abs(dy);
                while (b!=0) { (a,b)=(b,a%b); }
                if (a==0) continue;
                double t=((view.GridX(x)-wire.A.X)*dx+(view.GridY(y)-wire.A.Y)*dy)/
                    ((double)dx*dx+(double)dy*dy);
                long k=(long)Math.Clamp(Math.Round(t*a),0d,a);
                Consider(new GridPoint((int)(wire.A.X+dx/a*k),(int)(wire.A.Y+dy/a*k)));
            }
        }
        return point;
    }

    private bool GrabWireEnd(float x, float y)
    {
        if (selected == null || selection.Count != 1) return false;
        var wire = wires.FirstOrDefault(w => w.Id == selected);
        if (wire == null) return false;
        float a = Distance(x - view.X(wire.A.X), y - view.Y(wire.A.Y));
        float b = Distance(x - view.X(wire.B.X), y - view.Y(wire.B.Y));
        if (Math.Min(a,b) > Math.Min(18 * density, Math.Max(5 * density, view.Scale * 0.63f))) return false;
        firstEnd = a <= b;
        grabbedWire = wire;
        anchor = cursor = firstEnd ? wire.A : wire.B;
        gesture = Gesture.WireEnd;
        return true;
    }

    private void BeginTouch(MotionEvent e)
    {
        CancelGesture();
        Parent?.RequestDisallowInterceptTouchEvent(true);
        pointer = e.GetPointerId(0);
        float x = downX = lastX = e.GetX(), y = downY = lastY = e.GetY();
        moved = false; deltaX = deltaY = 0;
        anchor = cursor = Snap(x, y);
        if (BeginScroll(x,y)) return;
        if (tool == CanvasTool.Pan) { gesture = Gesture.Pan; return; }
        if (tool == CanvasTool.Place) { gesture = Gesture.Place; Invalidate(); return; }
        if (tool == CanvasTool.Marquee)
        {
            grabbed = BodyAt(x,y);
            if (grabbed == null) grabbedWire = WireAt(x,y);
            Guid? hit = grabbed?.Element.Id ?? grabbedWire?.Id;
            gesture = hit.HasValue && selection.Contains(hit.Value) ? Gesture.MoveGroup : Gesture.Marquee;
            return;
        }
        if (tool == CanvasTool.Simulate)
        {
            grabbed = BodyAt(x,y);
            if (grabbed != null)
                interaction = PickFrontPanel(grabbed,x,y) ?? (grabbed.Element.Id,grabbed.Element.Kind);
            if (interaction is {Kind:"Button"} button)
            {
                gesture = Gesture.Input;
                var control = simulation?.ResolveElement(button.Id) ?? grabbed?.Element;
                if (!bool.TryParse(control?.Get("IsToggle"),out bool toggle) || !toggle)
                {
                    pressedInput = button.Id;
                    InputChanged?.Invoke(button.Id, true);
                }
            }
            else gesture = grabbed == null ? Gesture.Canvas : Gesture.Symbol;
            return;
        }
        if (tool==CanvasTool.Select && GrabWireEnd(x,y)) return;
        if (tool == CanvasTool.Wire)
        {
            cursor = Magnet(x, y);
            anchor = route.Count==0 ? cursor : route[^1];
            gesture = Gesture.Wire;
        }
        else if (NearestPin(x, y, out grabbed, out var pin))
        {
            gesture = Gesture.Pin;
            anchor = cursor = pin;
        }
        else if ((grabbed = BodyAt(x,y)) != null) gesture = Gesture.Symbol;
        else if ((grabbedWire = WireAt(x,y)) != null) gesture = Gesture.Wire;
        else gesture = Gesture.Canvas;
        Invalidate();
    }

    private void UpdateTouch(float x, float y)
    {
        if (gesture==Gesture.Scrollbar) { DragScroll(x,y); return; }
        if (!moved && CrossedSlop(x, y, downX, downY, touchSlop))
        {
            moved = true;
            if ((tool == CanvasTool.Select && gesture == Gesture.Symbol && selection.Count > 1 && grabbed != null && selection.Contains(grabbed.Element.Id)) ||
                (gesture == Gesture.Wire && grabbedWire != null && selection.Contains(grabbedWire.Id)))
                gesture = Gesture.MoveGroup;
            if (gesture == Gesture.MoveGroup)
                foreach (var s in symbols.Where(s => selection.Contains(s.Element.Id)))
                    foreach (var p in s.Pins) movingPins.Add(p.Point);
            if (gesture == Gesture.Canvas || (tool == CanvasTool.Simulate && gesture == Gesture.Symbol) ||
                (grabbedWire != null && gesture == Gesture.Wire))
                gesture = Gesture.Pan;
            if (gesture == Gesture.Input)
            {
                if (pressedInput.HasValue) InputChanged?.Invoke(pressedInput.Value,false);
                pressedInput = null;
                gesture = Gesture.Pan;
            }
            if (gesture == Gesture.Symbol && grabbed != null) SelectedId = grabbed.Element.Id;
        }
        if (!moved) return;
        switch (gesture)
        {
            case Gesture.Pan:
                view.Pan(x - lastX, y - lastY);
                break;
            case Gesture.Symbol:
            case Gesture.MoveGroup:
                deltaX = RoundGrid((x - downX) / view.Scale);
                deltaY = RoundGrid((y - downY) / view.Scale);
                break;
            case Gesture.Place: cursor = Snap(x,y); break;
            case Gesture.Pin:
            case Gesture.Wire:
            case Gesture.WireEnd: cursor = Magnet(x,y); break;
        }
        lastX = x; lastY = y;
        Invalidate();
    }

    private void FinishTouch(float x, float y, long time)
    {
        UpdateTouch(x,y);
        if (!moved) PerformClick();
        switch (gesture)
        {
            // A toggle commits on a confirmed tap. A second finger or a pan leaves it untouched.
            // Momentary buttons deliver down immediately and release in CancelGesture.
            case Gesture.Input when !moved && pressedInput==null && interaction is {Kind:"Button"} button:
                InputChanged?.Invoke(button.Id,true); InputChanged?.Invoke(button.Id,false);
                break;
            case Gesture.MoveGroup when moved:
                if (deltaX != 0 || deltaY != 0) MoveSelectionRequested?.Invoke(selection.ToArray(),deltaX,deltaY);
                break;
            case Gesture.Marquee:
                if (moved) SelectRectangle(x,y);
                else if (grabbed?.Element.Id is Guid symbolId) SelectedId = symbolId;
                else SelectedId = grabbedWire?.Id;
                break;
            case Gesture.Symbol when grabbed != null:
                var element = grabbed.Element;
                if (moved)
                {
                    if (deltaX != 0 || deltaY != 0)
                        MoveRequested?.Invoke(element.Id, element.Position.X + deltaX, element.Position.Y + deltaY);
                }
                else if (tool == CanvasTool.Simulate && interaction is {Kind:"InputPin" or "Constant" or "Sensor" or "Memory" or "GraphicsArray"} input)
                {
                    InputChanged?.Invoke(input.Id, true); InputChanged?.Invoke(input.Id, false);
                }
                else SelectElement(element.Id, time);
                break;
            case Gesture.Canvas when !moved:
                SelectedId = null; lastTap = null;
                break;
            case Gesture.Pin:
                if (moved) Connect(anchor, Magnet(x,y));
                else if (grabbed != null) SelectElement(grabbed.Element.Id, time);
                break;
            case Gesture.Wire when grabbedWire != null:
                if (!moved) SelectedId = grabbedWire.Id;
                break;
            case Gesture.Wire:
                var end = Magnet(x,y);
                if (moved)
                {
                    if (route.Count==0) route.Add(anchor);
                    FinishRoute(end);
                }
                else if (route.Count==0) route.Add(end);
                else if (end==route[^1] || IsWireTarget(end)) FinishRoute(end);
                else route.Add(end);
                break;
            case Gesture.WireEnd when moved && grabbedWire != null:
                cursor = Magnet(x,y);
                if (cursor != anchor) WireEndRequested?.Invoke(grabbedWire.Id, firstEnd, cursor.X, cursor.Y);
                break;
            case Gesture.Place:
                var point = Snap(x,y);
                PlaceRequested?.Invoke(point.X, point.Y);
                break;
        }
        CancelGesture();
        Parent?.RequestDisallowInterceptTouchEvent(false);
    }

    private void SelectRectangle(float x, float y)
    {
        float l = view.GridX(Math.Min(x,downX)), r = view.GridX(Math.Max(x,downX));
        float t = view.GridY(Math.Min(y,downY)), b = view.GridY(Math.Max(y,downY));
        bool Inside(GridPoint p) => p.X >= l && p.Y >= t && p.X <= r && p.Y <= b;
        var parts = symbols.Where(s => s.Bounds.X <= r && s.Bounds.Y <= b &&
            (float)s.Bounds.X + s.Bounds.Width >= l && (float)s.Bounds.Y + s.Bounds.Height >= t);
        SetSelection(parts.Select(s => s.Element.Id).Concat(wires.Where(w => Inside(w.A) && Inside(w.B)).Select(w=>w.Id)));
    }

    private void SelectElement(Guid id, long time)
    {
        SelectedId = id;
        if (lastTap == id && time - lastTapTime <= ViewConfiguration.DoubleTapTimeout)
        {
            lastTap = null;
            OpenRequested?.Invoke(id);
        }
        else { lastTap = id; lastTapTime = time; }
    }

    private void Connect(GridPoint a, GridPoint b)
    {
        if (a != b) WireRequested?.Invoke(a.X, a.Y, b.X, b.Y);
    }

    private bool IsWireTarget(GridPoint p)
    {
        foreach (var symbol in symbols)
            if (symbol.Pins.Any(pin=>pin.Point==p)) return true;
        foreach (var w in wires)
        {
            if (p.X < Math.Min(w.A.X,w.B.X) || p.X > Math.Max(w.A.X,w.B.X) ||
                p.Y < Math.Min(w.A.Y,w.B.Y) || p.Y > Math.Max(w.A.Y,w.B.Y)) continue;
            if (((decimal)p.X-w.A.X)*((decimal)w.B.Y-w.A.Y)==
                ((decimal)p.Y-w.A.Y)*((decimal)w.B.X-w.A.X)) return true;
        }
        return false;
    }

    private void FinishRoute(GridPoint end)
    {
        if (route[^1]!=end) route.Add(end);
        var points=route.ToArray();
        route.Clear();
        if (points.Length==2) Connect(points[0],points[1]);
        else if (points.Length>2) PolylineRequested?.Invoke(points);
    }

    private void CancelGesture()
    {
        var release = pressedInput;
        pressedInput = null;
        interaction = null;
        gesture = Gesture.None; moved = false;
        deltaX = deltaY = 0; grabbed = null; grabbedWire = null;
        movingPins.Clear();
        if (release.HasValue) InputChanged?.Invoke(release.Value, false);
        Invalidate();
    }

    private void BeginScale(MotionEvent e, int skip)
    {
        CancelGesture();
        lastTap = null;
        int a = 0; if (a == skip) a++;
        int b = a + 1; if (b == skip) b++;
        pointer = e.GetPointerId(a);
        if (b >= e.PointerCount)
        {
            gesture = Gesture.Pan; moved = true;
            lastX = downX = e.GetX(a); lastY = downY = e.GetY(a);
            return;
        }
        scalePointer = e.GetPointerId(b);
        float ax = e.GetX(a), ay = e.GetY(a), bx = e.GetX(b), by = e.GetY(b);
        lastX = (ax + bx) / 2; lastY = (ay + by) / 2;
        span = Distance(ax - bx, ay - by);
        gesture = Gesture.Scale;
    }

    private void ScaleTouch(MotionEvent e)
    {
        int a = e.FindPointerIndex(pointer), b = e.FindPointerIndex(scalePointer);
        if (a < 0 || b < 0) return;
        float ax = e.GetX(a), ay = e.GetY(a), bx = e.GetX(b), by = e.GetY(b);
        float cx = (ax + bx) / 2, cy = (ay + by) / 2, distance = Distance(ax - bx, ay - by);
        view.Pinch(lastX, lastY, cx, cy, span >= density && distance >= density ? distance / span : 1);
        lastX = cx; lastY = cy; span = distance;
        Invalidate();
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e == null) return false;
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down: BeginTouch(e); break;
            case MotionEventActions.PointerDown: BeginScale(e,-1); break;
            case MotionEventActions.PointerUp: BeginScale(e,e.ActionIndex); break;
            case MotionEventActions.Move:
                if (gesture == Gesture.Scale) ScaleTouch(e);
                else
                {
                    int i = e.FindPointerIndex(pointer);
                    if (i >= 0) UpdateTouch(e.GetX(i), e.GetY(i));
                }
                break;
            case MotionEventActions.Up: FinishTouch(e.GetX(), e.GetY(), e.EventTime); break;
            case MotionEventActions.Cancel:
                route.Clear(); CancelGesture(); Parent?.RequestDisallowInterceptTouchEvent(false);
                break;
        }
        return true;
    }

    public override bool PerformClick()
    {
        base.PerformClick();
        return true;
    }

    protected override void OnDetachedFromWindow()
    {
        CancelGesture();
        base.OnDetachedFromWindow();
    }
}
