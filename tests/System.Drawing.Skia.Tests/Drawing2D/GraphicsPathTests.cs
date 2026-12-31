using System.Drawing.Drawing2D;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Drawing2D;

public sealed class GraphicsPathTests
{
    [Fact]
    public void Constructors_InitializeExpectedPointsTypesAndFillMode()
    {
        using var defaultPath = new GraphicsPath();
        Assert.Equal(FillMode.Alternate, defaultPath.FillMode);
        Assert.Equal(0, defaultPath.PointCount);
        Assert.Empty(defaultPath.PathPoints);
        Assert.Empty(defaultPath.PathTypes);

        using var windingPath = new GraphicsPath(FillMode.Winding);
        Assert.Equal(FillMode.Winding, windingPath.FillMode);

        PointF[] ptsF = [new PointF(0f, 0f), new PointF(10f, 0f), new PointF(10f, 10f)];
        byte[] types = [(byte)PathPointType.Start, (byte)PathPointType.Line, (byte)(PathPointType.Line | PathPointType.CloseSubpath)];

        using var fromPtsF = new GraphicsPath(ptsF, types);
        Assert.Equal(3, fromPtsF.PointCount);
        Assert.Equal(FillMode.Alternate, fromPtsF.FillMode);

        using var fromPtsFWinding = new GraphicsPath(ptsF, types, FillMode.Winding);
        Assert.Equal(FillMode.Winding, fromPtsFWinding.FillMode);

        using var fromSpanF = new GraphicsPath(ptsF.AsSpan(), types.AsSpan(), FillMode.Winding);
        Assert.Equal(3, fromSpanF.PointCount);

        Point[] ptsI = [new Point(0, 0), new Point(5, 0), new Point(5, 5)];
        using var fromPtsI = new GraphicsPath(ptsI, types);
        Assert.Equal(3, fromPtsI.PointCount);

        using var fromPtsIWinding = new GraphicsPath(ptsI, types, FillMode.Winding);
        Assert.Equal(FillMode.Winding, fromPtsIWinding.FillMode);

        using var fromSpanI = new GraphicsPath(ptsI.AsSpan(), types.AsSpan(), FillMode.Alternate);
        Assert.Equal(3, fromSpanI.PointCount);

        Assert.Throws<ArgumentNullException>(() => new GraphicsPath((PointF[])null!, types));
        Assert.Throws<ArgumentNullException>(() => new GraphicsPath(ptsF, null!));
        Assert.Throws<ArgumentNullException>(() => new GraphicsPath((Point[])null!, types));
        Assert.Throws<ArgumentNullException>(() => new GraphicsPath(ptsI, null!));
        Assert.Throws<ArgumentException>(() => new GraphicsPath(ptsF, [0]));
    }

    [Fact]
    public void FillModePathDataCloneResetAndSpanGetters_WorkCorrectly()
    {
        using var path = new GraphicsPath();
        path.AddRectangle(new RectangleF(1f, 2f, 10f, 20f));

        // Populate cache then change FillMode to exercise cached SKPath FillType update.
        SKPath sk = path.GetSKPath();
        Assert.Equal(SKPathFillType.EvenOdd, sk.FillType);
        path.FillMode = FillMode.Winding;
        Assert.Equal(SKPathFillType.Winding, sk.FillType);

        PathData data = path.PathData;
        Assert.NotNull(data.Points);
        Assert.NotNull(data.Types);
        Assert.Equal(4, data.Points.Length);
        Assert.Equal(4, data.Types.Length);

        var spanPts = new PointF[2];
        var spanTypes = new byte[2];
        Assert.Equal(2, path.GetPathPoints(spanPts));
        Assert.Equal(2, path.GetPathTypes(spanTypes));
        Assert.Equal(new PointF(1f, 2f), spanPts[0]);

        using var clone = (GraphicsPath)path.Clone();
        Assert.NotSame(path, clone);
        Assert.Equal(path.FillMode, clone.FillMode);
        Assert.Equal(path.PointCount, clone.PointCount);

        path.Reset();
        Assert.Equal(0, path.PointCount);
        Assert.Equal(FillMode.Alternate, path.FillMode);
        Assert.Equal(4, clone.PointCount);
    }

