// SPDX-License-Identifier: GPL-3.0-only
using Android.Views;
using LogicCircuit.Editor;
using static LogicCircuit.AndroidPilot.CircuitTouchMath;

namespace LogicCircuit.AndroidPilot;

public sealed partial class CircuitCanvas
{
    private enum Gesture { None, Canvas, Symbol, Pin, Wire, WireEnd, ExtendWire, Reconnect, Place, Pan, Scale, Input, Marquee, MoveGroup, Scrollbar, SelectionMenu }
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
    private float lastTapX,lastTapY;
    private Java.Lang.Runnable? probeInspection;
    private Java.Lang.Runnable? selectionHold;
    private Guid? selectionHoldTarget;
    private (float X,float Y,long Released)? blankTap;
    private long downTime;
    private (Guid Wire,bool First)? pendingReconnect;
    private float EndpointRadius=>Math.Min(18*density,Math.Max(4*density,view.Scale*.65f));

    public event Action<float,float>? SelectionMenuRequested;

    private void ForgetTaps()
    {
        lastTap=null; blankTap=null;
    }

    private void ArmSelectionHold(Guid? id)
    {
        if (id is not Guid target || !selection.Contains(target) || simulation!=null || SelectionMenuRequested==null) return;
        selectionHoldTarget=target;
        selectionHold??=new Java.Lang.Runnable(ShowSelectionMenu);
        long remaining=downTime+ViewConfiguration.LongPressTimeout-global::Android.OS.SystemClock.UptimeMillis();
        PostDelayed(selectionHold,Math.Max(0,remaining));
    }

    private void CancelSelectionHold()
    {
        if (selectionHoldTarget.HasValue && selectionHold!=null) RemoveCallbacks(selectionHold);
        selectionHoldTarget=null;
    }

    private void ShowSelectionMenu()
    {
        var target=selectionHoldTarget;
        CancelSelectionHold();
        if (target is not Guid id || !selection.Contains(id) || moved || simulation!=null ||
            tool is not (CanvasTool.Select or CanvasTool.Marquee) || SelectionMenuRequested==null) return;
        gesture=Gesture.SelectionMenu;
        ForgetTaps();
        PerformHapticFeedback(FeedbackConstants.LongPress);
        SelectionMenuRequested(downX,downY);
    }

    private void CheckSelectionHold(long time)
    {
        // Android can deliver a queued UP before a delayed callback when its UI thread was busy.
        if (selectionHoldTarget.HasValue && time-downTime>=ViewConfiguration.LongPressTimeout) ShowSelectionMenu();
    }

