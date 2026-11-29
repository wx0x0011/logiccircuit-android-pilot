// SPDX-License-Identifier: GPL-3.0-only
using Android.Content;
using Android.Graphics;
using Android.Views;

namespace LogicCircuit.AndroidPilot;

internal sealed class PaletteExpander(Context context) : View(context)
{
    private readonly Paint paint = new(PaintFlags.AntiAlias);
    internal bool Expanded { get; set; }

    protected override void OnDraw(Canvas canvas)
    {
        float x=Width/2f, y=Height/2f, r=Math.Min(Width,Height)*.39f;
        float unit=Resources?.DisplayMetrics?.Density ?? 1;
        paint.SetStyle(Paint.Style.Fill); paint.Color=Color.Rgb(250,250,250);
        canvas.DrawCircle(x,y,r,paint);
        paint.SetStyle(Paint.Style.Stroke);
        paint.StrokeWidth=unit; paint.Color=Color.Rgb(151,153,155);
        canvas.DrawCircle(x,y,r,paint);
        float tip=Expanded?-.23f*r:.23f*r;
        paint.Color=Color.Rgb(54,56,58); paint.StrokeWidth=1.4f*unit;
        paint.StrokeCap=Paint.Cap.Round;
        canvas.DrawLine(x-.42f*r,y-tip,x,y+tip,paint);
        canvas.DrawLine(x,y+tip,x+.42f*r,y-tip,paint);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) paint.Dispose();
        base.Dispose(disposing);
    }
}