    [Fact]
    public void FigureControlMarkersReverseAndGetLastPoint_WorkCorrectly()
    {
        using var path = new GraphicsPath();
        Assert.Throws<ArgumentException>(() => path.GetLastPoint());

        path.AddLine(0f, 0f, 10f, 0f);
        path.SetMarkers();
        Assert.NotEqual(0, path.PathTypes[^1] & (byte)PathPointType.PathMarker);

        path.ClearMarkers();
        Assert.Equal(0, path.PathTypes[^1] & (byte)PathPointType.PathMarker);

        path.CloseFigure();
        Assert.NotEqual(0, path.PathTypes[^1] & (byte)PathPointType.CloseSubpath);

        path.StartFigure();
        path.AddLine(20f, 20f, 30f, 20f);
        Assert.Equal(new PointF(30f, 20f), path.GetLastPoint());

        path.CloseAllFigures();
        Assert.NotEqual(0, path.PathTypes[^1] & (byte)PathPointType.CloseSubpath);

        path.Reverse();
        Assert.Equal(new PointF(0f, 0f), path.GetLastPoint());

        // Reverse on empty or single-point path is safe.
        using var empty = new GraphicsPath();
        empty.Reverse();
        Assert.Equal(0, empty.PointCount);
    }

    [Fact]
    public void AddLineAddLinesAddArcAddBezierAddBeziers_AllOverloads()
    {
        using var path = new GraphicsPath();
        path.AddLine(new PointF(0f, 0f), new PointF(10f, 0f));
        path.AddLine(new Point(10, 0), new Point(10, 10));
        path.AddLine(10, 10, 0, 10);
        path.AddLines([new PointF(0f, 10f), new PointF(0f, 20f)]);
        path.AddLines([new Point(0, 20), new Point(10, 20)]);

        path.AddArc(new RectangleF(0f, 0f, 20f, 20f), 0f, 90f);
        path.AddArc(new Rectangle(0, 0, 20, 20), 90f, 90f);
        path.AddArc(0, 0, 20, 20, 180f, 90f);

        path.AddBezier(new PointF(0f, 0f), new PointF(5f, 0f), new PointF(5f, 10f), new PointF(10f, 10f));
        path.AddBezier(new Point(10, 10), new Point(15, 10), new Point(15, 20), new Point(20, 20));
        path.AddBezier(20, 20, 25, 20, 25, 30, 30, 30);

        path.AddBeziers([new PointF(0f, 0f), new PointF(1f, 2f), new PointF(3f, 4f), new PointF(5f, 6f)]);
        path.AddBeziers([new Point(5, 6), new Point(6, 7), new Point(8, 9), new Point(10, 11)]);

        Assert.True(path.PointCount > 15);

        Assert.Throws<ArgumentNullException>(() => path.AddLines((PointF[])null!));
        Assert.Throws<ArgumentNullException>(() => path.AddLines((Point[])null!));
        Assert.Throws<ArgumentException>(() => path.AddLines(ReadOnlySpan<PointF>.Empty));
        Assert.Throws<ArgumentNullException>(() => path.AddBeziers((PointF[])null!));
        Assert.Throws<ArgumentNullException>(() => path.AddBeziers((Point[])null!));
        Assert.Throws<ArgumentException>(() => path.AddBeziers([new PointF(0f, 0f), new PointF(1f, 1f)]));
    }

