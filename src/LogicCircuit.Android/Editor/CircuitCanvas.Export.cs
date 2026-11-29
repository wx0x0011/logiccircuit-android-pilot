// SPDX-License-Identifier: GPL-3.0-only
using Android.Content;
using Android.Graphics;
using LogicCircuit.Editor;

namespace LogicCircuit.AndroidPilot;

public sealed partial class CircuitCanvas
{
    // Use a separate scene so an export never changes the editor's viewport, selection or current gesture.
    public static void WritePng(Context context, CircuitDocument document, CircuitSheet sheet,
        CircuitSimulation? sim, Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        using var renderer = new CircuitCanvas(context, 1) { hideScrollbars=true };
        renderer.SetScene(document, sheet, sim);
        var (left, top, right, bottom) = renderer.ContentBounds();
        var (width, height) = ExportDimensions(right - left, bottom - top);
        renderer.Layout(0, 0, width, height);
        renderer.FitToContent();
        using var image = Bitmap.CreateBitmap(width, height, Bitmap.Config.Argb8888!)!;
        using var surface = new Canvas(image);
        renderer.OnDraw(surface);
        if (!image.Compress(Bitmap.CompressFormat.Png!, 100, output))
            throw new IOException(UiLanguage.Text("Could not encode the circuit image."));
    }

    private static (int Width, int Height) ExportDimensions(float gridWidth, float gridHeight)
    {
        double w = Math.Max(320, 64 + 28d * gridWidth);
        double h = Math.Max(240, 64 + 28d * gridHeight);
        // Up to 16 MiB of ARGB pixels; cap either dimension for long, narrow circuits.
        double factor = Math.Min(1, Math.Min(4096 / Math.Max(w,h), Math.Sqrt(4_194_304 / (w*h))));
        return (Math.Max(96, (int)Math.Floor(w * factor)), Math.Max(96, (int)Math.Floor(h * factor)));
    }
}
