// SPDX-License-Identifier: Apache-2.0
using Android.Graphics;
using LogicCircuit.Editor;

namespace LogicCircuit.AndroidPilot;

public sealed partial class CircuitCanvas
{
    private static readonly Color Paper = Color.Rgb(17, 26, 39);
    private static readonly Color Grid = Color.Rgb(57, 74, 89);
    private static readonly Color Device = Color.Rgb(30, 46, 62);
    private static readonly Color Ink = Color.Rgb(193, 213, 225);
    private static readonly Color Dim = Color.Rgb(123, 148, 166);
    private static readonly Color Copper = Color.Rgb(134, 164, 182);
    private static readonly Color High = Color.Rgb(100, 220, 193);
    private static readonly Color Floating = Color.Rgb(172, 150, 206);
    private static readonly Color Accent = Color.Rgb(255, 191, 102);
    private readonly Dictionary<Guid, (object Memory, long Revision, Bitmap Bitmap)> bitmaps = new();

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
        if (value.Contains('?')) return Accent;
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
            if (simulation != null) Fill(SignalColor(simulation.ReadAt(p)));
            c.DrawCircle(x,y,Math.Clamp(view.Scale * .10f, 1.8f * density, 4 * density),paint);
        }
        PlacePortLabels();
        foreach (var symbol in symbols) DrawSymbol(c,symbol);
        DrawPortLabels(c);
        DrawPreview(c);
    }

    private void DrawGrid(Canvas c)
    {
        float step = view.Scale;
        while (step < 13 * density) step *= 2;
        float sx = view.OffsetX % step, sy = view.OffsetY % step;
        if (sx < 0) sx += step;
        if (sy < 0) sy += step;
        Fill(Grid);
        for (float y = sy; y < Height; y += step)
            for (float x = sx; x < Width; x += step) c.DrawCircle(x,y,density * .78f,paint);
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
        var a = MovedPin(wire.A); var b = MovedPin(wire.B);
        bool active = selection.Contains(wire.Id);
        if (active && gesture == Gesture.MoveGroup && moved)
        {
            a = new GridPoint(wire.A.X+deltaX,wire.A.Y+deltaY);
            b = new GridPoint(wire.B.X+deltaX,wire.B.Y+deltaY);
        }
        if (gesture == Gesture.WireEnd && moved && wire == grabbedWire)
        {
            if (firstEnd) a = cursor; else b = cursor;
        }
        float ax = view.X(a.X), ay = view.Y(a.Y), bx = view.X(b.X), by = view.Y(b.Y);
        if (Math.Max(ax,bx) < -8 || Math.Max(ay,by) < -8 ||
            Math.Min(ax,bx) > Width + 8 || Math.Min(ay,by) > Height + 8) return;
        labelWires.Add((ax,ay,bx,by));
        var color = active ? Accent : SignalColor(simulation?.ReadWire(wire.Id));
        Stroke(color, density * (active ? 2.9f : 1.65f));
        c.DrawLine(ax,ay,bx,by,paint);
        if (active && selection.Count == 1)
        {
            foreach (var p in new[]{a,b})
            {
                Fill(Paper); c.DrawCircle(view.X(p.X),view.Y(p.Y),5 * density,paint);
                Stroke(Accent,1.8f * density); c.DrawCircle(view.X(p.X),view.Y(p.Y),5 * density,paint);
            }
        }
    }

    private void DrawPreview(Canvas c)
    {
        if (gesture == Gesture.Marquee && moved)
        {
            float l=Math.Min(downX,lastX),r=Math.Max(downX,lastX),t=Math.Min(downY,lastY),b=Math.Max(downY,lastY);
            Fill(Color.Argb(38,255,191,102)); c.DrawRect(l,t,r,b,paint);
            Stroke(Accent,density); c.DrawRect(l,t,r,b,paint);
        }
        if (route.Count>0 || gesture == Gesture.Wire && grabbedWire == null || gesture == Gesture.Pin && moved)
        {
            var a = route.Count>0 ? route[^1] : anchor;
            var b = gesture is Gesture.Wire or Gesture.Pin ? cursor : a;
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
        DrawOrientedBody(c,s.Element,left,top,w,h,s.Element.Id,s.Children);
        if (s.Element.Kind == "TextNote") return;

        foreach (var pin in s.Pins)
        {
            float x = view.X((float)pin.Point.X + dx), y = view.Y((float)pin.Point.Y + dy);
            float radius = Math.Clamp(view.Scale * .105f, .9f*density, 4*density);
            Fill(pin.IsOutput ? High : Ink); c.DrawCircle(x,y,radius,paint);
            if (s.Element.Kind == "Subcircuit" && view.Scale >= 10 * density && !string.IsNullOrWhiteSpace(pin.Name))
            {
                float pad = radius + 2*density, font = Math.Min(view.Scale * .45f, 10*density);
                if (Math.Abs(x-left) <= 1) Text(c,pin.Name,x+pad,y+font*.33f,font,w*.32f,Dim,Paint.Align.Left);
                else if (Math.Abs(x-left-w) <= 1) Text(c,pin.Name,x-pad,y+font*.33f,font,w*.32f,Dim,Paint.Align.Right);
            }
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
        if (gate)
        {
            gatePath.Reset();
            if (kind == "And")
            {
                gatePath.MoveTo(l,t); gatePath.LineTo(cx,t);
                gatePath.CubicTo(r,t,r,cy*.87f,r,cy);
                gatePath.CubicTo(r,b,cx+(r-cx)*.35f,b,cx,b); gatePath.LineTo(l,b);
            }
            else if (kind is "Or" or "Xor")
            {
                float lip = (r-l)*.16f, gx = kind == "Xor" ? l + lip : l;
                gatePath.MoveTo(gx,t); gatePath.QuadTo(cx+(r-cx)*.25f,t,r,cy);
                gatePath.QuadTo(cx+(r-cx)*.25f,b,gx,b); gatePath.QuadTo(gx+2*lip,cy,gx,t);
            }
            else { gatePath.MoveTo(l,t); gatePath.LineTo(r,cy); gatePath.LineTo(l,b); }
            gatePath.Close();
            Fill(Device); c.DrawPath(gatePath,paint); Stroke(Ink,sw); c.DrawPath(gatePath,paint);
            if (kind == "Xor")
            {
                gatePath.Reset(); gatePath.MoveTo(l,t);
                gatePath.QuadTo(l+(r-l)*.32f,cy,l,b); c.DrawPath(gatePath,paint);
            }
            if (el.Inverted)
            {
                float radius = Math.Max(inset*.65f,sw*.8f);
                Fill(Paper); c.DrawCircle(r,cy,radius,paint); Stroke(Ink,sw); c.DrawCircle(r,cy,radius,paint);
            }
            return;
        }
        if (kind == "Led")
        {
            float size = Math.Min(w,h)*.36f;
            Fill(signal == "1" ? High : Device); c.DrawCircle(cx,cy,size,paint);
            Stroke(signal == "1" ? High : Ink,sw); c.DrawCircle(cx,cy,size,paint);
            return;
        }
        string shape = kind == "Subcircuit" ? el.Get("CircuitShape") : "";
        if (shape is "Mux" or "Demux" or "Alu" or "FlipFlop")
            DrawCircuitOutline(c,shape,w,h,sw);
        else
        {
            float radiusBox = Math.Min(5*density,inset);
            Fill(Device); c.DrawRoundRect(l,t,r,b,radiusBox,radiusBox,paint);
            Stroke(kind == "Unknown" ? Accent : Ink,sw); c.DrawRoundRect(l,t,r,b,radiusBox,radiusBox,paint);
        }
        if (runtimeId.HasValue && portLabelIds.Contains(runtimeId.Value))
        {
            // The adjoining caption carries the name and value. Keep a visible switch/probe face.
            float radius=Math.Min(w,h)*.14f;
            var color=signal.Length==0 ? Copper : SignalColor(signal);
            Fill(color); c.DrawCircle(cx,cy,radius,paint);
            return;
        }
        if (kind == "SevenSegment")
        {
            DrawSevenSegment(c,l,t,r,b,signal);
            return;
        }
        if (kind == "GraphicsArray" && runtimeId.HasValue && DrawFrameBuffer(c,runtimeId.Value,l,t,r,b)) return;
        if (kind == "LedMatrix" && runtimeId.HasValue && DrawMatrix(c,el,runtimeId.Value,l,t,r,b)) return;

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
        float width = r-l, height = b-t;
        float x1 = l + width*.22f, x2 = l + width*.74f, y1 = t + height*.14f, y3 = t + height*.86f, y2=(y1+y3)/2;
        float sw = Math.Max(Math.Min(width,height)*.075f,1f);
        void Segment(int i,float ax,float ay,float bx,float by)
        {
            Stroke(value.Length > i && value[i]=='1' ? High : Grid,sw); c.DrawLine(ax,ay,bx,by,paint);
        }
        Segment(0,x1,y1,x2,y1); Segment(1,x2,y1,x2,y2); Segment(2,x2,y2,x2,y3);
        Segment(3,x1,y3,x2,y3); Segment(4,x1,y2,x1,y3); Segment(5,x1,y1,x1,y2); Segment(6,x1,y2,x2,y2);
        Fill(value.Length > 7 && value[7]=='1' ? High : Grid); c.DrawCircle(r-width*.12f,y3,sw*.56f,paint);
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

    private bool DrawMatrix(Canvas c,CircuitElement el,Guid runtimeId,float l,float t,float r,float b)
    {
        var device=simulation?.GetDisplayMatrix(runtimeId);
        if (device == null || device.Rows <= 0 || device.Columns <= 0) return false;
        float cw = (r-l)/device.Columns, ch = (b-t)/device.Rows;
        bool square = el.Get("CellShape") == "Square";
        for (int y=0; y<device.Rows; y++)
        for (int x=0; x<device.Columns; x++)
        {
            Fill(new Color(device.ColorArgb(y,x)));
            if (square) c.DrawRect(l+(x+.1f)*cw,t+(y+.1f)*ch,l+(x+.9f)*cw,t+(y+.9f)*ch,paint);
            else c.DrawCircle(l+(x+.5f)*cw,t+(y+.5f)*ch,Math.Min(cw,ch)*.40f,paint);
        }
        return true;
    }

    private void ReleaseBitmaps()
    {
        foreach (var frame in bitmaps.Values) frame.Bitmap.Dispose();
        bitmaps.Clear();
    }
}
