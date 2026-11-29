// SPDX-License-Identifier: GPL-3.0-only
using Android.Graphics;
using LogicCircuit.Editor;

namespace LogicCircuit.AndroidPilot;

public sealed partial class CircuitCanvas
{
    private (float Left,float Top,float Right,float Bottom) diagramBounds;
    private bool hideScrollbars,scrollHorizontal;
    private float scrollGrab;
    private ScrollAxis dragAxis;
    private SymbolView? palettePreview;
    private GridPoint palettePoint;

    private readonly record struct ScrollAxis(float Start,float End,float ThumbStart,float ThumbSize,
        float GridMin,float GridTravel)
    {
        internal float TrackTravel => End-Start-ThumbSize;
    }

    // The desktop page spans 170 grid units. Keep imported content and panned-off-page positions reachable.
    private ScrollAxis ScrollLayout(bool horizontal)
    {
        float length=horizontal ? Width : Height;
        float viewport=length/view.Scale;
        float start=horizontal ? view.GridX(0) : view.GridY(0);
        float contentStart=horizontal ? diagramBounds.Left : diagramBounds.Top;
        float contentEnd=horizontal ? diagramBounds.Right : diagramBounds.Bottom;
        float min=Math.Min(start,Math.Min(-1,contentStart-2));
        float max=Math.Max(start+viewport,Math.Max(170,contentEnd+2));
        float inset=2*density,end=Math.Max(inset,length-11*density);
        float track=end-inset,total=max-min,travel=Math.Max(0,total-viewport);
        float thumb=Math.Clamp(track*viewport/total,Math.Min(track,20*density),track);
        float pos=travel<=0 ? 0 : Math.Clamp((start-min)/travel,0,1);
        return new(inset,end,inset+(track-thumb)*pos,thumb,min,travel);
    }

    private void DrawScrollbars(Canvas c)
    {
        if (hideScrollbars || Width<40*density || Height<40*density) return;
        float edge=8*density,pad=2*density;
        Fill(Color.Rgb(229,229,229)); c.DrawRect(0,Height-edge,Width,Height,paint);
        c.DrawRect(Width-edge,0,Width,Height,paint);
        var h=ScrollLayout(true); var v=ScrollLayout(false);
        Fill(Color.Rgb(154,154,154));
        c.DrawRoundRect(h.ThumbStart,Height-edge+pad,h.ThumbStart+h.ThumbSize,Height-pad,pad,pad,paint);
        c.DrawRoundRect(Width-edge+pad,v.ThumbStart,Width-pad,v.ThumbStart+v.ThumbSize,pad,pad,paint);
    }

    private bool BeginScroll(float x,float y)
    {
        if (hideScrollbars || Width<40*density || Height<40*density) return false;
        if (y>=Height-10*density && x<Width-10*density) scrollHorizontal=true;
        else if (x>=Width-10*density && y<Height-10*density) scrollHorizontal=false;
        else return false;
        dragAxis=ScrollLayout(scrollHorizontal);
        if (dragAxis.TrackTravel<=0 || dragAxis.GridTravel<=0) return false;
        gesture=Gesture.Scrollbar;
        float p=scrollHorizontal ? x : y;
        scrollGrab=p>=dragAxis.ThumbStart && p<=dragAxis.ThumbStart+dragAxis.ThumbSize ?
            p-dragAxis.ThumbStart : dragAxis.ThumbSize/2;
        DragScroll(x,y);
        return true;
    }

    private void DragScroll(float x,float y)
    {
        float p=scrollHorizontal ? x : y;
        float fraction=Math.Clamp((p-scrollGrab-dragAxis.Start)/dragAxis.TrackTravel,0,1);
        float start=dragAxis.GridMin+fraction*dragAxis.GridTravel;
        if (scrollHorizontal) view.Pan(-view.X(start),0);
        else view.Pan(0,-view.Y(start));
        Invalidate();
    }

    internal GridPoint PaletteGridPoint(float pixelX,float pixelY) => Snap(pixelX,pixelY);

    internal void PreviewPaletteDrop(CircuitElement? element,float pixelX=0,float pixelY=0)
    {
        if (element==null)
        {
            if (palettePreview==null) return;
            palettePreview=null;
        }
        else
        {
            if (!ReferenceEquals(palettePreview?.Element,element))
                palettePreview=new SymbolView(element,CircuitGeometry.Bounds(element),CircuitGeometry.Pins(element),DisplayChildren(element,[]));
            palettePoint=PaletteGridPoint(pixelX,pixelY);
        }
        Invalidate();
    }

    private void DrawPalettePreview(Canvas c)
    {
        if (palettePreview is not {} s) return;
        var b=s.Bounds;
        var origin=s.Element.Position;
        float dx=(float)palettePoint.X-origin.X,dy=(float)palettePoint.Y-origin.Y;
        float l=view.X(b.X+dx),t=view.Y(b.Y+dy),w=view.Scale*b.Width,h=view.Scale*b.Height;
        float margin=4*density;
        c.SaveLayerAlpha(l-margin,t-margin,l+w+margin,t+h+margin,195);
        DrawOrientedBody(c,s.Element,l,t,w,h,null,s.Children);
        Fill(Ink);
        foreach (var pin in s.Pins)
            c.DrawCircle(view.X(pin.Point.X+dx),view.Y(pin.Point.Y+dy),Math.Max(density,view.Scale/6),paint);
        Stroke(Accent,1.4f*density);
        c.DrawRect(l-margin,t-margin,l+w+margin,t+h+margin,paint);
        c.Restore();
    }
}
