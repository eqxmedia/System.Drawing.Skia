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

    public readonly record struct PathGradientStyle(
        Color CenterColor,
        Blend? Blend,
        ColorBlend? ColorBlend,
        WrapMode WrapMode,
        SKMatrix Transform);

    public static SKShader CreateEllipticalPathGradientShader(
        RectangleF bounds,
        PointF centerPoint,
        Color surroundColor,
        float focusScale,
        PathGradientStyle style)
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

        PathRingStop[] rings = BuildPathGradientRings(style.Blend, style.ColorBlend);
        var colors = new SKColor[rings.Length];
        var positions = new float[rings.Length];
        for (int i = 0; i < rings.Length; i++)
        {
            colors[i] = EvalRingColor(rings[i], style.CenterColor, surroundColor);
            positions[i] = rings[i].Radius;
        }

        SKMatrix unitToWorld = SKMatrix.CreateTranslation(ex, ey).PreConcat(SKMatrix.CreateScale(rx, ry));
        SKMatrix localMatrix = style.Transform.PreConcat(unitToWorld);

        return SKShader.CreateTwoPointConicalGradient(
            startCenter,
            f,
            endCenter,
            1f,
            colors,
            positions,
            ToSKShaderTileMode(style.WrapMode),
            localMatrix);
    }

    public static SKShader CreatePathGradientShader(
        PointF[] boundaryPoints,
        RectangleF bounds,
        PointF centerPoint,
        Color[] surroundColors,
        PointF focusScales,
        PathGradientStyle style)
    {
        int n = boundaryPoints.Length;
        if (n < 3 || bounds.Width <= 0f || bounds.Height <= 0f)
        {
            return CreateFallbackRadialShader(bounds, centerPoint, surroundColors, style);
        }

        var clampedFocus = new PointF(Math.Clamp(focusScales.X, 0f, 1f), Math.Clamp(focusScales.Y, 0f, 1f));
        Color[] vertexSurround = BuildVertexSurroundColors(n, surroundColors);

        // Build radial stops from focus (r = 0) to boundary (r = 1).
        // In GDI+ PathGradientBrush, Blend/InterpolationColors position 0 is boundary and 1 is center.
        PathRingStop[] stops = BuildPathGradientRings(style.Blend, style.ColorBlend);
        var ctx = new PathMeshContext(
            boundaryPoints,
            centerPoint,
            style.CenterColor,
            vertexSurround,
            clampedFocus,
            new List<SKPoint>(n * stops.Length * 6),
            new List<SKColor>(n * stops.Length * 6));

        bool hasFocusArea = clampedFocus.X > 0.0001f || clampedFocus.Y > 0.0001f;
        if (hasFocusArea)
        {
            AppendFocusAreaTriangles(in ctx, stops[0]);
        }

        AppendConcentricRingTriangles(in ctx, stops, hasFocusArea);

        // Extend an outer 1px skirt beyond the boundary when clamping so antialiased boundary pixels
        // never sample transparent background outside the vertex mesh.
        if (style.WrapMode == WrapMode.Clamp)
        {
            AppendClampSkirtTriangles(in ctx, stops[^1]);
        }

        return CreateVerticesPictureShader(bounds, ctx.Positions, ctx.Colors, style.WrapMode, style.Transform);
    }

    private readonly record struct PathRingStop(float Radius, float CenterFactor, Color? OverrideColor, int Order = 0);

    private readonly struct PathMeshContext(
        PointF[] boundaryPoints,
        PointF centerPoint,
        Color centerColor,
        Color[] vertexSurround,
        PointF focusScales,
        List<SKPoint> positions,
        List<SKColor> colors)
    {
        public PointF[] BoundaryPoints { get; } = boundaryPoints;
        public PointF CenterPoint { get; } = centerPoint;
        public Color CenterColor { get; } = centerColor;
        public Color[] VertexSurround { get; } = vertexSurround;
        public PointF FocusScales { get; } = focusScales;
        public List<SKPoint> Positions { get; } = positions;
        public List<SKColor> Colors { get; } = colors;
    }

    private static SKShader CreateFallbackRadialShader(
        RectangleF bounds,
        PointF centerPoint,
        Color[] surroundColors,
        PathGradientStyle style)
    {
        Color surround = surroundColors.Length > 0 ? surroundColors[0] : Color.Transparent;
        (SKColor[] colors, float[] positions) = BuildStops(style.CenterColor, surround, style.Blend, style.ColorBlend);
        float radius = MathF.Max(MathF.Max(bounds.Width, bounds.Height) * 0.5f, 1f);
        return SKShader.CreateRadialGradient(
            centerPoint.ToSKPoint(),
            radius,
            colors,
            positions,
            ToSKShaderTileMode(style.WrapMode),
            style.Transform);
    }

    private static Color[] BuildVertexSurroundColors(int vertexCount, Color[] surroundColors)
    {
        var vertexSurround = new Color[vertexCount];
        for (int i = 0; i < vertexCount; i++)
        {
            vertexSurround[i] = surroundColors.Length > 0
                ? surroundColors[Math.Min(i, surroundColors.Length - 1)]
                : Color.Transparent;
        }

        return vertexSurround;
    }

    private static void AppendFocusAreaTriangles(in PathMeshContext ctx, PathRingStop firstStop)
    {
        int n = ctx.BoundaryPoints.Length;
        float cx = ctx.CenterPoint.X;
        float cy = ctx.CenterPoint.Y;
        var centerSk = new SKPoint(cx, cy);
        SKColor innerColor = EvalRingColor(firstStop, ctx.CenterColor, ctx.VertexSurround[0]);

        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            SKPoint fi = EvalPoint(cx, cy, ctx.BoundaryPoints[i], ctx.FocusScales.X, ctx.FocusScales.Y, 0f);
            SKPoint fj = EvalPoint(cx, cy, ctx.BoundaryPoints[j], ctx.FocusScales.X, ctx.FocusScales.Y, 0f);
            SKColor ci = EvalRingColor(firstStop, ctx.CenterColor, ctx.VertexSurround[i]);
            SKColor cj = EvalRingColor(firstStop, ctx.CenterColor, ctx.VertexSurround[j]);
            ctx.Positions.Add(centerSk);
            ctx.Positions.Add(fi);
            ctx.Positions.Add(fj);
            ctx.Colors.Add(innerColor);
            ctx.Colors.Add(ci);
            ctx.Colors.Add(cj);
        }
    }

    private static void AppendConcentricRingTriangles(in PathMeshContext ctx, PathRingStop[] stops, bool hasFocusArea)
    {
        int n = ctx.BoundaryPoints.Length;
        for (int s = 0; s < stops.Length - 1; s++)
        {
            PathRingStop ringA = stops[s];
            PathRingStop ringB = stops[s + 1];
            bool collapsedInner = s == 0 && !hasFocusArea;

            for (int i = 0; i < n; i++)
            {
                AppendRingSegment(in ctx, ringA, ringB, collapsedInner, i);
            }
        }
    }

    private static void AppendRingSegment(
        in PathMeshContext ctx,
        PathRingStop ringA,
        PathRingStop ringB,
        bool collapsedInner,
        int index)
    {
        int n = ctx.BoundaryPoints.Length;
        int nextIndex = (index + 1) % n;
        float cx = ctx.CenterPoint.X;
        float cy = ctx.CenterPoint.Y;
        float fx = ctx.FocusScales.X;
        float fy = ctx.FocusScales.Y;

        SKColor caI = EvalRingColor(ringA, ctx.CenterColor, ctx.VertexSurround[index]);
        SKColor cbI = EvalRingColor(ringB, ctx.CenterColor, ctx.VertexSurround[index]);
        SKColor cbJ = EvalRingColor(ringB, ctx.CenterColor, ctx.VertexSurround[nextIndex]);
        SKPoint pbI = EvalPoint(cx, cy, ctx.BoundaryPoints[index], fx, fy, ringB.Radius);
        SKPoint pbJ = EvalPoint(cx, cy, ctx.BoundaryPoints[nextIndex], fx, fy, ringB.Radius);

        if (collapsedInner)
        {
            ctx.Positions.Add(new SKPoint(cx, cy));
            ctx.Positions.Add(pbI);
            ctx.Positions.Add(pbJ);
            ctx.Colors.Add(caI);
            ctx.Colors.Add(cbI);
            ctx.Colors.Add(cbJ);
            return;
        }

        SKColor caJ = EvalRingColor(ringA, ctx.CenterColor, ctx.VertexSurround[nextIndex]);
        SKPoint paI = EvalPoint(cx, cy, ctx.BoundaryPoints[index], fx, fy, ringA.Radius);
        SKPoint paJ = EvalPoint(cx, cy, ctx.BoundaryPoints[nextIndex], fx, fy, ringA.Radius);

        ctx.Positions.Add(paI);
        ctx.Positions.Add(pbI);
        ctx.Positions.Add(pbJ);
        ctx.Colors.Add(caI);
        ctx.Colors.Add(cbI);
        ctx.Colors.Add(cbJ);

        ctx.Positions.Add(paI);
        ctx.Positions.Add(pbJ);
        ctx.Positions.Add(paJ);
        ctx.Colors.Add(caI);
        ctx.Colors.Add(cbJ);
        ctx.Colors.Add(caJ);
    }

    private static void AppendClampSkirtTriangles(in PathMeshContext ctx, PathRingStop lastRing)
    {
        int n = ctx.BoundaryPoints.Length;
        float cx = ctx.CenterPoint.X;
        float cy = ctx.CenterPoint.Y;

        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            PointF pi = ctx.BoundaryPoints[i];
            PointF pj = ctx.BoundaryPoints[j];
            SKPoint ei = ExpandFromCenter(cx, cy, pi, 1.5f);
            SKPoint ej = ExpandFromCenter(cx, cy, pj, 1.5f);
            SKColor ci = EvalRingColor(lastRing, ctx.CenterColor, ctx.VertexSurround[i]);
            SKColor cj = EvalRingColor(lastRing, ctx.CenterColor, ctx.VertexSurround[j]);

            ctx.Positions.Add(pi.ToSKPoint());
            ctx.Positions.Add(ei);
            ctx.Positions.Add(ej);
            ctx.Colors.Add(ci);
            ctx.Colors.Add(ci);
            ctx.Colors.Add(cj);

            ctx.Positions.Add(pi.ToSKPoint());
            ctx.Positions.Add(ej);
            ctx.Positions.Add(pj.ToSKPoint());
            ctx.Colors.Add(ci);
            ctx.Colors.Add(cj);
            ctx.Colors.Add(cj);
        }
    }

    private static SKShader CreateVerticesPictureShader(
        RectangleF bounds,
        List<SKPoint> positions,
        List<SKColor> colors,
        WrapMode wrapMode,
        SKMatrix transform)
    {
        float originX = wrapMode == WrapMode.Clamp ? bounds.Left - 2f : bounds.Left;
        float originY = wrapMode == WrapMode.Clamp ? bounds.Top - 2f : bounds.Top;
        float tileW = wrapMode == WrapMode.Clamp ? bounds.Width + 4f : bounds.Width;
        float tileH = wrapMode == WrapMode.Clamp ? bounds.Height + 4f : bounds.Height;
        var localTileRect = new SKRect(0f, 0f, tileW, tileH);

        using var recorder = new SKPictureRecorder();
        using (SKCanvas canvas = recorder.BeginRecording(localTileRect))
        using (var vertices = SKVertices.CreateCopy(SKVertexMode.Triangles, positions.ToArray(), colors.ToArray()))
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

    private static PathRingStop[] BuildPathGradientRings(Blend? blend, ColorBlend? colorBlend)
    {
        if (colorBlend is { Colors.Length: >= 2, Positions.Length: >= 2 } &&
            colorBlend.Colors.Length == colorBlend.Positions.Length)
        {
            var list = new List<PathRingStop>(colorBlend.Colors.Length);
            for (int i = colorBlend.Colors.Length - 1, seq = 0; i >= 0; i--, seq++)
            {
                float r = Math.Clamp(1f - colorBlend.Positions[i], 0f, 1f);
                list.Add(new PathRingStop(r, 0f, colorBlend.Colors[i], seq));
            }

            return NormalizeRingStops(list);
        }

        if (blend is { Factors.Length: >= 2, Positions.Length: >= 2 } &&
            blend.Factors.Length == blend.Positions.Length)
        {
            var list = new List<PathRingStop>(blend.Factors.Length);
            for (int i = blend.Factors.Length - 1, seq = 0; i >= 0; i--, seq++)
            {
                float r = Math.Clamp(1f - blend.Positions[i], 0f, 1f);
                float f = Math.Clamp(blend.Factors[i], 0f, 1f);
                list.Add(new PathRingStop(r, f, null, seq));
            }

            return NormalizeRingStops(list);
        }

        return [new PathRingStop(0f, 1f, null, 0), new PathRingStop(1f, 0f, null, 1)];
    }

    private static PathRingStop[] NormalizeRingStops(List<PathRingStop> list)
    {
        list.Sort(static (a, b) =>
        {
            int cmp = a.Radius.CompareTo(b.Radius);
            return cmp != 0 ? cmp : a.Order.CompareTo(b.Order);
        });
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
