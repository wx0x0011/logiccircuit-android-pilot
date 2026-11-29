// SPDX-License-Identifier: GPL-3.0-only
using Android.Graphics;
using LogicCircuit.Editor;

namespace LogicCircuit.AndroidPilot;

public sealed partial class CircuitCanvas
{
    private static readonly Color Paper = Color.Rgb(239,239,239);
    private static readonly Color Grid = Color.Rgb(85,85,85);
    private static readonly Color Device = Color.White;
    private static readonly Color Ink = Color.Rgb(18,18,18);
    private static readonly Color Dim = Color.Rgb(73,79,85);
    private static readonly Color Copper = Color.Black;
    private static readonly Color High = Color.Rgb(0,112,40);
    private static readonly Color Floating = Color.Rgb(98,63,145);
    private static readonly Color Fault = Color.Rgb(182,22,32);
    private static readonly Color Accent = Color.Rgb(180,17,161);
    private readonly Dictionary<Guid, (object Memory, long Revision, Bitmap Bitmap)> bitmaps = new();
    private (float Step,float X,float Y,int W,int H) gridTile;
    private float[] gridDots=[];

    private void Stroke(Color color, float width)
    {
        paint.Color = color; paint.SetStyle(Paint.Style.Stroke); paint.StrokeWidth = width;
    }

    private void Fill(Color color) { paint.Color = color; paint.SetStyle(Paint.Style.Fill); }

    private void Text(Canvas c, string text, float x, float baseline, float size, float width, Color color,
        Paint.Align? align = null)
    {
        if (string.IsNullOrEmpty(text) || width < density * 3 || size < 4 * density) return;
        Fill(color); paint.TextSize = size; paint.TextAlign = align ?? Paint.Align.Center;
        if (paint.MeasureText(text) > width)
        {
            int count = paint.BreakText(text, true, width, null);
            if (count <= 0) return;
            text = text[..count];
        }
        c.DrawText(text, x, baseline, paint);
    }

    private Color SignalColor(string? value)
    {
        if (string.IsNullOrEmpty(value)) return Copper;
        if (value.Contains('?')) return Fault;
        if (value.Contains('z', StringComparison.OrdinalIgnoreCase)) return Floating;
        return value.Trim('0').Length > 0 ? High : Dim;
    }

    protected override void OnDraw(Canvas? c)
    {
        if (c == null) return;
        c.DrawColor(Paper);
        DrawGrid(c);
        labelWires.Clear();
        foreach (var wire in wires) DrawWire(c,wire);
        Fill(Copper);
        foreach (var p in junctions)
        {
            float x = view.X(p.X), y = view.Y(p.Y);
            if (x < 0 || y < 0 || x > Width || y > Height) continue;
            if (simulation != null) Fill(WireColor(simulation.ReadAt(p)));
            c.DrawCircle(x,y,Math.Clamp(view.Scale * .10f, 1.8f * density, 4 * density),paint);
        }
        PlacePortLabels();
        foreach (var symbol in symbols) DrawSymbol(c,symbol);
        DrawPortLabels(c);
        DrawPreview(c);
        DrawPalettePreview(c);
        DrawScrollbars(c);
    }

    private void DrawGrid(Canvas c)
    {
        float step = view.Scale;
        while (step < 7 * density) step *= 2;
        float sx = view.OffsetX % step, sy = view.OffsetY % step;
        if (sx < 0) sx += step;
        if (sy < 0) sy += step;
        float dot=Math.Clamp(view.Scale/52,.34f*density,1.15f*density);
        var next=(step,sx,sy,Width,Height);
        if (gridTile!=next)
        {
            int cols=Math.Max(0,(int)Math.Ceiling((Width-sx)/step));
            int rows=Math.Max(0,(int)Math.Ceiling((Height-sy)/step));
            if (gridDots.Length!=2*cols*rows) gridDots=new float[2*cols*rows];
            int i=0;
            for (int y=0;y<rows;y++) for (int x=0;x<cols;x++)
            { gridDots[i++]=sx+x*step; gridDots[i++]=sy+y*step; }
            gridTile=next;
        }
        Stroke(Grid,dot*2); paint.StrokeCap=Paint.Cap.Square;
        c.DrawPoints(gridDots,paint);
        paint.StrokeCap=Paint.Cap.Round;
    }

