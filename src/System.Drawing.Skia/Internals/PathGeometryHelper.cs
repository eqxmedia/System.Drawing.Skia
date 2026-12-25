using System.Drawing.Drawing2D;
using SkiaSharp;

namespace System.Drawing.Internals;

internal static class PathGeometryHelper
{
    public const byte TypeStart = (byte)PathPointType.Start;
    public const byte TypeLine = (byte)PathPointType.Line;
    public const byte TypeBezier = (byte)PathPointType.Bezier;
    public const byte TypeMask = (byte)PathPointType.PathTypeMask;
    public const byte FlagMarker = (byte)PathPointType.PathMarker;
    public const byte FlagCloseSubpath = (byte)PathPointType.CloseSubpath;

    private const float Kappa = 0.5522847498f;
    private const float DefaultTension = 0.5f;

    public readonly record struct CardinalSplineOptions(
        int Offset,
        int NumberOfSegments,
        float Tension,
        bool Closed,
        bool ConnectToCurrent = false);

    public static SKPath BuildSKPath(ReadOnlySpan<PointF> points, ReadOnlySpan<byte> types, FillMode fillMode)
    {
        var path = new SKPath
        {
            FillType = fillMode == FillMode.Winding ? SKPathFillType.Winding : SKPathFillType.EvenOdd,
        };

        int i = 0;
        while (i < points.Length)
        {
            i += AppendSegmentToSKPath(path, points, types, i);
        }

        return path;
    }

    private static int AppendSegmentToSKPath(SKPath path, ReadOnlySpan<PointF> points, ReadOnlySpan<byte> types, int index)
    {
        byte t = types[index];
        byte baseType = (byte)(t & TypeMask);
        bool close = (t & FlagCloseSubpath) != 0;

        if (baseType == TypeStart)
        {
            PointF p = points[index];
            path.MoveTo(p.X, p.Y);
            if (close)
            {
                path.Close();
            }

            return 1;
        }

        if (baseType == TypeBezier && index + 2 < points.Length)
        {
            PointF p0 = points[index];
            PointF p1 = points[index + 1];
            PointF p2 = points[index + 2];
            path.CubicTo(p0.X, p0.Y, p1.X, p1.Y, p2.X, p2.Y);
            if ((types[index + 2] & FlagCloseSubpath) != 0)
            {
                path.Close();
            }

            return 3;
        }

        PointF linePoint = points[index];
        path.LineTo(linePoint.X, linePoint.Y);
        if (close)
        {
            path.Close();
        }

        return 1;
    }

    public static bool TryComputeExactPolygonBounds(ReadOnlySpan<PointF> points, ReadOnlySpan<byte> types, out RectangleF bounds)
    {
        int count = points.Length;
        if (count == 0)
        {
            bounds = RectangleF.Empty;
            return true;
        }

        float minX = float.PositiveInfinity;
        float minY = float.PositiveInfinity;
        float maxX = float.NegativeInfinity;
        float maxY = float.NegativeInfinity;

        for (int i = 0; i < count; i++)
        {
            if ((types[i] & TypeMask) == TypeBezier)
            {
                bounds = RectangleF.Empty;
                return false;
            }

            PointF p = points[i];
            if (p.X < minX)
            {
                minX = p.X;
            }

            if (p.X > maxX)
            {
                maxX = p.X;
            }

            if (p.Y < minY)
            {
                minY = p.Y;
            }

            if (p.Y > maxY)
            {
                maxY = p.Y;
            }
        }

        bounds = new RectangleF(minX, minY, maxX - minX, maxY - minY);
        return true;
    }

    public static void AppendSKPath(
        SKPath skPath,
        List<PointF> points,
        List<byte> types,
        bool connectFirstFigure)
        => AppendSKPath(skPath, points, types, connectFirstFigure, 0f, 0f, pointBuffer: null);

