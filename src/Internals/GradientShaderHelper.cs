using System.Drawing.Drawing2D;
using SkiaSharp;

namespace System.Drawing.Internals;

internal static class GradientShaderHelper
{
    public static SKShaderTileMode ToSKShaderTileMode(WrapMode wrapMode) => wrapMode switch
    {
        WrapMode.Tile => SKShaderTileMode.Repeat,
        WrapMode.TileFlipX or WrapMode.TileFlipY or WrapMode.TileFlipXY => SKShaderTileMode.Mirror,
        WrapMode.Clamp => SKShaderTileMode.Clamp,
        _ => SKShaderTileMode.Repeat,
    };

    public static Blend CreateSigmaBellBlend(float focus, float scale)
    {
        focus = Math.Clamp(focus, 0f, 1f);
        scale = Math.Clamp(scale, 0f, 1f);
        const int SampleCount = 17;
        var blend = new Blend(SampleCount);
        for (int i = 0; i < SampleCount; i++)
        {
            float pos = (float)i / (SampleCount - 1);
            blend.Positions[i] = pos;
            float t;
            if (pos <= focus)
            {
                t = focus > 0f ? pos / focus : 1f;
            }
            else
            {
                t = focus < 1f ? (1f - pos) / (1f - focus) : 1f;
            }

            float bell = 0.5f * (1f - MathF.Cos(t * MathF.PI));
            blend.Factors[i] = bell * scale;
        }

        return blend;
    }

    public static Blend CreateTriangularBlend(float focus, float scale)
    {
        focus = Math.Clamp(focus, 0f, 1f);
        scale = Math.Clamp(scale, 0f, 1f);
        if (focus <= 0f)
        {
            return new Blend(2) { Positions = [0f, 1f], Factors = [scale, 0f] };
        }

        if (focus >= 1f)
        {
            return new Blend(2) { Positions = [0f, 1f], Factors = [0f, scale] };
        }

        return new Blend(3)
        {
            Positions = [0f, focus, 1f],
            Factors = [0f, scale, 0f],
        };
    }

    public static (SKColor[] Colors, float[] Positions) BuildStops(
        Color startColor,
        Color endColor,
        Blend? blend,
        ColorBlend? colorBlend)
    {
        if (colorBlend is { Colors.Length: >= 2, Positions.Length: >= 2 } &&
            colorBlend.Colors.Length == colorBlend.Positions.Length)
        {
            var colors = new SKColor[colorBlend.Colors.Length];
            var positions = new float[colorBlend.Positions.Length];
            for (int i = 0; i < colors.Length; i++)
            {
                colors[i] = colorBlend.Colors[i].ToSKColor();
                positions[i] = colorBlend.Positions[i];
            }

            return (colors, positions);
        }

        if (blend is { Factors.Length: >= 2, Positions.Length: >= 2 } &&
            blend.Factors.Length == blend.Positions.Length)
        {
            var colors = new SKColor[blend.Factors.Length];
            var positions = new float[blend.Positions.Length];
            for (int i = 0; i < colors.Length; i++)
            {
                float f = Math.Clamp(blend.Factors[i], 0f, 1f);
                colors[i] = InterpolateColor(startColor, endColor, f);
                positions[i] = blend.Positions[i];
            }

            return (colors, positions);
        }

        return ([startColor.ToSKColor(), endColor.ToSKColor()], [0f, 1f]);
    }

    public static SKShader CreateEllipticalPathGradientShader(
        RectangleF bounds,
        PointF centerPoint,
        Color centerColor,
        Color surroundColor,
        float focusScale,
        Blend? blend,
        ColorBlend? colorBlend,
        WrapMode wrapMode,
        SKMatrix transform)
    {
        float rx = MathF.Max(bounds.Width * 0.5f, 0.5f);
        float ry = MathF.Max(bounds.Height * 0.5f, 0.5f);
        float ex = bounds.X + rx;
        float ey = bounds.Y + ry;
        float f = Math.Clamp(focusScale, 0f, 0.999f);

        // Normalized unit-circle coordinates where the ellipse boundary is ||p|| = 1.
        float nx = (centerPoint.X - ex) / rx;
        float ny = (centerPoint.Y - ey) / ry;
        var startCenter = new SKPoint(nx * (1f - f), ny * (1f - f));
        var endCenter = new SKPoint(0f, 0f);

        PathRingStop[] rings = BuildPathGradientRings(centerColor, blend, colorBlend);
        var colors = new SKColor[rings.Length];
        var positions = new float[rings.Length];
        for (int i = 0; i < rings.Length; i++)
        {
            colors[i] = EvalRingColor(rings[i], centerColor, surroundColor);
            positions[i] = rings[i].Radius;
        }

        SKMatrix unitToWorld = SKMatrix.CreateTranslation(ex, ey).PreConcat(SKMatrix.CreateScale(rx, ry));
        SKMatrix localMatrix = transform.PreConcat(unitToWorld);

        return SKShader.CreateTwoPointConicalGradient(
            startCenter,
            f,
            endCenter,
            1f,
            colors,
            positions,
            ToSKShaderTileMode(wrapMode),
            localMatrix);
    }