    private GridPoint MovedPin(GridPoint p)
    {
        if (gesture == Gesture.MoveGroup && moved && movingPins.Contains(p)) return new GridPoint(p.X+deltaX,p.Y+deltaY);
        if (gesture != Gesture.Symbol || !moved || grabbed == null) return p;
        foreach (var terminal in grabbed.Pins)
            if (terminal.Point == p) return new GridPoint(p.X + deltaX, p.Y + deltaY);
        return p;
    }

    private void DrawWire(Canvas c, CircuitWire wire)
    {
        var originalA=wire.A; var originalB=wire.B;
        var a=MovedPin(originalA); var b=MovedPin(originalB);
        bool active = selection.Contains(wire.Id);
        if (active && gesture == Gesture.MoveGroup && moved)
        {
            a = new GridPoint(wire.A.X+deltaX,wire.A.Y+deltaY);
            b = new GridPoint(wire.B.X+deltaX,wire.B.Y+deltaY);
        }
        if ((gesture==Gesture.Reconnect || gesture==Gesture.WireEnd && moved) && wire==grabbedWire)
        {
            if (firstEnd) a = cursor; else b = cursor;
        }
        float ax = view.X(a.X), ay = view.Y(a.Y), bx = view.X(b.X), by = view.Y(b.Y);
        if (Math.Max(ax,bx) < -8 || Math.Max(ay,by) < -8 ||
            Math.Min(ax,bx) > Width + 8 || Math.Min(ay,by) > Height + 8) return;
        labelWires.Add((ax,ay,bx,by));
        var color = active ? Accent : WireColor(simulation?.ReadWire(wire.Id));
        float stroke=Math.Clamp(view.Scale/18,.7f,2.4f*density);
        Stroke(color,active ? stroke+1.1f*density : stroke);
        c.DrawLine(ax,ay,bx,by,paint);
        if (simulation!=null || hideScrollbars) return;
        bool single=active && selection.Count==1;
        Handle(originalA,ax,ay,true); Handle(originalB,bx,by,false);

        void Handle(GridPoint original,float x,float y,bool first)
        {
            bool free=freeWireEnds.ContainsKey(original);
            if (!free && !single) return;
            float radius=single?5*density:Math.Clamp(view.Scale*.16f,1.35f*density,3.6f*density);
            Fill(Paper);
            if (free) c.DrawCircle(x,y,radius,paint);
            else c.DrawRect(x-radius,y-radius,x+radius,y+radius,paint);
            Stroke(active?Accent:Dim,(single?1.6f:1)*density);
            if (free) c.DrawCircle(x,y,radius,paint);
            else c.DrawRect(x-radius,y-radius,x+radius,y+radius,paint);
            if (pendingReconnect is {} request && request.Wire==wire.Id && request.First==first)
                c.DrawCircle(x,y,radius+3*density,paint);
        }
    }

    private void DrawPreview(Canvas c)
    {
        if (gesture == Gesture.Marquee && moved)
        {
            float l=Math.Min(downX,lastX),r=Math.Max(downX,lastX),t=Math.Min(downY,lastY),b=Math.Max(downY,lastY);
            Fill(Color.Argb(38,204,26,186)); c.DrawRect(l,t,r,b,paint);
            Stroke(Accent,density); c.DrawRect(l,t,r,b,paint);
        }
        if (route.Count>0 || gesture==Gesture.Wire && grabbedWire==null || (gesture is Gesture.Pin or Gesture.ExtendWire) && moved)
        {
            var a = route.Count>0 ? route[^1] : anchor;
            var b = gesture is Gesture.Wire or Gesture.Pin or Gesture.ExtendWire ? cursor : a;
            Stroke(Accent,2 * density);
            for (int i=1; i<route.Count; i++)
                c.DrawLine(view.X(route[i-1].X),view.Y(route[i-1].Y),view.X(route[i].X),view.Y(route[i].Y),paint);
            c.DrawLine(view.X(a.X), view.Y(a.Y), view.X(b.X), view.Y(b.Y), paint);
            c.DrawCircle(view.X(a.X), view.Y(a.Y),6 * density, paint);
            if (a != b) c.DrawCircle(view.X(b.X), view.Y(b.Y),6 * density, paint);
        }
        if (gesture == Gesture.Place)
        {
            Stroke(Accent, 1.4f * density);
            float x = view.X(cursor.X), y = view.Y(cursor.Y), r = 9 * density;
            c.DrawLine(x-r,y,x+r,y,paint); c.DrawLine(x,y-r,x,y+r,paint);
        }
    }

