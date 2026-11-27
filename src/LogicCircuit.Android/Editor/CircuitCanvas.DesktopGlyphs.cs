// SPDX-License-Identifier: Apache-2.0
// Shapes and brush endpoints follow the desktop SymbolShapes and App.xaml resources.
using Android.Graphics;

namespace LogicCircuit.AndroidPilot;

public sealed partial class CircuitCanvas
{
    private readonly Dictionary<(int,int),LinearGradient> gradients=[];
    private RadialGradient? litLed;
    private static readonly Color PinLight=Color.Rgb(207,220,220),PinDark=Color.Rgb(155,183,183);
    private static readonly Color SensorLight=Color.Rgb(223,239,239),SensorDark=Color.Rgb(175,207,207);
    private static readonly Color DisplayLight=Color.Rgb(204,204,204),DisplayDark=Color.Rgb(106,106,106);
    private static readonly Color SegmentOn=Color.Rgb(2,253,2),SegmentOff=Color.Rgb(68,86,68);

    private LinearGradient Gradient(Color start,Color end)
    {
        var key=(start.ToArgb(),end.ToArgb());
        if (!gradients.TryGetValue(key,out var shader))
            gradients[key]=shader=new LinearGradient(0,0,1,1,start,end,Shader.TileMode.Clamp!);
        return shader;
    }

    private void ReleaseShaders()
    {
        foreach (var shader in gradients.Values) shader.Dispose();
        gradients.Clear(); litLed?.Dispose(); litLed=null;
    }

    private void DrawDeviceFrame(Canvas c,string kind,float w,float h,float line,bool on)
    {
        float l=line/2,t=line/2,r=Math.Max(l+.01f,w-l),b=Math.Max(t+.01f,h-t);
        var (from,to,corner)=kind switch
        {
            "Button" when on=>(Color.Rgb(183,215,238),Color.Rgb(183,215,238),0),
            "Button"=>(Color.Rgb(221,221,221),Color.Rgb(221,221,221),0),
            "InputPin" or "OutputPin" or "Constant"=>(PinLight,PinDark,6),
            "Sensor" or "Clock"=>(SensorLight,SensorDark,6),
            "Probe"=>(Color.White,Color.Rgb(229,229,229),9),
            "Sound"=>(Color.Rgb(156,156,170),Color.Rgb(202,203,216),6),
            "GraphicsArray" or "LedMatrix" or "SevenSegment"=>(DisplayLight,DisplayDark,3),
            "Display"=>(Color.Rgb(229,229,229),Color.Rgb(166,166,166),3),
            _=>(Color.White,Color.White,0)
        };
        float radius=Math.Min(view.Scale*corner/18,Math.Min(w,h)/2);
        Fill(Device);
        if (from==to) { Fill(from); c.DrawRoundRect(l,t,r,b,radius,radius,paint); }
        else
        {
            c.Save(); c.Translate(l,t); c.Scale(r-l,b-t);
            paint.SetShader(Gradient(from,to));
            c.DrawRoundRect(0,0,1,1,radius/(r-l),radius/(b-t),paint);
            paint.SetShader(null); c.Restore();
        }
        var border=kind=="Button" ? (on?Color.Rgb(48,106,153):Color.Rgb(112,112,112)) :
            kind=="Unknown" ? Fault : Ink;
        Stroke(border,line); c.DrawRoundRect(l,t,r,b,radius,radius,paint);
    }