    public static SKShader CreatePathGradientShader(
        PointF[] boundaryPoints,
        RectangleF bounds,
        PointF centerPoint,
        Color centerColor,
        Color[] surroundColors,
        PointF focusScales,
        Blend? blend,
        ColorBlend? colorBlend,
        WrapMode wrapMode,
        SKMatrix transform)
    {
        int n = boundaryPoints.Length;
        if (n < 3 || bounds.Width <= 0f || bounds.Height <= 0f)
        {
            Color surround = surroundColors.Length > 0 ? surroundColors[0] : Color.Transparent;
            (SKColor[]? colors, float[]? positions) = BuildStops(centerColor, surround, blend, colorBlend);
            float radius = MathF.Max(MathF.Max(bounds.Width, bounds.Height) * 0.5f, 1f);
            return SKShader.CreateRadialGradient(
                centerPoint.ToSKPoint(),
                radius,
                colors,
                positions,
                ToSKShaderTileMode(wrapMode),
                transform);
        }

        float fx = Math.Clamp(focusScales.X, 0f, 1f);
        float fy = Math.Clamp(focusScales.Y, 0f, 1f);
        float cx = centerPoint.X;
        float cy = centerPoint.Y;

        var vertexSurround = new Color[n];
        for (int i = 0; i < n; i++)
        {
            vertexSurround[i] = surroundColors.Length > 0
                ? surroundColors[Math.Min(i, surroundColors.Length - 1)]
                : Color.Transparent;
        }

        // Build radial stops from focus (r = 0) to boundary (r = 1).
        // In GDI+ PathGradientBrush, Blend/InterpolationColors position 0 is boundary and 1 is center.
        PathRingStop[] stops = BuildPathGradientRings(centerColor, blend, colorBlend);
        int ringCount = stops.Length;

        var positionsList = new List<SKPoint>(n * ringCount * 6);
        var colorsList = new List<SKColor>(n * ringCount * 6);

        bool hasFocusArea = fx > 0.0001f || fy > 0.0001f;
        var centerSk = new SKPoint(cx, cy);

        // 1. Solid inner focus polygon when FocusScales > (0, 0).
        if (hasFocusArea)
        {
            SKColor innerColor = EvalRingColor(stops[0], centerColor, vertexSurround[0]);
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                SKPoint fi = EvalPoint(cx, cy, boundaryPoints[i], fx, fy, 0f);
                SKPoint fj = EvalPoint(cx, cy, boundaryPoints[j], fx, fy, 0f);
                SKColor ci = EvalRingColor(stops[0], centerColor, vertexSurround[i]);
                SKColor cj = EvalRingColor(stops[0], centerColor, vertexSurround[j]);
                positionsList.Add(centerSk);
                positionsList.Add(fi);
                positionsList.Add(fj);
                colorsList.Add(innerColor);
                colorsList.Add(ci);
                colorsList.Add(cj);
            }
        }