    [Fact]
    public void AddCurveAndAddClosedCurve_AllOverloads()
    {
        PointF[] ptsF = [new PointF(0f, 0f), new PointF(10f, 10f), new PointF(20f, 0f), new PointF(30f, 10f)];
        Point[] ptsI = [new Point(0, 0), new Point(10, 10), new Point(20, 0), new Point(30, 10)];

        using var path = new GraphicsPath();
        path.AddCurve(ptsF);
        path.AddCurve(ptsF, 0.5f);
        path.AddCurve(ptsF, 1, 2, 0.5f);
        path.AddCurve(ptsF.AsSpan());
        path.AddCurve(ptsF.AsSpan(), 0.3f);
        path.AddCurve(ptsI);
        path.AddCurve(ptsI, 0.5f);
        path.AddCurve(ptsI, 0, 2, 0.5f);
        path.AddCurve(ptsI.AsSpan());
        path.AddCurve(ptsI.AsSpan(), 0.5f);

        path.AddClosedCurve(ptsF);
        path.AddClosedCurve(ptsF, 0.5f);
        path.AddClosedCurve(ptsF.AsSpan());
        path.AddClosedCurve(ptsF.AsSpan(), 0.5f);
        path.AddClosedCurve(ptsI);
        path.AddClosedCurve(ptsI, 0.5f);
        path.AddClosedCurve(ptsI.AsSpan());
        path.AddClosedCurve(ptsI.AsSpan(), 0.5f);

        Assert.True(path.PointCount > 30);

        Assert.Throws<ArgumentNullException>(() => path.AddCurve((PointF[])null!));
        Assert.Throws<ArgumentNullException>(() => path.AddCurve((Point[])null!));
        Assert.Throws<ArgumentException>(() => path.AddCurve([new PointF(0f, 0f)]));
        Assert.Throws<ArgumentNullException>(() => path.AddClosedCurve((PointF[])null!));
        Assert.Throws<ArgumentNullException>(() => path.AddClosedCurve((Point[])null!));
        Assert.Throws<ArgumentException>(() => path.AddClosedCurve([new PointF(0f, 0f), new PointF(1f, 1f)]));
    }

    [Fact]
    public void AddShapesAddPathAndAddString_AllOverloads()
    {
        using var path = new GraphicsPath();
        path.AddRectangle(new RectangleF(0f, 0f, 10f, 10f));
        path.AddRectangle(new RectangleF(0f, 0f, 0f, 10f)); // Zero-width ignored.
        path.AddRectangle(new Rectangle(10, 0, 10, 10));
        path.AddRectangles([new RectangleF(0f, 10f, 5f, 5f)]);
        path.AddRectangles([new Rectangle(5, 10, 5, 5)]);
        path.AddRoundedRectangle(new Rectangle(0, 20, 20, 10), new Size(3, 3));
        path.AddRoundedRectangle(new RectangleF(20f, 20f, 20f, 10f), new SizeF(4f, 4f));
        path.AddEllipse(new RectangleF(0f, 0f, 20f, 10f));
        path.AddEllipse(0f, 0f, 10f, 10f);
        path.AddEllipse(new Rectangle(0, 0, 10, 10));
        path.AddEllipse(0, 0, 10, 10);
        path.AddPie(new Rectangle(0, 0, 20, 20), 0f, 90f);
        path.AddPie(0f, 0f, 20f, 20f, 90f, 90f);
        path.AddPie(0, 0, 20, 20, 180f, 90f);
        path.AddPolygon([new PointF(0f, 0f), new PointF(10f, 0f), new PointF(5f, 10f)]);
        path.AddPolygon([new Point(0, 0), new Point(10, 0), new Point(5, 10)]);

        using var other = new GraphicsPath();
        other.AddLine(50f, 50f, 60f, 60f);
        path.AddPath(other, connect: false);

        using var linePath = new GraphicsPath();
        linePath.AddLine(0f, 0f, 10f, 0f);
        linePath.AddPath(other, connect: true);
        Assert.Equal((byte)PathPointType.Line, linePath.PathTypes[2]);

        using var emptyOther = new GraphicsPath();
        linePath.AddPath(emptyOther, connect: true);

        using var strPath = new GraphicsPath();
        using var family = FontFamily.GenericSansSerif;
        strPath.AddString("A", family, (int)FontStyle.Regular, 12f, new PointF(0f, 0f), null);
        strPath.AddString("B", family, (int)FontStyle.Bold, 12f, new Point(10, 0), null);
        strPath.AddString("C", family, (int)FontStyle.Regular, 12f, new Rectangle(0, 20, 50, 20), null);
        strPath.AddString(string.Empty, family, (int)FontStyle.Regular, 12f, new PointF(0f, 0f), null);
        Assert.True(strPath.PointCount > 0);

        Assert.Throws<ArgumentNullException>(() => path.AddRectangles((RectangleF[])null!));
        Assert.Throws<ArgumentNullException>(() => path.AddRectangles((Rectangle[])null!));
        Assert.Throws<ArgumentNullException>(() => path.AddPolygon((PointF[])null!));
        Assert.Throws<ArgumentNullException>(() => path.AddPolygon((Point[])null!));
        Assert.Throws<ArgumentException>(() => path.AddPolygon([new PointF(0f, 0f), new PointF(1f, 1f)]));
        Assert.Throws<ArgumentNullException>(() => path.AddPath(null!, false));
        Assert.Throws<ArgumentNullException>(() => strPath.AddString(null!, family, 0, 12f, PointF.Empty, null));
        Assert.Throws<ArgumentNullException>(() => strPath.AddString("X", null!, 0, 12f, PointF.Empty, null));
    }