    public static void AppendSKPath(
        SKPath skPath,
        List<PointF> points,
        List<byte> types,
        bool connectFirstFigure,
        float offsetX,
        float offsetY,
        SKPoint[]? pointBuffer)
    {
        using SKPath.RawIterator iter = skPath.CreateRawIterator();
        SKPoint[] pts = pointBuffer ?? new SKPoint[4];
        SKPathVerb verb;
        bool firstMove = true;

        while ((verb = iter.Next(pts)) != SKPathVerb.Done)
        {
            switch (verb)
            {
                case SKPathVerb.Move:
                    bool connect = firstMove && connectFirstFigure && points.Count > 0;
                    points.Add(new PointF(pts[0].X + offsetX, pts[0].Y + offsetY));
                    types.Add(connect ? TypeLine : TypeStart);
                    firstMove = false;
                    break;

                case SKPathVerb.Line:
                    points.Add(new PointF(pts[1].X + offsetX, pts[1].Y + offsetY));
                    types.Add(TypeLine);
                    break;

                case SKPathVerb.Quad:
                    AppendQuadAsCubic(
                        OffsetPoint(pts[0], offsetX, offsetY),
                        OffsetPoint(pts[1], offsetX, offsetY),
                        OffsetPoint(pts[2], offsetX, offsetY),
                        points,
                        types);
                    break;

                case SKPathVerb.Conic:
                    AppendConicAsCubics(pts, iter.ConicWeight(), offsetX, offsetY, points, types);
                    break;

                case SKPathVerb.Cubic:
                    points.Add(new PointF(pts[1].X + offsetX, pts[1].Y + offsetY));
                    types.Add(TypeBezier);
                    points.Add(new PointF(pts[2].X + offsetX, pts[2].Y + offsetY));
                    types.Add(TypeBezier);
                    points.Add(new PointF(pts[3].X + offsetX, pts[3].Y + offsetY));
                    types.Add(TypeBezier);
                    break;

                case SKPathVerb.Close:
                    if (types.Count > 0)
                    {
                        types[^1] |= FlagCloseSubpath;
                    }

                    break;
            }
        }
    }

    private static SKPoint OffsetPoint(SKPoint pt, float offsetX, float offsetY)
        => new(pt.X + offsetX, pt.Y + offsetY);

    private static void AppendConicAsCubics(
        SKPoint[] pts,
        float conicWeight,
        float offsetX,
        float offsetY,
        List<PointF> points,
        List<byte> types)
    {
        SKPoint[] quads = SKPath.ConvertConicToQuads(pts[0], pts[1], pts[2], conicWeight, 2);
        for (int q = 0; q + 2 < quads.Length; q += 2)
        {
            AppendQuadAsCubic(
                OffsetPoint(quads[q], offsetX, offsetY),
                OffsetPoint(quads[q + 1], offsetX, offsetY),
                OffsetPoint(quads[q + 2], offsetX, offsetY),
                points,
                types);
        }
    }

    public static void AppendEllipse(RectangleF rect, List<PointF> points, List<byte> types)
    {
        float rx = rect.Width * 0.5f;
        float ry = rect.Height * 0.5f;
        float cx = rect.X + rx;
        float cy = rect.Y + ry;
        float kx = rx * Kappa;
        float ky = ry * Kappa;

        points.Add(new PointF(cx + rx, cy));
        types.Add(TypeStart);

        AddCubic(points, types, new PointF(cx + rx, cy + ky), new PointF(cx + kx, cy + ry), new PointF(cx, cy + ry));
        AddCubic(points, types, new PointF(cx - kx, cy + ry), new PointF(cx - rx, cy + ky), new PointF(cx - rx, cy));
        AddCubic(points, types, new PointF(cx - rx, cy - ky), new PointF(cx - kx, cy - ry), new PointF(cx, cy - ry));
        AddCubic(points, types, new PointF(cx + kx, cy - ry), new PointF(cx + rx, cy - ky), new PointF(cx + rx, cy), close: true);
    }

    public static void AppendCardinalSpline(
        ReadOnlySpan<PointF> pts,
        CardinalSplineOptions options,
        List<PointF> outPoints,
        List<byte> outTypes)
    {
        if (pts.Length < 2)
        {
            return;
        }

        float s = options.Tension / 3f;
        int n = pts.Length;
        int segCount = options.Closed ? n : options.NumberOfSegments;

        PointF startPt = pts[options.Offset];
        outPoints.Add(startPt);
        outTypes.Add(options.ConnectToCurrent && outPoints.Count > 1 ? TypeLine : TypeStart);

        for (int i = 0; i < segCount; i++)
        {
            int idx1 = (options.Offset + i) % n;
            int idx2 = (options.Offset + i + 1) % n;
            int idx0 = options.Closed ? (idx1 - 1 + n) % n : Math.Max(0, idx1 - 1);
            int idx3 = options.Closed ? (idx2 + 1) % n : Math.Min(n - 1, idx2 + 1);

            PointF p0 = pts[idx0];
            PointF p1 = pts[idx1];
            PointF p2 = pts[idx2];
            PointF p3 = pts[idx3];

            PointF c1 = new(p1.X + (p2.X - p0.X) * s, p1.Y + (p2.Y - p0.Y) * s);
            PointF c2 = new(p2.X - (p3.X - p1.X) * s, p2.Y - (p3.Y - p1.Y) * s);
            AddCubic(outPoints, outTypes, c1, c2, p2, close: options.Closed && i == segCount - 1);
        }
    }

