// SPDX-License-Identifier: GPL-3.0-only
using Android.Graphics;
using LogicCircuit.Editor;

namespace LogicCircuit.AndroidPilot;

public sealed partial class CircuitCanvas
{
    private static readonly Color ProbeInk=Color.Rgb(0,128,0);
    private readonly Dictionary<Guid,Dictionary<Guid,string>> jamLabels=[];
    private static Color WireColor(string? value) => value?.Contains('?')==true ? Fault : Copper;

    private void FaceText(Canvas c,string text,float cx,float cy,float font,float width,Color color)
    {
        if (text.Length==0 || width<=1 || font<1) return;
        Fill(color); paint.TextAlign=Paint.Align.Center; paint.TextSize=font;
        float actual=paint.MeasureText(text);
        if (actual>width) paint.TextSize*=width/actual;
        c.DrawText(text,cx,cy-(paint.Ascent()+paint.Descent())/2,paint);
    }

    private void DrawControlFace(Canvas c,CircuitElement el,float w,float h,string signal)
    {
        float f=Math.Min(.68f*view.Scale,h*.59f),pad=view.Scale*.11f;
        if (el.Kind=="Button")
        {
            FaceText(c,el.Label,w/2,h/2,f,w-2*pad,Ink);
            if (bool.TryParse(el.Get("IsToggle"),out var toggle) && toggle)
            {
                float width=Math.Min(w*.58f,1.15f*view.Scale),height=Math.Min(h*.12f,view.Scale*.24f);
                float y=h-Math.Min(h*.09f,view.Scale*.15f)-height;
                bool on=(signal is "1" or "0") && ((signal=="1")^el.Inverted);
                Fill(on?High:Dim); c.DrawRoundRect((w-width)/2,y,(w+width)/2,y+height,height*.23f,height*.23f,paint);
            }
            return;
        }
        // FunctionProbe.Redraw shows the reading alone when powered; the desktop notation is ? + name when off.
        string name=el.Get("Name");
        if (simulation!=null || name.Length==0)
            FaceText(c,signal.Length==0?"?":signal,w/2,h/2,f,w-2*pad,ProbeInk);
        else
        {
            FaceText(c,"?",w/2,h*.28f,f,w-2*pad,ProbeInk);
            FaceText(c,name,w/2,h*.73f,f,w-2*pad,ProbeInk);
        }
    }

    private void DrawSubcircuitNotation(Canvas c,CircuitElement el,float w,float h,
        IReadOnlyList<CircuitTerminal>? pins,CircuitBounds? sourceBounds)
    {
        if (w<2 || h<2) return;
        float u=view.Scale/18, left=5*u,right=left,top=left,bottom=left;
        if (pins!=null && sourceBounds is {} b)
        {
            if (!jamLabels.TryGetValue(el.DefinitionId,out var labels))
            {
                labels=[];
                if (el.Document.FindSheet(el.DefinitionId) is {} child)
                    foreach (var port in child.Elements)
                        if (port.Kind is "InputPin" or "OutputPin" && port.Get("JamNotation") is {Length:>0} label)
                            labels[port.DefinitionId]=label;
                jamLabels.Add(el.DefinitionId,labels);
            }
            foreach (var pin in pins)
            {
                if (pin.PinId is not Guid id || !labels.TryGetValue(id,out var name)) continue;
                var (gx,gy)=Unrotate(pin.Point.X-b.X,pin.Point.Y-b.Y,b.Width,b.Height,el.Rotation);
                float px=gx*view.Scale,py=gy*view.Scale;
                bool leftSide=px<.1f,rightSide=px>w-.1f;
                bool topSide=py<.1f;
                int length=leftSide || rightSide ? 2 : 4;
                string abbreviation=name.Length>length?name[..length]:name;
                Fill(Ink); paint.TextSize=8*u;
                if (leftSide) {left=10*u;paint.TextAlign=Paint.Align.Left;px+=3*u;}
                else if (rightSide) {right=10*u;paint.TextAlign=Paint.Align.Right;px-=3*u;}
                else
                {
                    paint.TextAlign=Paint.Align.Center;
                    if (topSide) {top=10*u;py+=6*u;} else {bottom=10*u;py-=6*u;}
                }
                c.DrawText(abbreviation,px,py-(paint.Ascent()+paint.Descent())/2,paint);
            }
        }
        float available=w-left-right;
        if (available<=1) return;
        Fill(Ink);paint.TextSize=12*u;paint.TextAlign=Paint.Align.Left;
        float y=top-paint.Ascent(),advance=(paint.Descent()-paint.Ascent())*1.04f;
        string title=el.Label;
        for (int i=0;i<title.Length && y+paint.Descent()<=h-bottom && advance>0;)
        {
            int end=title.IndexOf('\n',i); if (end<0) end=title.Length;
            if (end==i) {i++;y+=advance;continue;}
            string remaining=title[i..end];
            int count=paint.BreakText(remaining,true,available,null);
            if (count==0) break;
            if (count<remaining.Length)
            {
                int space=remaining.LastIndexOf(' ',count-1);
                if (space>0) count=space+1;
            }
            c.DrawText(remaining[..count].TrimEnd(),left,y,paint);
            i+=count; if (i==end && i<title.Length) i++;
            y+=advance;
        }
    }
}