    private void DrawDesktopGate(Canvas c,string kind,float w,float h,float line)
    {
        // Upstream gate skins have a fixed 54-unit silhouette. Extra input rows extend the left rail.
        float unit=w/54;
        float cy=MathF.Floor(h/view.Scale/2+.0001f)*view.Scale, l=unit,r=53*unit;
        float half=kind switch { "And"=>30*unit,"Or" or "Xor"=>23.5f*unit,_=>27*unit };
        float t=cy-half,b=cy+half;
        if (kind is "And" or "Or" or "Xor" && h>4.01f*view.Scale)
        {
            Stroke(Ink,line); c.DrawLine(l,view.Scale,l,h-view.Scale,paint);
        }
        gatePath.Reset();
        if (kind=="And")
        {
            float shoulder=23*unit,control=.552285f*30*unit;
            gatePath.MoveTo(l,t); gatePath.LineTo(shoulder,t);
            gatePath.CubicTo(shoulder+control,t,r,cy-control,r,cy);
            gatePath.CubicTo(r,cy+control,shoulder+control,b,shoulder,b); gatePath.LineTo(l,b);
        }
        else if (kind is "Or" or "Xor")
        {
            float left=kind=="Xor"?5*unit:l;
            gatePath.MoveTo(left,t);
            gatePath.QuadTo(35*unit,t-2*unit,r,cy);
            gatePath.QuadTo(35*unit,b+2*unit,left,b);
            gatePath.QuadTo(left+10*unit,cy,left,t);
        }
        else { gatePath.MoveTo(l,t); gatePath.LineTo(r,cy); gatePath.LineTo(l,b); }
        gatePath.Close(); Fill(Device); c.DrawPath(gatePath,paint); Stroke(Ink,line); c.DrawPath(gatePath,paint);
        if (kind=="Xor")
        {
            gatePath.Reset(); gatePath.MoveTo(l,t); gatePath.QuadTo(l+10*unit,cy,l,b); c.DrawPath(gatePath,paint);
        }
    }

    private void DrawDesktopLed(Canvas c,float w,float h,string signal,float line)
    {
        float radius=Math.Max(.5f,Math.Min(w,h)/2-line/2);
        c.Save(); c.Translate(w/2-radius,h/2-radius); c.Scale(2*radius,2*radius);
        if (signal=="1")
        {
            litLed??=new RadialGradient(.48f,.44f,.55f,
                [Color.Rgb(255,112,0).ToArgb(),Color.Rgb(251,3,3).ToArgb(),Color.Rgb(152,90,90).ToArgb(),Color.Gray.ToArgb()],
                [0,.2f,.9f,1],Shader.TileMode.Clamp!);
            Fill(Color.White); paint.SetShader(litLed);
        }
        else if (signal=="0") Fill(Color.Rgb(91,73,73));
        else
        {
            Fill(Color.White); paint.SetShader(Gradient(Color.Rgb(206,227,207),Color.Rgb(144,144,144)));
        }
        c.DrawCircle(.5f,.5f,.5f,paint); paint.SetShader(null); c.Restore();
        Stroke(Ink,line); c.DrawCircle(w/2,h/2,radius,paint);
    }

    private void DrawDesktopClock(Canvas c,float w,float h)
    {
        gatePath.Reset();
        void To(float x,float y)=>gatePath.LineTo(x*w/36,y*h/36);
        gatePath.MoveTo(2*w/36,27*h/36); To(7,27); To(7,7); To(16.5f,7); To(16.5f,27); To(25,27); To(25,7); To(32,7);
        Stroke(Color.Rgb(62,129,9),Math.Max(.9f*density,w/18));
        c.DrawPath(gatePath,paint);
    }

    private void DrawDesktopSplitter(Canvas c,float w,float h)
    {
        float margin=Math.Min(view.Scale/6,Math.Min(w,h)*.17f),cx=w/2,y=view.Scale*.84f;
        Fill(Ink); c.DrawRect(margin,margin,w-margin,h-margin,paint);
        gatePath.Reset(); gatePath.MoveTo(cx,y); gatePath.LineTo(cx-view.Scale/6,y+view.Scale*.28f);
        gatePath.LineTo(cx+view.Scale/6,y+view.Scale*.28f); gatePath.Close();
        Fill(Device);c.DrawPath(gatePath,paint);
    }

    private void DrawDesktopSpeaker(Canvas c,float w,float h,float line)
    {
        gatePath.Reset(); gatePath.MoveTo(w*.26f,h*.39f); gatePath.LineTo(w*.43f,h*.39f);
        gatePath.LineTo(w*.70f,h*.18f); gatePath.LineTo(w*.70f,h*.82f);
        gatePath.LineTo(w*.43f,h*.61f); gatePath.LineTo(w*.26f,h*.61f); gatePath.Close();
        Stroke(Ink,line); c.DrawPath(gatePath,paint); c.DrawLine(w*.43f,h*.39f,w*.43f,h*.61f,paint);
    }
}
