// SPDX-License-Identifier: Apache-2.0
namespace LogicCircuit.AndroidPilot;

/// <summary>Grid locations are stored in the project; view translations are in screen pixels.</summary>
internal sealed class CircuitViewport
{
    private readonly float density;
    public float Scale { get; private set; }
    public float OffsetX { get; private set; }
    public float OffsetY { get; private set; }

    public CircuitViewport(float density)
    {
        this.density = Math.Max(density, 0.5f);
        Scale = 24 * this.density;
        OffsetX = OffsetY = 36 * this.density;
    }

    public float X(float gridX) => OffsetX + gridX * Scale;
    public float Y(float gridY) => OffsetY + gridY * Scale;
    public float GridX(float screenX) => (screenX - OffsetX) / Scale;
    public float GridY(float screenY) => (screenY - OffsetY) / Scale;

    public void Pan(float x, float y)
    {
        OffsetX += x;
        OffsetY += y;
    }

    // Keep the grid location beneath the old centroid beneath the new centroid.
    public void Pinch(float previousX, float previousY, float x, float y, float factor)
    {
        if (!float.IsFinite(factor) || factor <= 0) return;
        float gx = GridX(previousX), gy = GridY(previousY);
        Scale = Math.Clamp(Scale * factor, Math.Min(Scale, 0.1f * density), 88 * density);
        OffsetX = x - gx * Scale;
        OffsetY = y - gy * Scale;
    }

    public void Fit(float left, float top, float right, float bottom, int width, int height)
    {
        if (width <= 0 || height <= 0) return;
        float margin = Math.Min(Math.Min(width, height) / 6f, 32 * density);
        float sx = (width - 2 * margin) / Math.Max(1, right - left);
        float sy = (height - 2 * margin) / Math.Max(1, bottom - top);
        Scale = Math.Min(Math.Min(sx, sy), 30 * density);
        OffsetX = width / 2f - (left / 2 + right / 2) * Scale;
        OffsetY = height / 2f - (top / 2 + bottom / 2) * Scale;
    }
}

internal static class CircuitTouchMath
{
    public static float Distance(float dx, float dy) => MathF.Sqrt(dx * dx + dy * dy);

    public static int RoundGrid(float value) =>
        (int)Math.Clamp(Math.Round((double)value, MidpointRounding.AwayFromZero), int.MinValue, int.MaxValue);

    public static bool CrossedSlop(float x, float y, float downX, float downY, int touchSlop) =>
        Distance(x - downX, y - downY) >= touchSlop;

    public static float SegmentDistance(float x, float y, float ax, float ay, float bx, float by)
    {
        float dx = bx - ax, dy = by - ay, length = dx * dx + dy * dy;
        float t = length <= 0.0001f ? 0 : Math.Clamp(((x - ax) * dx + (y - ay) * dy) / length, 0, 1);
        return Distance(x - ax - t * dx, y - ay - t * dy);
    }
}