    [Fact]
    public void IsVisibleAndIsOutlineVisible_AllOverloads()
    {
        using var bmp = new Bitmap(64, 64);
        using Graphics g = Graphics.FromImage(bmp);
        using var path = new GraphicsPath();
        path.AddRectangle(new RectangleF(10f, 10f, 20f, 20f));

        Assert.True(path.IsVisible(15f, 15f));
        Assert.False(path.IsVisible(5f, 5f));
        Assert.True(path.IsVisible(new PointF(15f, 15f)));
        Assert.True(path.IsVisible(15f, 15f, g));
        Assert.True(path.IsVisible(new PointF(15f, 15f), g));
        Assert.True(path.IsVisible(15, 15));
        Assert.True(path.IsVisible(new Point(15, 15)));
        Assert.True(path.IsVisible(15, 15, g));
        Assert.True(path.IsVisible(new Point(15, 15), g));

        using var pen = new Pen(Color.Black, 4f);
        Assert.True(path.IsOutlineVisible(10f, 15f, pen));
        Assert.False(path.IsOutlineVisible(20f, 20f, pen));
        Assert.True(path.IsOutlineVisible(new PointF(10f, 15f), pen));
        Assert.True(path.IsOutlineVisible(10f, 15f, pen, g));
        Assert.True(path.IsOutlineVisible(new PointF(10f, 15f), pen, g));
        Assert.True(path.IsOutlineVisible(10, 15, pen));
        Assert.True(path.IsOutlineVisible(new Point(10, 15), pen));
        Assert.True(path.IsOutlineVisible(10, 15, pen, g));
        Assert.True(path.IsOutlineVisible(new Point(10, 15), pen, g));

        Assert.Throws<ArgumentNullException>(() => path.IsOutlineVisible(10f, 15f, null!));
    }