    private void DrawSymbol(Canvas c, SymbolView s)
    {
        var b = s.Bounds;
        bool active = selection.Contains(s.Element.Id);
        bool moving = moved && ((gesture == Gesture.Symbol && grabbed == s) || (gesture == Gesture.MoveGroup && active));
        int dx = moving ? deltaX : 0, dy = moving ? deltaY : 0;
        float left = view.X((float)b.X + dx), top = view.Y((float)b.Y + dy);
        float w = Math.Max(1f, view.Scale * b.Width), h = Math.Max(1f, view.Scale * b.Height);
        if (left + w < -10 || top + h < -10 || left > Width + 10 || top > Height + 10) return;
        if (active)
        {
            float pad = 3 * density;
            Stroke(Accent,1.25f * density);
            c.DrawRoundRect(left-pad,top-pad,left+w+pad,top+h+pad,4*density,4*density,paint);
        }
        // Leads extend into the filled symbol. Its silhouette masks the inner ends, including curved gates.
        Stroke(Ink,Math.Clamp(view.Scale*.055f,.7f*density,1.6f*density));
        foreach (var pin in s.Pins)
        {
            float px=view.X((float)pin.Point.X+dx), py=view.Y((float)pin.Point.Y+dy);
            float verticalEdge=Math.Min(Math.Abs(px-left),Math.Abs(px-left-w));
            float horizontalEdge=Math.Min(Math.Abs(py-top),Math.Abs(py-top-h));
            if (verticalEdge <= horizontalEdge) c.DrawLine(px,py,left+w/2,py,paint);
            else c.DrawLine(px,py,px,top+h/2,paint);
        }
        DrawOrientedBody(c,s.Element,left,top,w,h,s.Element.Id,s.Children,s.Pins,s.Bounds);
        if (s.Element.Kind == "TextNote") return;

        foreach (var pin in s.Pins)
        {
            float x = view.X((float)pin.Point.X + dx), y = view.Y((float)pin.Point.Y + dy);
            float radius = Math.Clamp(view.Scale/6, .85f*density, 8*density);
            bool inverted=pin.IsOutput && s.Element.Inverted && s.Element.Kind is "And" or "Or" or "Xor" or "Not";
            var pinColor=WireColor(simulation?.ReadAt(pin.Point));
            Fill(inverted ? Device : pinColor); c.DrawCircle(x,y,radius,paint);
            if (inverted) { Stroke(pinColor,Math.Max(.8f*density,view.Scale/18)); c.DrawCircle(x,y,radius,paint); }
        }
    }

