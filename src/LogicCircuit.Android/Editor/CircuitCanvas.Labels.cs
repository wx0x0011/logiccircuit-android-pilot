// SPDX-License-Identifier: GPL-3.0-only
using Android.Graphics;

namespace LogicCircuit.AndroidPilot;

public sealed partial class CircuitCanvas
{
    private readonly record struct LabelBox(float L,float T,float R,float B)
    {
        internal bool Contains(float x,float y) => x>=L && x<=R && y>=T && y<=B;
        internal bool Overlaps(LabelBox b,float gap) =>
            L<b.R+gap && R>b.L-gap && T<b.B+gap && B>b.T-gap;

        // Clip the segment against both axes. A diagonal's bounding box can cover otherwise empty space.
        internal bool Crosses(float x,float y,float ex,float ey)
        {
            float from=0,to=1;
            return Axis(x,ex-x,L,R,ref from,ref to) && Axis(y,ey-y,T,B,ref from,ref to);
        }

        private static bool Axis(float p,float delta,float low,float high,ref float from,ref float to)
        {
            if (Math.Abs(delta)<.01f) return p>=low && p<=high;
            float a=(low-p)/delta,b=(high-p)/delta;
            from=Math.Max(from,Math.Min(a,b)); to=Math.Min(to,Math.Max(a,b));
            return from<=to;
        }
    }

    private readonly record struct PortLabel(SymbolView Symbol,LabelBox Box,string Name,string Value,float NameWidth);
    private readonly List<PortLabel> portLabels=[];
    private readonly HashSet<Guid> portLabelIds=[];
    private readonly List<LabelBox> labelObstacles=[];
    private readonly List<(SymbolView Symbol,LabelBox Box)> visiblePorts=[];
    private readonly List<(float X,float Y,float EndX,float EndY)> labelWires=[];
    private float labelFont;

    private void PlacePortLabels()
    {
        portLabels.Clear(); portLabelIds.Clear(); labelObstacles.Clear(); visiblePorts.Clear();
        // Powered desktop diagrams show the electrical readings on the device faces.
        if (simulation!=null) return;
        foreach (var s in symbols)
        {
            var b=s.Bounds;
            bool drag=moved && (gesture==Gesture.Symbol && grabbed==s || gesture==Gesture.MoveGroup && selection.Contains(s.Element.Id));
            float x=view.X((float)b.X+(drag?deltaX:0)), y=view.Y((float)b.Y+(drag?deltaY:0));
            var box=new LabelBox(x,y,x+view.Scale*b.Width,y+view.Scale*b.Height);
            if (box.R<0 || box.B<0 || box.L>Width || box.T>Height) continue;
            labelObstacles.Add(box);
            if (s.Element.Kind is "InputPin" or "OutputPin" or "Button" or "Probe") visiblePorts.Add((s,box));
        }
        if (visiblePorts.Count==0) return;
        float scaleDp=view.Scale/density;
        bool overview=scaleDp<9 && labelObstacles.Count>12 || scaleDp<17 && labelObstacles.Count>42;
        int budget=overview ? 1 : Math.Clamp((int)((double)Width*Height/density/density/4800),4,20);
        labelFont=Math.Clamp(view.Scale*.7f,13*density,16*density);
        paint.TextSize=labelFont;
        // Prioritize the active part even in the overview of a many-port circuit.
        for (int pass=0;pass<2 && portLabels.Count<budget;pass++)
        {
            foreach (var (s,box) in visiblePorts)
            {
                bool active=s.Element.Id==selected;
                if (active!=(pass==0) || overview && !active) continue;
                // When a symbol already has room for legible internal typography, use its own face.
                if (Math.Min(box.R-box.L,box.B-box.T)>70*density && !active) continue;
                TryPlaceLabel(s,box);
                if (portLabels.Count>=budget) break;
            }
        }
    }

    private void TryPlaceLabel(SymbolView s,LabelBox box)
    {
        string name=s.Element.Label;
        if (string.IsNullOrWhiteSpace(name) || name==s.Element.Kind)
            name=s.Element.Kind switch { "InputPin"=>"IN", "OutputPin"=>"OUT", "Button"=>"SW", _=>"Q" };
        float cap=Math.Min(120*density,Width*.3f);
        if (paint.MeasureText(name)>cap)
        {
            int n=paint.BreakText(name,true,Math.Max(0,cap-paint.MeasureText("…")),null);
            name=name[..n]+"…";
        }
        string value=simulation?.ReadSymbol(s.Element.Id)??"";
        float pad=4*density, nameWidth=paint.MeasureText(name);
        float width=nameWidth+2*pad+(value.Length==0?0:paint.MeasureText(" = "+value));
        float height=labelFont*1.38f, gap=4*density;
        float midX=(box.L+box.R)/2,midY=(box.T+box.B)/2;
        int first=s.Element.Kind is "Button" or "InputPin" ? 0 : 1;
        if (s.Pins.Count==1)
        {
            var p=s.Pins[0].Point;
            var b=s.Bounds;
            if (p.X==b.X) first=1;
            else if (p.X==b.X+b.Width) first=0;
            else if (p.Y==b.Y) first=3;
            else if (p.Y==b.Y+b.Height) first=2;
        }
        // First try the side opposite the physical pin, then above/below and the other side.
        Span<int> order=stackalloc int[]{first,2,3,first^1,0,1};
        foreach (int side in order)
        {
            float x=side switch { 0=>box.L-gap-width,1=>box.R+gap,_=>midX-width/2 };
            float y=side switch { 2=>box.T-gap-height,3=>box.B+gap,_=>midY-height/2 };
            if (side>=2) x=Math.Clamp(x,2*density,Math.Max(2*density,Width-width-2*density));
            var label=new LabelBox(x,y,x+width,y+height);
            if (x<density || y<density || label.R>Width-density || label.B>Height-density) continue;
            if (labelObstacles.Any(b=>b.Overlaps(label,density))) continue;
            if (labelWires.Any(w=>label.Crosses(w.X,w.Y,w.EndX,w.EndY))) continue;
            portLabels.Add(new PortLabel(s,label,name,value,nameWidth)); portLabelIds.Add(s.Element.Id);
            labelObstacles.Add(label);
            return;
        }
    }

    private void DrawPortLabels(Canvas c)
    {
        float pad=4*density;
        foreach (var label in portLabels)
        {
            var b=label.Box;
            Fill(Paper); c.DrawRoundRect(b.L,b.T,b.R,b.B,pad,pad,paint);
            paint.TextSize=labelFont; paint.TextAlign=Paint.Align.Left;
            float baseline=(b.T+b.B-paint.Ascent()-paint.Descent())/2;
            Fill(Ink); c.DrawText(label.Name,b.L+pad,baseline,paint);
            if (label.Value.Length==0) continue;
            float x=b.L+pad+label.NameWidth;
            Fill(Dim); c.DrawText(" = ",x,baseline,paint);
            x+=paint.MeasureText(" = ");
            Fill(label.Value.Trim('0').Length==0 ? Ink : SignalColor(label.Value));
            c.DrawText(label.Value,x,baseline,paint);
        }
    }
}