    [Fact]
    public void TransformGetBoundsFlattenWidenAndWarp_WorkCorrectly()
    {
        using var empty = new GraphicsPath();
        Assert.Equal(RectangleF.Empty, empty.GetBounds());

        using var path = new GraphicsPath();
        path.AddRectangle(new RectangleF(0f, 0f, 20f, 10f));
        Assert.Equal(new RectangleF(0f, 0f, 20f, 10f), path.GetBounds());

        using var scale = new Matrix();
        scale.Scale(2f, 3f);
        Assert.Equal(new RectangleF(0f, 0f, 40f, 30f), path.GetBounds(scale));

        using var pen = new Pen(Color.Black, 4f);
        RectangleF penBounds = path.GetBounds(null, pen);
        Assert.True(penBounds.Width >= 23f);
        Assert.True(penBounds.Height >= 13f);

        path.Transform(scale);
        Assert.Equal(new RectangleF(0f, 0f, 40f, 30f), path.GetBounds());

        // Empty transform is no-op.
        empty.Transform(scale);
        Assert.Equal(0, empty.PointCount);

        // Flatten converts Bezier curves to lines.
        using var bezierBoundsPath = new GraphicsPath();
        bezierBoundsPath.AddBezier(10f, 120f, 68f, 20f, 128f, 20f, 188f, 120f);
        Assert.Equal(new RectangleF(10f, 20f, 178f, 100f), bezierBoundsPath.GetBounds());
        Assert.Equal(new RectangleF(20f, 60f, 356f, 300f), bezierBoundsPath.GetBounds(scale));

        using var ellipse = new GraphicsPath();
        ellipse.AddEllipse(0f, 0f, 40f, 40f);
        ellipse.Flatten();
        Assert.DoesNotContain(ellipse.PathTypes, t => (t & (byte)PathPointType.PathTypeMask) == (byte)PathPointType.Bezier);

        using var ellipse2 = new GraphicsPath();
        ellipse2.AddEllipse(0f, 0f, 20f, 20f);
        ellipse2.Flatten(scale);
        Assert.True(ellipse2.GetBounds().Width > 35f);

        // Widen replaces path with stroked outline.
        using var line = new GraphicsPath();
        line.AddLine(0f, 10f, 20f, 10f);
        line.Widen(pen);
        Assert.True(line.GetBounds().Height >= 3.5f);

        using var line2 = new GraphicsPath();
        line2.AddLine(0f, 0f, 10f, 0f);
        line2.Widen(pen, scale);
        Assert.True(line2.GetBounds().Width >= 19f);

        // Warp (3-point parallelogram and 4-point perspective & bilinear).
        using var warpPath = new GraphicsPath();
        warpPath.AddRectangle(new RectangleF(0f, 0f, 10f, 10f));
        PointF[] dest3 = [new PointF(10f, 10f), new PointF(30f, 10f), new PointF(10f, 30f)];
        warpPath.Warp(dest3, new RectangleF(0f, 0f, 10f, 10f));
        Assert.Equal(new RectangleF(10f, 10f, 20f, 20f), warpPath.GetBounds());

        PointF[] dest4 = [new PointF(0f, 0f), new PointF(20f, 0f), new PointF(0f, 20f), new PointF(20f, 20f)];
        warpPath.Warp(dest4, new RectangleF(10f, 10f, 20f, 20f), null, WarpMode.Bilinear);
        Assert.Equal(new RectangleF(0f, 0f, 20f, 20f), warpPath.GetBounds());

        using var shift = new Matrix();
        shift.Translate(5f, 5f);
        warpPath.Warp(dest4, new RectangleF(5f, 5f, 20f, 20f), shift);
        Assert.Equal(new RectangleF(0f, 0f, 20f, 20f), warpPath.GetBounds());

        Assert.Throws<ArgumentNullException>(() => path.Transform(null!));
        Assert.Throws<ArgumentNullException>(() => path.Widen(null!));
        Assert.Throws<ArgumentNullException>(() => path.Warp(null!, new RectangleF(0f, 0f, 10f, 10f)));
        Assert.Throws<ArgumentException>(() => path.Warp([new PointF(0f, 0f)], new RectangleF(0f, 0f, 10f, 10f)));
    }

    [Fact]
    public void ToSKPathAndDisposedPath_BehaveCorrectly()
    {
        using var path = new GraphicsPath();
        path.AddRectangle(new RectangleF(0f, 0f, 10f, 10f));
        using SKPath copy1 = path.ToSKPath();
        Assert.False(copy1.IsEmpty);

        // Populate cache then call ToSKPath again.
        _ = path.GetSKPath();
        using SKPath copy2 = path.ToSKPath();
        Assert.False(copy2.IsEmpty);

        path.Dispose();
        Assert.Throws<ObjectDisposedException>(() => _ = path.PointCount);
        Assert.Throws<ObjectDisposedException>(() => path.AddLine(0f, 0f, 1f, 1f));
        Assert.Throws<ObjectDisposedException>(() => path.GetBounds());
    }
}