    public static SKPath BuildCardinalSplineSKPath(
        ReadOnlySpan<PointF> pts,
        int offset,
        int numberOfSegments,
        float tension,
        bool closed,
        FillMode fillMode = FillMode.Alternate)
    {
        var path = new SKPath
        {
            FillType = fillMode == FillMode.Winding ? SKPathFillType.Winding : SKPathFillType.EvenOdd,
        };

        int n = pts.Length;
        int segCount = closed ? n : numberOfSegments;
        if (n < 2 || segCount <= 0)
        {
            return path;
        }

        float s = tension / 3f;
        PointF startPt = pts[offset];
        path.MoveTo(startPt.X, startPt.Y);

        for (int i = 0; i < segCount; i++)
        {
            int idx1 = (offset + i) % n;
            int idx2 = (offset + i + 1) % n;
            int idx0 = closed ? (idx1 - 1 + n) % n : Math.Max(0, idx1 - 1);
            int idx3 = closed ? (idx2 + 1) % n : Math.Min(n - 1, idx2 + 1);

            PointF p0 = pts[idx0];
            PointF p1 = pts[idx1];
            PointF p2 = pts[idx2];
            PointF p3 = pts[idx3];

            if (s == 0f)
            {
                path.LineTo(p2.X, p2.Y);
            }
            else
            {
                float c1x = p1.X + (p2.X - p0.X) * s;
                float c1y = p1.Y + (p2.Y - p0.Y) * s;
                float c2x = p2.X - (p3.X - p1.X) * s;
                float c2y = p2.Y - (p3.Y - p1.Y) * s;
                path.CubicTo(c1x, c1y, c2x, c2y, p2.X, p2.Y);
            }
        }

        if (closed)
        {
            path.Close();
        }

        return path;
    }

    public static SKPath BuildCardinalSplineSKPath(
        ReadOnlySpan<Point> pts,
        int offset,
        int numberOfSegments,
        float tension,
        bool closed,
        FillMode fillMode = FillMode.Alternate)
    {
        var path = new SKPath
        {
            FillType = fillMode == FillMode.Winding ? SKPathFillType.Winding : SKPathFillType.EvenOdd,
        };

        int n = pts.Length;
        int segCount = closed ? n : numberOfSegments;
        if (n < 2 || segCount <= 0)
        {
            return path;
        }

        float s = tension / 3f;
        Point startPt = pts[offset];
        path.MoveTo(startPt.X, startPt.Y);

        for (int i = 0; i < segCount; i++)
        {
            int idx1 = (offset + i) % n;
            int idx2 = (offset + i + 1) % n;
            int idx0 = closed ? (idx1 - 1 + n) % n : Math.Max(0, idx1 - 1);
            int idx3 = closed ? (idx2 + 1) % n : Math.Min(n - 1, idx2 + 1);

            Point p0 = pts[idx0];
            Point p1 = pts[idx1];
            Point p2 = pts[idx2];
            Point p3 = pts[idx3];

            if (s == 0f)
            {
                path.LineTo(p2.X, p2.Y);
            }
            else
            {
                float c1x = p1.X + (p2.X - p0.X) * s;
                float c1y = p1.Y + (p2.Y - p0.Y) * s;
                float c2x = p2.X - (p3.X - p1.X) * s;
                float c2y = p2.Y - (p3.Y - p1.Y) * s;
                path.CubicTo(c1x, c1y, c2x, c2y, p2.X, p2.Y);
            }
        }

        if (closed)
        {
            path.Close();
        }

        return path;
    }

