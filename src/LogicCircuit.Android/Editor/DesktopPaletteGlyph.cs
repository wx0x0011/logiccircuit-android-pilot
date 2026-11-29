// SPDX-License-Identifier: GPL-3.0-only
using Android.Content;
using Android.Graphics;
using Android.Views;
using LogicCircuit.Editor;

namespace LogicCircuit.AndroidPilot;

public sealed partial class CircuitCanvas
{
    internal static Bitmap PaletteGlyph(Context context, CircuitElement element, int width, int height)
    {
        // Use the same symbol painter and pin positions as the live canvas, without its page or grid.
        using var renderer = new CircuitCanvas(context);
        renderer.Layout(0,0,width,height);
        var bounds = CircuitGeometry.Bounds(element);
        var pins = CircuitGeometry.Pins(element);
        float left = bounds.X, top = bounds.Y, right = left+bounds.Width, bottom = top+bounds.Height;
        foreach (var pin in pins)
        {
            left = Math.Min(left,pin.Point.X); right = Math.Max(right,pin.Point.X);
            top = Math.Min(top,pin.Point.Y); bottom = Math.Max(bottom,pin.Point.Y);
        }
        renderer.view.Fit(left,top,right,bottom,width,height);
        var bitmap = Bitmap.CreateBitmap(width,height,Bitmap.Config.Argb8888!)!;
        using var surface = new Canvas(bitmap);
        renderer.DrawSymbol(surface,new SymbolView(element,bounds,pins,DisplayChildren(element,[])));
        return bitmap;
    }
}

internal sealed class PaletteGlyphView(Context context, Func<CircuitElement> source) : View(context)
{
    private Bitmap? image;
    private CircuitElement? element;
    internal CircuitElement Symbol => element ??= source();

    internal void UpdateSymbol()
    {
        image?.Dispose(); image = null; element = null;
        Invalidate();
    }

    protected override void OnSizeChanged(int width, int height, int oldWidth, int oldHeight)
    {
        base.OnSizeChanged(width,height,oldWidth,oldHeight);
        image?.Dispose(); image = null;
    }

    protected override void OnDraw(Canvas canvas)
    {
        if (Width == 0 || Height == 0) return;
        image ??= CircuitCanvas.PaletteGlyph(Context!, Symbol, Width, Height);
        canvas.DrawBitmap(image,0,0,null);
    }

    protected override void OnDetachedFromWindow()
    {
        image?.Dispose(); image = null;
        base.OnDetachedFromWindow();
    }
}
