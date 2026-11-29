// SPDX-License-Identifier: GPL-3.0-only
using Android.Graphics;
using LogicCircuit.Editor;

namespace LogicCircuit.AndroidPilot;

public sealed partial class CircuitCanvas
{
    // A nested front-panel symbol uses its own instance state even when the same child sheet is reused.
    private sealed record DisplayNode(CircuitElement Element, float X, float Y, int Width, int Height, DisplayNode[] Children);

    private static DisplayNode[] DisplayChildren(CircuitElement element, HashSet<Guid> parents)
    {
        if (element.Kind != "Subcircuit" || element.Get("CircuitShape") != "Display" || !parents.Add(element.DefinitionId))
            return [];
        try
        {
            return CircuitGeometry.DisplayParts(element).Select(part =>
            {
                var child = part.Element;
                var b = CircuitGeometry.Bounds(child);
                // The rotated desktop symbol may extend left/above its unrotated insertion position.
                float x = (float)part.X + b.X - child.Position.X, y = (float)part.Y + b.Y - child.Position.Y;
                return new DisplayNode(child,x,y,b.Width,b.Height,DisplayChildren(child,parents));
            }).ToArray();
        }
        finally { parents.Remove(element.DefinitionId); }
    }

    private void DrawOrientedBody(Canvas c, CircuitElement element, float left, float top,
        float width, float height, Guid? runtimeId, DisplayNode[] children,IReadOnlyList<CircuitTerminal>? pins=null,
        CircuitBounds? sourceBounds=null)
    {
        c.Save();
        c.Translate(left + width/2, top + height/2);
        c.Rotate(element.Rotation * 90);
        float w = (element.Rotation & 1) == 0 ? width : height;
        float h = (element.Rotation & 1) == 0 ? height : width;
        c.Translate(-w/2,-h/2);
        if (children.Length == 0)
        {
            DrawBody(c,element,w,h,runtimeId);
            if (element.Kind=="Subcircuit") DrawSubcircuitNotation(c,element,w,h,pins,sourceBounds);
        }
        else
        {
            DrawDeviceFrame(c,"Display",w,h,Math.Max(.8f*density,view.Scale/18),false);
            foreach (var child in children)
            {
                Guid? instance = runtimeId.HasValue ? simulation?.ResolveDisplayChild(runtimeId.Value,child.Element.Id) : null;
                DrawOrientedBody(c,child.Element,child.X*view.Scale,child.Y*view.Scale,child.Width*view.Scale,
                    child.Height*view.Scale,instance,child.Children);
            }
        }
        c.Restore();
    }

    private static (float X,float Y) Unrotate(float x,float y,float width,float height,int rotation) => rotation switch
    {
        1 => (y, width-x),
        2 => (width-x,height-y),
        3 => (height-y,x),
        _ => (x,y)
    };

    private (Guid Id, string Kind)? PickFrontPanel(SymbolView root, float x, float y)
    {
        if (simulation == null) return null;
        var b=root.Bounds;
        var p=Unrotate(view.GridX(x)-b.X,view.GridY(y)-b.Y,b.Width,b.Height,root.Element.Rotation);
        return Pick(root.Element.Id,root.Children,p.X,p.Y);

        (Guid Id, string Kind)? Pick(Guid parentId,DisplayNode[] children,float px,float py)
        {
            for (int i=children.Length-1;i>=0;i--)
            {
                var child=children[i];
                float cx=px-child.X, cy=py-child.Y;
                if (cx<0 || cy<0 || cx>child.Width || cy>child.Height) continue;
                var id=simulation.ResolveDisplayChild(parentId,child.Element.Id);
                if (id==null) continue;
                if (child.Element.Kind is "Button" or "Sensor" or "GraphicsArray") return (id.Value,child.Element.Kind);
                var inner=Unrotate(cx,cy,child.Width,child.Height,child.Element.Rotation);
                var hit=Pick(id.Value,child.Children,inner.X,inner.Y);
                if (hit!=null) return hit;
            }
            return null;
        }
    }
}
