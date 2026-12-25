using System.Drawing.Drawing2D;
using SkiaSharp;

namespace System.Drawing.Internals;

internal static class LineCapRenderer
{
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
        DrawEndpointCaps(canvas, strokePaint, x1, y1, -ux, -uy, pen.StartCap, x2, y2, ux, uy, pen.EndCap);
    }

    public static void DrawArcEndpointCaps(
        SKCanvas canvas,
        SKPaint strokePaint,
        Pen pen,
        float x,
        float y,
        float width,
        float height,
        float startAngle,
        float sweepAngle)
    {
        if (width <= 0f || height <= 0f)
        {
            return;
        }

        float cx = x + (width * 0.5f);
        float cy = y + (height * 0.5f);
        float rx = width * 0.5f;
        float ry = height * 0.5f;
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
            DrawEndpointCaps(
                canvas,
                strokePaint,
                sx,
                sy,
                sdx / sLen,
                sdy / sLen,
                pen.StartCap,
                ex,
                ey,
                edx / eLen,
                edy / eLen,
                pen.EndCap);
        }
    }

    private static void DrawEndpointCaps(
        SKCanvas canvas,
        SKPaint strokePaint,
        float startX,
        float startY,
        float startDirX,
        float startDirY,
        LineCap startCap,
        float endX,
        float endY,
        float endDirX,
        float endDirY,
        LineCap endCap)
    {
        float halfW = strokePaint.StrokeWidth * 0.5f;
        if (halfW <= 0f)
        {
            return;
        }

        using var fillPaint = new SKPaint
        {
            Color = strokePaint.Color,
            Shader = strokePaint.Shader,
            Style = SKPaintStyle.Fill,
            IsAntialias = strokePaint.IsAntialias,
            BlendMode = strokePaint.BlendMode,
        };

        DrawSingleCap(canvas, fillPaint, startX, startY, startDirX, startDirY, halfW, startCap);
        DrawSingleCap(canvas, fillPaint, endX, endY, endDirX, endDirY, halfW, endCap);
    }

    private static void DrawSingleCap(
        SKCanvas canvas,
        SKPaint fillPaint,
        float x,
        float y,
        float dirX,
        float dirY,
        float halfW,
        LineCap cap)
    {
        float perpX = -dirY;
        float perpY = dirX;
        float overlap = MathF.Min(0.5f, halfW * 0.25f);

        switch (cap)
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
