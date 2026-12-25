using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Internals;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class PathGeometryHelperTests
{
    [Fact]
    public void BuildSKPath_HandlesStartLineBezierCloseAndTruncatedBezier()
    {
        PointF[] pts =
        [
            new PointF(0f, 0f),
            new PointF(10f, 0f),
            new PointF(15f, 5f),
            new PointF(15f, 15f),
            new PointF(10f, 20f),
            new PointF(5f, 20f),
        ];
        byte[] types =
        [
            (byte)(PathGeometryHelper.TypeStart | PathGeometryHelper.FlagCloseSubpath),
            (byte)(PathGeometryHelper.TypeLine | PathGeometryHelper.FlagCloseSubpath),
            PathGeometryHelper.TypeBezier,
            PathGeometryHelper.TypeBezier,
            (byte)(PathGeometryHelper.TypeBezier | PathGeometryHelper.FlagCloseSubpath),
            (byte)(PathGeometryHelper.TypeBezier | PathGeometryHelper.FlagCloseSubpath), // Truncated trailing bezier fallback.
        ];

        using SKPath skWinding = PathGeometryHelper.BuildSKPath(pts, types, FillMode.Winding);
        Assert.Equal(SKPathFillType.Winding, skWinding.FillType);
        Assert.False(skWinding.IsEmpty);

        using SKPath skAlt = PathGeometryHelper.BuildSKPath(pts, types, FillMode.Alternate);
        Assert.Equal(SKPathFillType.EvenOdd, skAlt.FillType);
    }

    [Fact]
    public void TryComputeExactPolygonBounds_HandlesEmptyPolygonAndBezier()
    {
        Assert.True(PathGeometryHelper.TryComputeExactPolygonBounds([], [], out RectangleF emptyBounds));
        Assert.Equal(RectangleF.Empty, emptyBounds);

        PointF[] poly = [new PointF(5f, 10f), new PointF(25f, 5f), new PointF(15f, 30f)];
        byte[] polyTypes = [PathGeometryHelper.TypeStart, PathGeometryHelper.TypeLine, PathGeometryHelper.TypeLine];
        Assert.True(PathGeometryHelper.TryComputeExactPolygonBounds(poly, polyTypes, out RectangleF polyBounds));
        Assert.Equal(new RectangleF(5f, 5f, 20f, 25f), polyBounds);

        byte[] bezierTypes = [PathGeometryHelper.TypeStart, PathGeometryHelper.TypeBezier, PathGeometryHelper.TypeBezier];
        Assert.False(PathGeometryHelper.TryComputeExactPolygonBounds(poly, bezierTypes, out RectangleF bezierBounds));
        Assert.Equal(RectangleF.Empty, bezierBounds);
    }

    [Fact]
    public void AppendSKPath_ConvertsAllVerbsWithAndWithoutOffset()
    {
        using var skPath = new SKPath();
        skPath.MoveTo(0f, 0f);
        skPath.LineTo(10f, 0f);
        skPath.QuadTo(15f, 5f, 10f, 10f);
        skPath.ConicTo(5f, 15f, 0f, 10f, 0.707f);
        skPath.CubicTo(-5f, 8f, -5f, 2f, 0f, 0f);
        skPath.Close();

        var ptsNoOffset = new List<PointF>();
        var typesNoOffset = new List<byte>();
        PathGeometryHelper.AppendSKPath(skPath, ptsNoOffset, typesNoOffset, connectFirstFigure: false);
        Assert.True(ptsNoOffset.Count > 10);
        Assert.Equal(PathGeometryHelper.TypeStart, typesNoOffset[0]);
        Assert.NotEqual(0, typesNoOffset[^1] & PathGeometryHelper.FlagCloseSubpath);

        // Append again with offset and connectFirstFigure: true.
        int prevCount = ptsNoOffset.Count;
        var buffer = new SKPoint[4];
        PathGeometryHelper.AppendSKPath(skPath, ptsNoOffset, typesNoOffset, connectFirstFigure: true, 100f, 50f, buffer);
        Assert.Equal(PathGeometryHelper.TypeLine, typesNoOffset[prevCount]);
        Assert.Equal(new PointF(100f, 50f), ptsNoOffset[prevCount]);
    }

    [Fact]
    public void AppendEllipse_AppendsClosedThirteenPointCubicEllipse()
    {
        var pts = new List<PointF>();
        var types = new List<byte>();
        PathGeometryHelper.AppendEllipse(new RectangleF(0f, 0f, 20f, 10f), pts, types);

        Assert.Equal(13, pts.Count);
        Assert.Equal(13, types.Count);
        Assert.Equal(PathGeometryHelper.TypeStart, types[0]);
        Assert.Equal((byte)(PathGeometryHelper.TypeBezier | PathGeometryHelper.FlagCloseSubpath), types[^1]);
        Assert.Equal(new PointF(20f, 5f), pts[0]);
        Assert.Equal(new PointF(20f, 5f), pts[^1]);
    }

    [Fact]
    public void CardinalSplineHelpers_BuildOpenClosedZeroTensionAndIntegerPaths()
    {
        Assert.Equal(0.5f, PathGeometryHelper.DefaultCurveTension);

        var outPts = new List<PointF>();
        var outTypes = new List<byte>();
        PathGeometryHelper.AppendCardinalSpline(
            [new PointF(0f, 0f)],
            new PathGeometryHelper.CardinalSplineOptions(0, 0, 0.5f, Closed: false, ConnectToCurrent: false),
            outPts,
            outTypes);
        Assert.Empty(outPts);

        PointF[] ptsF = [new PointF(0f, 0f), new PointF(10f, 10f), new PointF(20f, 0f), new PointF(30f, 10f)];
        PathGeometryHelper.AppendCardinalSpline(
            ptsF,
            new PathGeometryHelper.CardinalSplineOptions(0, 3, 0.5f, Closed: false, ConnectToCurrent: false),
            outPts,
            outTypes);
        int openCount = outPts.Count;
        Assert.Equal(10, openCount);

        PathGeometryHelper.AppendCardinalSpline(
            ptsF,
            new PathGeometryHelper.CardinalSplineOptions(0, 4, 0.5f, Closed: true, ConnectToCurrent: true),
            outPts,
            outTypes);
        Assert.Equal(PathGeometryHelper.TypeLine, outTypes[openCount]);
        Assert.NotEqual(0, outTypes[^1] & PathGeometryHelper.FlagCloseSubpath);

        using SKPath emptySk = PathGeometryHelper.BuildCardinalSplineSKPath(ReadOnlySpan<PointF>.Empty, 0, 0, 0.5f, false);
        Assert.True(emptySk.IsEmpty);

        using SKPath linearSkF = PathGeometryHelper.BuildCardinalSplineSKPath(ptsF, 0, 3, tension: 0f, closed: false, FillMode.Winding);
        Assert.Equal(SKPathFillType.Winding, linearSkF.FillType);
        Assert.False(linearSkF.IsEmpty);

        using SKPath closedSkF = PathGeometryHelper.BuildCardinalSplineSKPath(ptsF, 0, 4, tension: 0.5f, closed: true, FillMode.Alternate);
        Assert.Equal(SKPathFillType.EvenOdd, closedSkF.FillType);
        Assert.False(closedSkF.IsEmpty);

        Point[] ptsI = [new Point(0, 0), new Point(10, 10), new Point(20, 0), new Point(30, 10)];
        using SKPath emptySkI = PathGeometryHelper.BuildCardinalSplineSKPath(ReadOnlySpan<Point>.Empty, 0, 0, 0.5f, false);
        Assert.True(emptySkI.IsEmpty);

        using SKPath linearSkI = PathGeometryHelper.BuildCardinalSplineSKPath(ptsI, 0, 3, tension: 0f, closed: false, FillMode.Winding);
        Assert.False(linearSkI.IsEmpty);

        using SKPath closedSkI = PathGeometryHelper.BuildCardinalSplineSKPath(ptsI, 0, 4, tension: 0.5f, closed: true, FillMode.Alternate);
        Assert.False(closedSkI.IsEmpty);
    }

    [Fact]
    public void FlattenPath_SubdividesBeziersAndPreservesFlags()
    {
        var pts = new List<PointF>();
        var types = new List<byte>();
        PathGeometryHelper.AppendEllipse(new RectangleF(0f, 0f, 100f, 100f), pts, types);

        // Add a trailing truncated bezier to cover fallback branch.
        pts.Add(new PointF(50f, 50f));
        types.Add(PathGeometryHelper.TypeBezier);

        PathGeometryHelper.FlattenPath(pts.ToArray(), types.ToArray(), 0.25f, out List<PointF> flatPts, out List<byte> flatTypes);

        Assert.True(flatPts.Count > 20);
        Assert.Equal(flatPts.Count, flatTypes.Count);
        Assert.DoesNotContain(flatTypes, t => (t & PathGeometryHelper.TypeMask) == PathGeometryHelper.TypeBezier);
        Assert.Contains(flatTypes, t => (t & PathGeometryHelper.FlagCloseSubpath) != 0);
    }

    [Fact]
    public void WarpPointsAndWarpPoint_SupportPerspectiveBilinearAndEdgeCases()
    {
        var src = new RectangleF(0f, 0f, 10f, 10f);
        PointF[] quad = [new PointF(0f, 0f), new PointF(20f, 0f), new PointF(0f, 20f), new PointF(30f, 30f)];

        // Empty span is no-op.
        PathGeometryHelper.WarpPoints(Span<PointF>.Empty, src, quad, WarpMode.Perspective);

        // Perspective warp maps corners accurately.
        PointF warpedCorner = PathGeometryHelper.WarpPoint(new PointF(10f, 10f), src, quad, WarpMode.Perspective);
        Assert.Equal(30f, warpedCorner.X, 2);
        Assert.Equal(30f, warpedCorner.Y, 2);

        // Bilinear warp maps center to average of corners.
        PointF warpedCenter = PathGeometryHelper.WarpPoint(new PointF(5f, 5f), src, quad, WarpMode.Bilinear);
        Assert.Equal(12.5f, warpedCenter.X, 2);
        Assert.Equal(12.5f, warpedCenter.Y, 2);

        // 3-point parallelogram warp.
        PointF[] para = [new PointF(10f, 10f), new PointF(20f, 10f), new PointF(10f, 20f)];
        PointF warpedPara = PathGeometryHelper.WarpPoint(new PointF(10f, 10f), src, para, WarpMode.Perspective);
        Assert.Equal(20f, warpedPara.X, 2);
        Assert.Equal(20f, warpedPara.Y, 2);

        // Degenerate quad falls back to bilinear without NaN.
        PointF[] degenerate = [new PointF(0f, 0f), new PointF(10f, 0f), new PointF(10f, 0f), new PointF(10f, 0f)];
        PointF warpedDeg = PathGeometryHelper.WarpPoint(new PointF(5f, 5f), src, degenerate, WarpMode.Perspective);
        Assert.False(float.IsNaN(warpedDeg.X));
        Assert.False(float.IsNaN(warpedDeg.Y));
    }
}
