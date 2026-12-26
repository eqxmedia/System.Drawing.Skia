using System.Drawing.Drawing2D;
using SkiaSharp;

namespace System.Drawing.Internals;

internal static class LineCapRenderer
{
    private readonly struct CapEndpoint
    {
        public CapEndpoint(float x, float y, float dirX, float dirY, LineCap cap)
        {
            X = x;
            Y = y;
            DirX = dirX;
            DirY = dirY;
            Cap = cap;
        }

        public float X { get; }
        public float Y { get; }
        public float DirX { get; }
        public float DirY { get; }
        public LineCap Cap { get; }
    }

    public static void DrawLineEndpointCaps(
        SKCanvas canvas,
        SKPaint strokePaint,
        Pen pen,
        float x1,
        float y1,
        float x2,
        float y2)
    {
        float dx = x2 - x1;
        float dy = y2 - y1;
        float len = MathF.Sqrt((dx * dx) + (dy * dy));
        if (len <= 1e-6f)
        {
            return;
        }

        float ux = dx / len;
        float uy = dy / len;
        var start = new CapEndpoint(x1, y1, -ux, -uy, pen.StartCap);
        var end = new CapEndpoint(x2, y2, ux, uy, pen.EndCap);
        DrawEndpointCaps(canvas, strokePaint, start, end);
    }

    public static void DrawArcEndpointCaps(
        SKCanvas canvas,
        SKPaint strokePaint,
        Pen pen,
        SKRect bounds,
        float startAngle,
        float sweepAngle)
    {
        if (bounds.Width <= 0f || bounds.Height <= 0f)
        {
            return;
        }

        float cx = bounds.MidX;
        float cy = bounds.MidY;
        float rx = bounds.Width * 0.5f;
        float ry = bounds.Height * 0.5f;
        float sign = sweepAngle > 0f ? 1f : -1f;

        float startRad = startAngle * (MathF.PI / 180f);
        float sx = cx + (rx * MathF.Cos(startRad));
        float sy = cy + (ry * MathF.Sin(startRad));
        float sdx = -rx * MathF.Sin(startRad) * -sign;
        float sdy = ry * MathF.Cos(startRad) * -sign;
        float sLen = MathF.Sqrt((sdx * sdx) + (sdy * sdy));

        float endRad = (startAngle + sweepAngle) * (MathF.PI / 180f);
        float ex = cx + (rx * MathF.Cos(endRad));
        float ey = cy + (ry * MathF.Sin(endRad));
        float edx = -rx * MathF.Sin(endRad) * sign;
        float edy = ry * MathF.Cos(endRad) * sign;
        float eLen = MathF.Sqrt((edx * edx) + (edy * edy));

        if (sLen > 1e-6f && eLen > 1e-6f)
        {
            var start = new CapEndpoint(sx, sy, sdx / sLen, sdy / sLen, pen.StartCap);
            var end = new CapEndpoint(ex, ey, edx / eLen, edy / eLen, pen.EndCap);
            DrawEndpointCaps(canvas, strokePaint, start, end);
        }
    }

    private static void DrawEndpointCaps(
        SKCanvas canvas,
        SKPaint strokePaint,
        CapEndpoint start,
        CapEndpoint end)
    {
        float halfW = strokePaint.StrokeWidth * 0.5f;
        if (halfW <= 0f)
        {
            return;
        }

        // Clone copies the stroke shader natively instead of reading SKPaint.Shader (which allocates a
        // finalizer-only wrapper); then reset everything the original fill paint did not inherit.
        SKBlendMode blendMode = strokePaint.BlendMode;
        using SKPaint fillPaint = strokePaint.Clone();
        fillPaint.Style = SKPaintStyle.Fill;
        fillPaint.PathEffect = null;
        fillPaint.ColorFilter = null;
        fillPaint.ImageFilter = null;
        fillPaint.MaskFilter = null;
        fillPaint.Blender = null;
        fillPaint.BlendMode = blendMode;

        DrawSingleCap(canvas, fillPaint, start, halfW);
        DrawSingleCap(canvas, fillPaint, end, halfW);
    }

    private static void DrawSingleCap(
        SKCanvas canvas,
        SKPaint fillPaint,
        CapEndpoint endpoint,
        float halfW)
    {
        float x = endpoint.X;
        float y = endpoint.Y;
        float dirX = endpoint.DirX;
        float dirY = endpoint.DirY;
        float perpX = -dirY;
        float perpY = dirX;
        float overlap = MathF.Min(0.5f, halfW * 0.25f);

        switch (endpoint.Cap)
        {
            case LineCap.Round:
            case LineCap.RoundAnchor:
                {
                    canvas.DrawCircle(x, y, halfW, fillPaint);
                    break;
                }

            case LineCap.Square:
            case LineCap.SquareAnchor:
                {
                    using var path = new SKPath();
                    path.MoveTo(x - (dirX * overlap) - (perpX * halfW), y - (dirY * overlap) - (perpY * halfW));
                    path.LineTo(x + (dirX * halfW) - (perpX * halfW), y + (dirY * halfW) - (perpY * halfW));
                    path.LineTo(x + (dirX * halfW) + (perpX * halfW), y + (dirY * halfW) + (perpY * halfW));
                    path.LineTo(x - (dirX * overlap) + (perpX * halfW), y - (dirY * overlap) + (perpY * halfW));
                    path.Close();
                    canvas.DrawPath(path, fillPaint);
                    break;
                }

            case LineCap.Triangle:
                {
                    using var path = new SKPath();
                    path.MoveTo(x - (dirX * overlap) - (perpX * halfW), y - (dirY * overlap) - (perpY * halfW));
                    path.LineTo(x - (perpX * halfW), y - (perpY * halfW));
                    path.LineTo(x + (dirX * halfW), y + (dirY * halfW));
                    path.LineTo(x + (perpX * halfW), y + (perpY * halfW));
                    path.LineTo(x - (dirX * overlap) + (perpX * halfW), y - (dirY * overlap) + (perpY * halfW));
                    path.Close();
                    canvas.DrawPath(path, fillPaint);
                    break;
                }
        }
    }
}