    public static void FlattenPath(
        ReadOnlySpan<PointF> srcPoints,
        ReadOnlySpan<byte> srcTypes,
        float flatness,
        out List<PointF> dstPoints,
        out List<byte> dstTypes)
    {
        float tol = MathF.Max(flatness, 0.01f);
        float tolSq = tol * tol;
        int initialCap = Math.Max(srcPoints.Length * 2, 16);
        dstPoints = new List<PointF>(initialCap);
        dstTypes = new List<byte>(initialCap);

        int count = srcPoints.Length;
        int i = 0;
        PointF current = PointF.Empty;
        while (i < count)
        {
            byte t = srcTypes[i];
            byte baseType = (byte)(t & TypeMask);
            if (baseType == TypeStart || baseType == TypeLine)
            {
                current = srcPoints[i];
                dstPoints.Add(current);
                dstTypes.Add(t);
                i++;
            }
            else if (baseType == TypeBezier && i + 2 < count)
            {
                PointF p1 = srcPoints[i];
                PointF p2 = srcPoints[i + 1];
                PointF p3 = srcPoints[i + 2];
                byte endFlags = (byte)(srcTypes[i + 2] & ~TypeMask);
                SubdivideCubic(new CubicSegment(current, p1, p2, p3), tolSq, dstPoints, dstTypes);
                if (dstTypes.Count > 0)
                {
                    dstTypes[^1] |= endFlags;
                }

                current = p3;
                i += 3;
            }
            else
            {
                current = srcPoints[i];
                dstPoints.Add(current);
                dstTypes.Add((byte)(TypeLine | (t & ~TypeMask)));
                i++;
            }
        }
    }

    public static void WarpPoints(Span<PointF> points, RectangleF srcRect, ReadOnlySpan<PointF> destPoints, WarpMode warpMode)
    {
        if (points.IsEmpty)
        {
            return;
        }

        PointF p0 = destPoints[0];
        PointF p1 = destPoints[1];
        PointF p2 = destPoints[2];
        PointF p3 = destPoints.Length >= 4
            ? destPoints[3]
            : new PointF(p1.X + p2.X - p0.X, p1.Y + p2.Y - p0.Y);

        bool useBilinear = warpMode == WarpMode.Bilinear || destPoints.Length == 3;
        if (!useBilinear && TryWarpPerspective(points, srcRect, p0, p1, p2, p3))
        {
            return;
        }

        WarpBilinear(points, srcRect, p0, p1, p2, p3);
    }

    private static bool TryWarpPerspective(
        Span<PointF> points,
        RectangleF srcRect,
        PointF p0,
        PointF p1,
        PointF p2,
        PointF p3)
    {
        float dx1 = p1.X - p3.X;
        float dx2 = p2.X - p3.X;
        float dx3 = p0.X - p1.X + p3.X - p2.X;
        float dy1 = p1.Y - p3.Y;
        float dy2 = p2.Y - p3.Y;
        float dy3 = p0.Y - p1.Y + p3.Y - p2.Y;
        float det = dx1 * dy2 - dx2 * dy1;
        if (MathF.Abs(det) < 1e-6f)
        {
            return false;
        }

        float srcX = srcRect.X;
        float srcY = srcRect.Y;
        float invW = srcRect.Width != 0f ? 1f / srcRect.Width : 0f;
        float invH = srcRect.Height != 0f ? 1f / srcRect.Height : 0f;

        float invDet = 1f / det;
        float g = (dx3 * dy2 - dx2 * dy3) * invDet;
        float h = (dx1 * dy3 - dx3 * dy1) * invDet;
        float a = p1.X - p0.X + g * p1.X;
        float b = p2.X - p0.X + h * p2.X;
        float c = p0.X;
        float d = p1.Y - p0.Y + g * p1.Y;
        float e = p2.Y - p0.Y + h * p2.Y;
        float f = p0.Y;

        for (int i = 0; i < points.Length; i++)
        {
            PointF pt = points[i];
            float u = (pt.X - srcX) * invW;
            float v = (pt.Y - srcY) * invH;
            float w = g * u + h * v + 1f;
            float nx = a * u + b * v + c;
            float ny = d * u + e * v + f;
            if (MathF.Abs(w) >= 1e-6f)
            {
                float invWCoord = 1f / w;
                nx *= invWCoord;
                ny *= invWCoord;
            }

            points[i] = new PointF(nx, ny);
        }

        return true;
    }