    private void InspectProbe()
    {
        if (simulation==null || moved || gesture!=Gesture.Symbol || interaction is not {Kind:"Probe"} probe) return;
        string name=simulation.ResolveElement(probe.Id)?.Get("Name","Probe") ?? "Probe";
        using var message=global::Android.Widget.Toast.MakeText(Context,$"{name} = {simulation.ReadSymbol(probe.Id)}",
            global::Android.Widget.ToastLength.Short);
        PerformHapticFeedback(FeedbackConstants.LongPress);
        message?.Show();
    }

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
        GridPoint point = Snap(x, y);
        float best=float.PositiveInfinity;
        if (NearestPin(x,y,out _,out var pin))
        {
            point=pin; best=Distance(view.X(pin.X)-x,view.Y(pin.Y)-y);
        }
        float segmentRadius=Math.Min(13*density,view.Scale*.62f);
        float endRadius=EndpointRadius;
        foreach (var wire in wires)
        {
            void Consider(GridPoint p,float radius)
            {
                float d = Distance(view.X(p.X) - x, view.Y(p.Y) - y);
                if (d<=radius && d<best) {best=d;point=p;}
            }
            Consider(wire.A,endRadius); Consider(wire.B,endRadius);
            if (SegmentDistance(wire,x,y)<Math.Min(best,segmentRadius))
            {
                // Snap to an integer lattice point on the line; a rounded point off a diagonal is disconnected.
                long dx=(long)wire.B.X-wire.A.X, dy=(long)wire.B.Y-wire.A.Y;
                long a=Math.Abs(dx), b=Math.Abs(dy);
                while (b!=0) { (a,b)=(b,a%b); }
                if (a==0) continue;
                double t=((view.GridX(x)-wire.A.X)*dx+(view.GridY(y)-wire.A.Y)*dy)/
                    ((double)dx*dx+(double)dy*dy);
                long k=(long)Math.Clamp(Math.Round(t*a),0d,a);
                Consider(new GridPoint((int)(wire.A.X+dx/a*k),(int)(wire.A.Y+dy/a*k)),segmentRadius);
            }
        }
        return point;
    }

    // Starting a wire needs a finger-sized target even at overview zoom. End placement still uses
    // the finer lattice-aware Magnet(), so adjacent grid cells remain distinct destinations.
    private GridPoint? StartNearFreeEnd(float x,float y)
    {
        float radius=Math.Clamp(view.Scale*.68f,12*density,18*density);
        float best=radius;
        GridPoint? hit=null;
        float FromFinger(GridPoint p)=>Distance(view.X(p.X)-x,view.Y(p.Y)-y);
        foreach (var p in freeWireEnds.Keys)
        {
            float d=FromFinger(p);
            if (d<=best) {hit=p;best=d;}
        }
        if (hit==null) return null;

        // An actual adjacent pin or junction takes priority if it is closer. Intermediate grid
        // cells on this same wire are not competing terminals when choosing the start.
        foreach (var p in contactPoints)
        {
            float d=FromFinger(p);
            if (d<best) {hit=p;best=d;}
        }
        if (best<=Math.Min(2*density,view.Scale*.24f)) return hit;
        if (BodyAt(x,y) is {} body && (!body.Pins.Any(pin=>pin.Point==hit.Value) ||
            best>Math.Min(16*density,Math.Max(3*density,view.Scale*.56f)))) return null;

        float ownDistance=best,otherDistance=float.PositiveInfinity;
        foreach (var w in wires)
        {
            float distance=SegmentDistance(w,x,y);
            if (w.A==hit.Value || w.B==hit.Value) ownDistance=Math.Min(ownDistance,distance);
            else otherDistance=Math.Min(otherDistance,distance);
        }
        // Direct contact with another conductor's shaft remains a shaft hit.
        if (otherDistance<=Math.Min(3*density,view.Scale*.25f) && otherDistance+density<ownDistance) return null;
        return hit;
    }

    private (CircuitWire Wire,bool First)? SelectedEndAt(float x,float y,GridPoint? broad)
    {
        if (selected == null || selection.Count != 1) return null;
        var wire = wires.FirstOrDefault(w => w.Id == selected);
        if (wire == null) return null;
        float a = Distance(x - view.X(wire.A.X), y - view.Y(wire.A.Y));
        float b = Distance(x - view.X(wire.B.X), y - view.Y(wire.B.Y));
        bool first=a<=b;
        var p=first?wire.A:wire.B;
        if (freeWireEnds.ContainsKey(p)) return broad==p ? (wire,first) : null;
        return Math.Min(a,b)<=EndpointRadius && (broad??Magnet(x,y))==p ? (wire,first) : null;
    }

    internal bool CanReconnectEndpoint(float x,float y) =>
        simulation==null && (tool is CanvasTool.Select or CanvasTool.Marquee) && SelectedEndAt(x,y,StartNearFreeEnd(x,y)).HasValue;

    internal bool BeginEndpointReconnect(float x,float y)
    {
        if (simulation!=null || tool is not (CanvasTool.Select or CanvasTool.Marquee) ||
            SelectedEndAt(x,y,StartNearFreeEnd(x,y)) is not {} end) return false;
        CancelGesture(); ForgetTaps(); route.Clear();
        pendingReconnect=(end.Wire.Id,end.First);
        Invalidate(); return true;
    }

    private void GrabWireEnd(CircuitWire wire,bool first,Gesture action)
    {
        firstEnd=first;
        grabbedWire = wire;
        anchor = cursor = firstEnd ? wire.A : wire.B;
        gesture=action;
    }

    private bool BeginSelectEndpoint(float x,float y)
    {
        if (freeWireEnds.Count==0 && selection.Count!=1) return false;
        var broad=StartNearFreeEnd(x,y);
        if (broad is GridPoint p && freeWireEnds.TryGetValue(p,out var free))
        {
            var action=selection.Count>1 && selection.Contains(free.Id) ? Gesture.MoveGroup : Gesture.ExtendWire;
            GrabWireEnd(free,p==free.A,action); ArmSelectionHold(free.Id);
            return true;
        }
        if (SelectedEndAt(x,y,broad) is {} end)
        {
            GrabWireEnd(end.Wire,end.First,Gesture.WireEnd); ArmSelectionHold(end.Wire.Id);
            return true;
        }
        if (broad is GridPoint pin && symbols.FirstOrDefault(s=>s.Pins.Any(t=>t.Point==pin)) is {} owner)
        {
            GrabPin(owner,pin,x,y);
            ArmSelectionHold(grabbed?.Element.Id ?? grabbedWire?.Id);
            return true;
        }
        return false;
    }

    private void GrabPin(SymbolView owner,GridPoint pin,float x,float y)
    {
        grabbed=owner;anchor=cursor=pin;gesture=Gesture.Pin;
        if (selection.Count<=1) return;
        if (selection.Contains(owner.Element.Id)) gesture=Gesture.Symbol;
        else if (WireAt(x,y) is {} wire && selection.Contains(wire.Id))
        { grabbed=null;grabbedWire=wire;gesture=Gesture.Wire; }
    }

    private void BeginTouch(MotionEvent e)
    {
        var firstTap=blankTap;
        blankTap=null;
        CancelGesture();
        Parent?.RequestDisallowInterceptTouchEvent(true);
        pointer = e.GetPointerId(0);
        float x = downX = lastX = e.GetX(), y = downY = lastY = e.GetY();
        downTime=e.EventTime;
        moved = false; deltaX = deltaY = 0;
        anchor = cursor = Snap(x, y);
        if (BeginScroll(x,y)) {pendingReconnect=null;return;}
        if (pendingReconnect is {} request)
        {
            pendingReconnect=null;
            if (selection.Count==1 && selected==request.Wire && wires.FirstOrDefault(w=>w.Id==request.Wire) is {} wire)
            {
                GrabWireEnd(wire,request.First,Gesture.Reconnect);
                cursor=Magnet(x,y); Invalidate(); return;
            }
        }
        if (tool == CanvasTool.Pan) { gesture = Gesture.Pan; return; }
        if (tool == CanvasTool.Place) { gesture = Gesture.Place; Invalidate(); return; }
        if (tool == CanvasTool.Marquee)
        {
            grabbed = BodyAt(x,y);
            if (grabbed == null) grabbedWire = WireAt(x,y);
            Guid? hit = grabbed?.Element.Id ?? grabbedWire?.Id;
            gesture = hit.HasValue && selection.Contains(hit.Value) ? Gesture.MoveGroup : Gesture.Marquee;
            ArmSelectionHold(hit);
            return;
        }
        if (tool == CanvasTool.Simulate)
        {
            grabbed = BodyAt(x,y);
            if (grabbed != null)
                interaction = PickFrontPanel(grabbed,x,y) ??
                    (simulation?.RuntimeId(grabbed.Element.Id) ?? grabbed.Element.Id,grabbed.Element.Kind);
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
            if (interaction is {Kind:"Probe"})
            {
                probeInspection??=new Java.Lang.Runnable(InspectProbe);
                PostDelayed(probeInspection,ViewConfiguration.LongPressTimeout);
            }
            return;
        }
        if (tool==CanvasTool.Select && BeginSelectEndpoint(x,y)) return;
        if (tool == CanvasTool.Wire)
        {
            cursor=route.Count==0 ? StartNearFreeEnd(x,y)??Magnet(x,y) : Magnet(x,y);
            anchor = route.Count==0 ? cursor : route[^1];
            gesture = Gesture.Wire;
        }
        else if (NearestPin(x,y,out var owner,out var pin)) GrabPin(owner!,pin,x,y);
        else if ((grabbed = BodyAt(x,y)) != null) gesture = Gesture.Symbol;
        else if ((grabbedWire = WireAt(x,y)) != null) gesture = Gesture.Wire;
        else if (tool==CanvasTool.Select && firstTap is {} tap && downTime>=tap.Released &&
                 downTime-tap.Released<=ViewConfiguration.DoubleTapTimeout &&
                 Distance(x-tap.X,y-tap.Y)<=doubleTapSlop)
            gesture=Gesture.Marquee;
        else gesture=Gesture.Canvas;
        if (tool==CanvasTool.Select) ArmSelectionHold(grabbed?.Element.Id ?? grabbedWire?.Id);
        Invalidate();
    }

    private void UpdateTouch(float x, float y)
    {
        if (gesture is Gesture.SelectionMenu or Gesture.None) return;
        if (gesture==Gesture.Scrollbar) { DragScroll(x,y); return; }
        if (!moved && CrossedSlop(x, y, downX, downY, touchSlop))
        {
            CancelSelectionHold();
            ForgetTaps();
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
            if (gesture==Gesture.Input && !pressedInput.HasValue) gesture=Gesture.Pan;
            if (gesture == Gesture.Symbol && grabbed != null) SelectedId = grabbed.Element.Id;
        }
        if (!moved) return;
        switch (gesture)
        {
            case Gesture.Pan:
                view.Pan(x - lastX, y - lastY);
                break;
            case Gesture.Input when pressedInput is Guid held:
                // A finger may drift across a wide momentary key while it is still held down.
                // Release when the finger actually leaves this particular control.
                var over=BodyAt(x,y);
                var handle=over==null ? null : PickFrontPanel(over,x,y)?.Id ?? simulation?.RuntimeId(over.Element.Id);
                if (handle!=held)
                {
                    pressedInput=null; InputChanged?.Invoke(held,false); gesture=Gesture.Pan;
                }
                break;
            case Gesture.Symbol:
            case Gesture.MoveGroup:
                deltaX = RoundGrid((x - downX) / view.Scale);
                deltaY = RoundGrid((y - downY) / view.Scale);
                break;
            case Gesture.Place: cursor = Snap(x,y); break;
            case Gesture.Pin:
            case Gesture.Wire:
            case Gesture.ExtendWire:
            case Gesture.Reconnect:
            case Gesture.WireEnd: cursor = Magnet(x,y); break;
        }
        lastX = x; lastY = y;
        Invalidate();
    }

    private void FinishTouch(float x, float y, long time)
    {
        UpdateTouch(x,y);
        CheckSelectionHold(time);
        if (!moved && gesture is not (Gesture.SelectionMenu or Gesture.None)) PerformClick();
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
                else if (tool==CanvasTool.Simulate)
                {
                    if (element.Kind=="Subcircuit") DoubleTap(element.Id,time);
                }
                else SelectElement(element.Id, time);
                break;
            case Gesture.Canvas when !moved:
                SelectedId = null; lastTap = null;
                if (tool==CanvasTool.Select && time>=downTime && time-downTime<ViewConfiguration.LongPressTimeout)
                    blankTap=(downX,downY,time);
                break;
            case Gesture.Pin:
                if (moved) Connect(anchor, Magnet(x,y));
                else if (grabbed != null) SelectElement(grabbed.Element.Id, time);
                break;
            case Gesture.ExtendWire when grabbedWire!=null:
                if (moved) Connect(anchor,Magnet(x,y));
                else SelectedId=grabbedWire.Id;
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
                else if (route.Count==0) route.Add(anchor);
                else if (end==route[^1] || IsWireTarget(end)) FinishRoute(end);
                else route.Add(end);
                break;
            case Gesture.Reconnect when grabbedWire!=null:
            case Gesture.WireEnd when moved && grabbedWire != null:
                cursor = Magnet(x,y);
                if (cursor!=anchor && (gesture!=Gesture.Reconnect || cursor!=(firstEnd?grabbedWire.B:grabbedWire.A)))
                    WireEndRequested?.Invoke(grabbedWire.Id,firstEnd,cursor.X,cursor.Y);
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
        DoubleTap(id,time);
    }

    private void DoubleTap(Guid id,long time)
    {
        if (lastTap == id && time-lastTapTime<=ViewConfiguration.DoubleTapTimeout &&
            Distance(downX-lastTapX,downY-lastTapY)<=touchSlop*3)
        {
            lastTap = null;
            OpenRequested?.Invoke(id);
        }
        else { lastTap=id; lastTapTime=time; lastTapX=downX; lastTapY=downY; }
    }

    private void Connect(GridPoint a, GridPoint b)
    {
        if (a==b || freeWireEnds.TryGetValue(a,out var original) && OnWire(b,original)) return;
        WireRequested?.Invoke(a.X,a.Y,b.X,b.Y);
    }

    private static bool OnWire(GridPoint p,CircuitWire wire)
    {
        var a=wire.A;var b=wire.B;
        return p.X>=Math.Min(a.X,b.X) && p.X<=Math.Max(a.X,b.X) &&
            p.Y>=Math.Min(a.Y,b.Y) && p.Y<=Math.Max(a.Y,b.Y) &&
            ((decimal)p.X-a.X)*((decimal)b.Y-a.Y)==((decimal)p.Y-a.Y)*((decimal)b.X-a.X);
    }

    private bool IsWireTarget(GridPoint p)
    {
        foreach (var symbol in symbols)
            if (symbol.Pins.Any(pin=>pin.Point==p)) return true;
        foreach (var w in wires) if (OnWire(p,w)) return true;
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
        CancelSelectionHold();
        if (probeInspection!=null) RemoveCallbacks(probeInspection);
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
        pendingReconnect=null;
        ForgetTaps();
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

    private void ReplayTouchHistory(MotionEvent e,int index)
    {
        // A batched pointer can cross slop and come back near DOWN before Android delivers it.
        for (int h=0;h<e.HistorySize;h++) UpdateTouch(e.GetHistoricalX(index,h),e.GetHistoricalY(index,h));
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
                    if (i>=0)
                    {
                        ReplayTouchHistory(e,i);
                        UpdateTouch(e.GetX(i),e.GetY(i));
                        CheckSelectionHold(e.EventTime);
                    }
                }
                break;
            case MotionEventActions.Up:
                ReplayTouchHistory(e,0); FinishTouch(e.GetX(),e.GetY(),e.EventTime);
                break;
            case MotionEventActions.Cancel:
                route.Clear(); pendingReconnect=null; ForgetTaps(); CancelGesture(); Parent?.RequestDisallowInterceptTouchEvent(false);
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
        pendingReconnect=null; ForgetTaps(); CancelGesture();
        base.OnDetachedFromWindow();
    }
}