        // 2. Concentric gradient rings from focus (r = 0) to boundary (r = 1).
        for (int s = 0; s < ringCount - 1; s++)
        {
            PathRingStop ringA = stops[s];
            PathRingStop ringB = stops[s + 1];
            bool collapsedInner = s == 0 && !hasFocusArea;

            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                SKColor ca_i = EvalRingColor(ringA, centerColor, vertexSurround[i]);
                SKColor cb_i = EvalRingColor(ringB, centerColor, vertexSurround[i]);
                SKColor cb_j = EvalRingColor(ringB, centerColor, vertexSurround[j]);
                SKPoint pb_i = EvalPoint(cx, cy, boundaryPoints[i], fx, fy, ringB.Radius);
                SKPoint pb_j = EvalPoint(cx, cy, boundaryPoints[j], fx, fy, ringB.Radius);

                if (collapsedInner)
                {
                    positionsList.Add(centerSk);
                    positionsList.Add(pb_i);
                    positionsList.Add(pb_j);
                    colorsList.Add(ca_i);
                    colorsList.Add(cb_i);
                    colorsList.Add(cb_j);
                }
                else
                {
                    SKColor ca_j = EvalRingColor(ringA, centerColor, vertexSurround[j]);
                    SKPoint pa_i = EvalPoint(cx, cy, boundaryPoints[i], fx, fy, ringA.Radius);
                    SKPoint pa_j = EvalPoint(cx, cy, boundaryPoints[j], fx, fy, ringA.Radius);

                    // Triangle 1: (pa_i, pb_i, pb_j)
                    positionsList.Add(pa_i);
                    positionsList.Add(pb_i);
                    positionsList.Add(pb_j);
                    colorsList.Add(ca_i);
                    colorsList.Add(cb_i);
                    colorsList.Add(cb_j);

                    // Triangle 2: (pa_i, pb_j, pa_j)
                    positionsList.Add(pa_i);
                    positionsList.Add(pb_j);
                    positionsList.Add(pa_j);
                    colorsList.Add(ca_i);
                    colorsList.Add(cb_j);
                    colorsList.Add(ca_j);
                }
            }
        }

        // Extend an outer 1px skirt beyond the boundary when clamping so antialiased boundary pixels
        // never sample transparent background outside the vertex mesh.
        if (wrapMode == WrapMode.Clamp)
        {
            PathRingStop lastRing = stops[^1];
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                PointF pi = boundaryPoints[i];
                PointF pj = boundaryPoints[j];
                SKPoint ei = ExpandFromCenter(cx, cy, pi, 1.5f);
                SKPoint ej = ExpandFromCenter(cx, cy, pj, 1.5f);
                SKColor ci = EvalRingColor(lastRing, centerColor, vertexSurround[i]);
                SKColor cj = EvalRingColor(lastRing, centerColor, vertexSurround[j]);

                positionsList.Add(pi.ToSKPoint());
                positionsList.Add(ei);
                positionsList.Add(ej);
                colorsList.Add(ci);
                colorsList.Add(ci);
                colorsList.Add(cj);

                positionsList.Add(pi.ToSKPoint());
                positionsList.Add(ej);
                positionsList.Add(pj.ToSKPoint());
                colorsList.Add(ci);
                colorsList.Add(cj);
                colorsList.Add(cj);
            }
        }

        float originX = wrapMode == WrapMode.Clamp ? bounds.Left - 2f : bounds.Left;
        float originY = wrapMode == WrapMode.Clamp ? bounds.Top - 2f : bounds.Top;
        float tileW = wrapMode == WrapMode.Clamp ? bounds.Width + 4f : bounds.Width;
        float tileH = wrapMode == WrapMode.Clamp ? bounds.Height + 4f : bounds.Height;
        var localTileRect = new SKRect(0f, 0f, tileW, tileH);

        using var recorder = new SKPictureRecorder();
        using (SKCanvas canvas = recorder.BeginRecording(localTileRect))
        using (var vertices = SKVertices.CreateCopy(SKVertexMode.Triangles, positionsList.ToArray(), colorsList.ToArray()))
        using (var vPaint = new SKPaint { Color = SKColors.White, IsAntialias = false })
        {
            canvas.Translate(-originX, -originY);
            canvas.DrawVertices(vertices, SKBlendMode.Modulate, vPaint);
        }

        using SKPicture picture = recorder.EndRecording();
        (SKShaderTileMode tileX, SKShaderTileMode tileY) = ToSKShaderTileModes(wrapMode);
        SKMatrix shaderMatrix = transform.PreConcat(SKMatrix.CreateTranslation(originX, originY));
        return SKShader.CreatePicture(picture, tileX, tileY, shaderMatrix, localTileRect);
    }

    private readonly record struct PathRingStop(float Radius, float CenterFactor, Color? OverrideColor);

    private static PathRingStop[] BuildPathGradientRings(Color centerColor, Blend? blend, ColorBlend? colorBlend)
    {
        if (colorBlend is { Colors.Length: >= 2, Positions.Length: >= 2 } &&
            colorBlend.Colors.Length == colorBlend.Positions.Length)
        {
            var list = new List<PathRingStop>(colorBlend.Colors.Length);
            for (int i = 0; i < colorBlend.Colors.Length; i++)
            {
                float r = Math.Clamp(1f - colorBlend.Positions[i], 0f, 1f);
                list.Add(new PathRingStop(r, 0f, colorBlend.Colors[i]));
            }

            list.Sort((a, b) => a.Radius.CompareTo(b.Radius));
            if (list[0].Radius > 0f)
            {
                list.Insert(0, list[0] with { Radius = 0f });
            }

            if (list[^1].Radius < 1f)
            {
                list.Add(list[^1] with { Radius = 1f });
            }

            return list.ToArray();
        }

        if (blend is { Factors.Length: >= 2, Positions.Length: >= 2 } &&
            blend.Factors.Length == blend.Positions.Length)
        {
            var list = new List<PathRingStop>(blend.Factors.Length);
            for (int i = 0; i < blend.Factors.Length; i++)
            {
                float r = Math.Clamp(1f - blend.Positions[i], 0f, 1f);
                float f = Math.Clamp(blend.Factors[i], 0f, 1f);
                list.Add(new PathRingStop(r, f, null));
            }

            list.Sort((a, b) => a.Radius.CompareTo(b.Radius));
            if (list[0].Radius > 0f)
            {
                list.Insert(0, list[0] with { Radius = 0f });
            }

            if (list[^1].Radius < 1f)
            {
                list.Add(list[^1] with { Radius = 1f });
            }

            return list.ToArray();
        }

        return [new PathRingStop(0f, 1f, null), new PathRingStop(1f, 0f, null)];
    }

    private static SKPoint EvalPoint(float cx, float cy, PointF boundary, float fx, float fy, float r)
    {
        float sx = fx + (1f - fx) * r;
        float sy = fy + (1f - fy) * r;
        return new SKPoint(cx + (boundary.X - cx) * sx, cy + (boundary.Y - cy) * sy);
    }

    private static SKPoint ExpandFromCenter(float cx, float cy, PointF p, float pixels)
    {
        float dx = p.X - cx;
        float dy = p.Y - cy;
        float len = MathF.Sqrt(dx * dx + dy * dy);
        if (len < 1e-4f)
        {
            return p.ToSKPoint();
        }

        float scale = (len + pixels) / len;
        return new SKPoint(cx + dx * scale, cy + dy * scale);
    }

    private static SKColor EvalRingColor(PathRingStop stop, Color centerColor, Color surroundColor)
    {
        if (stop.OverrideColor.HasValue)
        {
            return stop.OverrideColor.Value.ToSKColor();
        }

        return InterpolateColor(surroundColor, centerColor, stop.CenterFactor);
    }

    public static (SKShaderTileMode TileX, SKShaderTileMode TileY) ToSKShaderTileModes(
        WrapMode wrapMode,
        SKShaderTileMode clampMode = SKShaderTileMode.Clamp) => wrapMode switch
        {
            WrapMode.Tile => (SKShaderTileMode.Repeat, SKShaderTileMode.Repeat),
            WrapMode.TileFlipX => (SKShaderTileMode.Mirror, SKShaderTileMode.Repeat),
            WrapMode.TileFlipY => (SKShaderTileMode.Repeat, SKShaderTileMode.Mirror),
            WrapMode.TileFlipXY => (SKShaderTileMode.Mirror, SKShaderTileMode.Mirror),
            _ => (clampMode, clampMode),
        };

    private static SKColor InterpolateColor(Color a, Color b, float t)
    {
        byte r = (byte)Math.Clamp((int)MathF.Round(a.R + (b.R - a.R) * t), 0, 255);
        byte g = (byte)Math.Clamp((int)MathF.Round(a.G + (b.G - a.G) * t), 0, 255);
        byte bl = (byte)Math.Clamp((int)MathF.Round(a.B + (b.B - a.B) * t), 0, 255);
        byte al = (byte)Math.Clamp((int)MathF.Round(a.A + (b.A - a.A) * t), 0, 255);
        return new SKColor(r, g, bl, al);
    }
}