    private static void WarpBilinear(
        Span<PointF> points,
        RectangleF srcRect,
        PointF p0,
        PointF p1,
        PointF p2,
        PointF p3)
    {
        float srcX = srcRect.X;
        float srcY = srcRect.Y;
        float invW = srcRect.Width != 0f ? 1f / srcRect.Width : 0f;
        float invH = srcRect.Height != 0f ? 1f / srcRect.Height : 0f;

        for (int i = 0; i < points.Length; i++)
        {
            PointF pt = points[i];
            float u = (pt.X - srcX) * invW;
            float v = (pt.Y - srcY) * invH;
            float oneMinusU = 1f - u;
            float oneMinusV = 1f - v;
            float w00 = oneMinusU * oneMinusV;
            float w10 = u * oneMinusV;
            float w01 = oneMinusU * v;
            float w11 = u * v;
            float x = w00 * p0.X + w10 * p1.X + w01 * p2.X + w11 * p3.X;
            float y = w00 * p0.Y + w10 * p1.Y + w01 * p2.Y + w11 * p3.Y;
            points[i] = new PointF(x, y);
        }
    }

    public static PointF WarpPoint(PointF pt, RectangleF srcRect, ReadOnlySpan<PointF> destPoints, WarpMode warpMode)
    {
        Span<PointF> single = [pt];
        WarpPoints(single, srcRect, destPoints, warpMode);
        return single[0];
    }

    public static float DefaultCurveTension => DefaultTension;

    private static void AddCubic(List<PointF> points, List<byte> types, PointF c1, PointF c2, PointF end, bool close = false)
    {
        points.Add(c1);
        types.Add(TypeBezier);
        points.Add(c2);
        types.Add(TypeBezier);
        points.Add(end);
        types.Add(close ? (byte)(TypeBezier | FlagCloseSubpath) : TypeBezier);
    }

    private static void AppendQuadAsCubic(SKPoint p0, SKPoint p1, SKPoint p2, List<PointF> points, List<byte> types)
    {
        const float TwoThirds = 2f / 3f;
        var c1 = new PointF(p0.X + TwoThirds * (p1.X - p0.X), p0.Y + TwoThirds * (p1.Y - p0.Y));
        var c2 = new PointF(p2.X + TwoThirds * (p1.X - p2.X), p2.Y + TwoThirds * (p1.Y - p2.Y));
        AddCubic(points, types, c1, c2, new PointF(p2.X, p2.Y));
    }

    private readonly record struct CubicSegment(PointF P0, PointF P1, PointF P2, PointF P3);

    private static void SubdivideCubic(
        CubicSegment segment,
        float toleranceSq,
        List<PointF> outPoints,
        List<byte> outTypes,
        int depth = 0)
    {
        PointF p0 = segment.P0;
        PointF p1 = segment.P1;
        PointF p2 = segment.P2;
        PointF p3 = segment.P3;
        float dx = p3.X - p0.X;
        float dy = p3.Y - p0.Y;
        float d2 = MathF.Abs((p1.X - p3.X) * dy - (p1.Y - p3.Y) * dx);
        float d3 = MathF.Abs((p2.X - p3.X) * dy - (p2.Y - p3.Y) * dx);
        float lenSq = dx * dx + dy * dy;

        if (depth >= 10 || (d2 + d3) * (d2 + d3) <= toleranceSq * MathF.Max(lenSq, 1e-6f))
        {
            outPoints.Add(p3);
            outTypes.Add(TypeLine);
            return;
        }

        PointF p01 = Mid(p0, p1);
        PointF p12 = Mid(p1, p2);
        PointF p23 = Mid(p2, p3);
        PointF p012 = Mid(p01, p12);
        PointF p123 = Mid(p12, p23);
        PointF p0123 = Mid(p012, p123);

        SubdivideCubic(new CubicSegment(p0, p01, p012, p0123), toleranceSq, outPoints, outTypes, depth + 1);
        SubdivideCubic(new CubicSegment(p0123, p123, p23, p3), toleranceSq, outPoints, outTypes, depth + 1);
    }

    private static PointF Mid(PointF a, PointF b) => new((a.X + b.X) * 0.5f, (a.Y + b.Y) * 0.5f);
}