    private void DrawBody(Canvas c, CircuitElement el, float w, float h, Guid? runtimeId)
    {
        float inset = Math.Min(view.Scale * .24f, Math.Min(w,h)*.16f);
        float l = inset, t = inset, r = w - inset, b = h - inset;
        float cx = w/2, cy = h/2;
        float sw = Math.Clamp(view.Scale*.065f,.8f*density,2.1f*density);
        float font = Math.Min(Math.Min(h*.38f,view.Scale*.84f),17*density);
        string kind = el.Kind;
        if (kind == "TextNote")
        {
            DrawRichNote(c,el,w,h);
            return;
        }
        string signal = runtimeId.HasValue ? simulation?.ReadSymbol(runtimeId.Value) ?? "" : "";
        bool gate = kind is "And" or "Or" or "Xor" or "Not" or "TriState1" or "TriState2";
        if (gate) { DrawDesktopGate(c,kind,w,h,sw); return; }
        if (kind=="Led") { DrawDesktopLed(c,w,h,signal,sw); return; }
        if (kind=="Splitter") { DrawDesktopSplitter(c,w,h); return; }
        string shape=kind=="Subcircuit" ? el.Get("CircuitShape") : "";
        if (shape is "Mux" or "Demux" or "Alu" or "FlipFlop") DrawCircuitOutline(c,shape,w,h,sw);
        else DrawDeviceFrame(c,kind,w,h,sw,kind=="Button" && (signal is "0" or "1") && ((signal=="1")^el.Inverted));
        if (kind=="Subcircuit") return;
        if (kind=="Button" || kind=="Probe")
        {
            DrawControlFace(c,el,w,h,signal);
            return;
        }
        if (kind=="Clock") { DrawDesktopClock(c,w,h); return; }
        if (kind=="Sound") { DrawDesktopSpeaker(c,w,h,sw); return; }
        if (runtimeId.HasValue && portLabelIds.Contains(runtimeId.Value))
        {
            string face=signal.Length>0 ? signal : el.Label;
            if (!string.IsNullOrWhiteSpace(face))
                Text(c,face,cx,cy+font*.33f,font,w-1.4f*inset,kind=="Probe" ? High : Ink);
            return;
        }
        if (kind == "SevenSegment")
        {
            DrawSevenSegment(c,l,t,r,b,signal);
            return;
        }
        if (kind=="GraphicsArray")
        {
            if (!runtimeId.HasValue || !DrawFrameBuffer(c,runtimeId.Value,l,t,r,b))
            { Fill(Color.Black); c.DrawRect(l,t,r,b,paint); }
            return;
        }
        if (kind=="LedMatrix") { DrawMatrix(c,el,runtimeId,l,t,r,b); return; }

        string label = el.Label;
        if (string.IsNullOrWhiteSpace(label) || label == kind)
            label = kind switch {
                "InputPin" => "IN", "OutputPin" => "OUT", "Button" => "SW", "Probe" => "Q",
                "Clock" => "CLK", "Memory" => "MEM", "Splitter" => "BUS",
                "GraphicsArray" => "PIX", "LedMatrix" => "LED", "Sound" => "♪", _ => kind
            };
        if (kind == "Constant" && signal.Length == 0) signal = el.Get("Value","0");
        bool showValue = signal.Length > 0 && kind is "InputPin" or "OutputPin" or "Button" or "Probe" or "Sensor" or "Constant" or "Clock";
        if (showValue)
        {
            float desc = Math.Min(h*.20f,font*.72f);
            Text(c,label,cx,cy-desc*.12f,desc,w-3*inset,Dim);
            Text(c,signal,cx,cy+font*.90f,font,w-3*inset,SignalColor(signal));
        }
        else Text(c,label,cx,cy+font*.33f,font,w-3*inset,Ink);
    }

    private void DrawCircuitOutline(Canvas c,string shape,float w,float h,float line)
    {
        float inset = Math.Min(h*.25f,view.Scale*2/3);
        float indent = Math.Min(w*.32f,view.Scale*5/6);
        bool reverse = shape == "Demux";
        bool sloped = shape != "FlipFlop";
        gatePath.Reset();
        gatePath.MoveTo(0,reverse ? inset : 0);
        gatePath.LineTo(w,sloped && !reverse ? inset : 0);
        gatePath.LineTo(w,sloped && !reverse ? h-inset : h);
        gatePath.LineTo(0,reverse ? h-inset : h);
        if (shape == "Alu")
        {
            gatePath.LineTo(0,h/2+inset); gatePath.LineTo(indent,h/2); gatePath.LineTo(0,h/2-inset);
        }
        gatePath.Close();
        Fill(Device); c.DrawPath(gatePath,paint);
        Stroke(Ink,line); c.DrawPath(gatePath,paint);
        if (shape == "FlipFlop")
        {
            float x = Math.Min(w*.25f,view.Scale*11/18);
            c.DrawLine(x,0,x,h,paint);
        }
    }

    private void DrawSevenSegment(Canvas c, float l, float t, float r, float b, string value)
    {
        c.Save(); c.Translate(l,t); c.Scale((r-l)/54,(b-t)/90);
        c.Translate(8,1); c.Skew(-.14f,0);
        void Segment(int i,float x,float y,float endX,float endY)
        {
            bool lit=value.Length>i && value[i]=='1';
            Fill(lit ? SegmentOn : value.Length>i && value[i]=='0' ? Color.Gray : SegmentOff);
            bool horizontal=y==endY;
            float dx=horizontal?2.5f:0,dy=horizontal?0:2.5f;
            gatePath.Reset(); gatePath.MoveTo(x-dx,y-dy);
            gatePath.LineTo(x+dy,y-dx); gatePath.LineTo(endX+dy,endY-dx);
            gatePath.LineTo(endX+dx,endY+dy); gatePath.LineTo(endX-dy,endY+dx);
            gatePath.LineTo(x-dy,y+dx); gatePath.Close();
            c.DrawPath(gatePath,paint);
        }
        Segment(0,12,9,39,9); Segment(1,42,12,42,41); Segment(2,42,47,42,76);
        Segment(3,12,79,39,79); Segment(4,9,47,9,76); Segment(5,9,12,9,41); Segment(6,12,44,39,44);
        Fill(value.Length>7 && value[7]=='1' ? SegmentOn : value.Length>7 && value[7]=='0' ? Color.Gray : SegmentOff);
        c.DrawCircle(48,80,3,paint); c.Restore();
    }

    private bool DrawFrameBuffer(Canvas c, Guid runtimeId, float l, float t, float r, float b)
    {
        var mem = simulation?.GetMemory(runtimeId);
        if (mem == null || mem.Width <= 0 || mem.Height <= 0) return false;
        if (!bitmaps.TryGetValue(runtimeId,out var frame) || !ReferenceEquals(frame.Memory,mem) || frame.Revision != mem.Revision)
        {
            int w = mem.Width, h = mem.Height;
            var pixels = new int[w*h];
            for (int y=0; y<h; y++) for (int x=0; x<w; x++)
                pixels[y*w+x] = mem.PixelArgb(x,y);
            var bitmap = Bitmap.CreateBitmap(pixels,w,h,Bitmap.Config.Argb8888!)!;
            frame.Bitmap?.Dispose();
            frame = (mem,mem.Revision,bitmap); bitmaps[runtimeId] = frame;
        }
        Fill(Color.White); paint.FilterBitmap = false;
        using var area = new RectF(l,t,r,b);
        c.DrawBitmap(frame.Bitmap,null,area,paint);
        return true;
    }

    private void DrawMatrix(Canvas c,CircuitElement el,Guid? runtimeId,float l,float t,float r,float b)
    {
        var device=runtimeId.HasValue?simulation?.GetDisplayMatrix(runtimeId.Value):null;
        int Number(string key)=>int.TryParse(el.Get(key),out int n)?Math.Clamp(n,1,10):1;
        int rows=device?.Rows ?? Number("Rows"), cols=device?.Columns ?? Number("Columns");
        if (rows<=0 || cols<=0) return;
        float cw=(r-l)/cols,ch=(b-t)/rows;
        bool square = el.Get("CellShape") == "Square";
        for (int y=0; y<rows; y++)
        for (int x=0; x<cols; x++)
        {
            Fill(device==null ? Color.Rgb(61,61,61):new Color(device.ColorArgb(y,x)));
            if (square) c.DrawRect(l+(x+.1f)*cw,t+(y+.1f)*ch,l+(x+.9f)*cw,t+(y+.9f)*ch,paint);
            else
            {
                float cx=l+(x+.5f)*cw, cy=t+(y+.5f)*ch, radius=Math.Min(cw,ch)*.43f;
                c.DrawCircle(cx,cy,radius,paint);
                Stroke(Ink,Math.Min(Math.Max(.65f*density,view.Scale/18),radius*.25f));
                c.DrawCircle(cx,cy,radius,paint);
            }
        }
    }

    private void ReleaseBitmaps()
    {
        foreach (var frame in bitmaps.Values) frame.Bitmap.Dispose();
        bitmaps.Clear();
    }
}
