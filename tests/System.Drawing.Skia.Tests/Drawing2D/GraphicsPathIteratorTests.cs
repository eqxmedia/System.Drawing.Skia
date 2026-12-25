using System.Drawing;
using System.Drawing.Drawing2D;
using Xunit;

namespace System.Drawing.Skia.Tests.Drawing2D;

public sealed class GraphicsPathIteratorTests
{
    [Fact]
    public void Constructor_HandlesNullAndEmptyPath()
    {
        using var nullIter = new GraphicsPathIterator(null);
        Assert.Equal(0, nullIter.Count);
        Assert.Equal(0, nullIter.SubpathCount);
        Assert.False(nullIter.HasCurve());
        Assert.Equal(0, nullIter.NextSubpath(out int s, out int e, out bool closed));
        Assert.Equal(0, s);
        Assert.Equal(0, e);
        Assert.False(closed);
        Assert.Equal(0, nullIter.NextPathType(out byte pt, out _, out _));
        Assert.Equal(0, pt);
        Assert.Equal(0, nullIter.NextMarker(out _, out _));

        using var emptyPath = new GraphicsPath();
        using var emptyIter = new GraphicsPathIterator(emptyPath);
        Assert.Equal(0, emptyIter.Count);
        Assert.Equal(0, emptyIter.SubpathCount);
    }

    [Fact]
    public void SubpathIterationAndRewind_IteratesAllSubpaths()
    {
        using var path = new GraphicsPath();
        path.AddRectangle(new RectangleF(0f, 0f, 10f, 10f));
        path.StartFigure();
        path.AddLine(20f, 20f, 30f, 30f);

        using var iter = new GraphicsPathIterator(path);
        Assert.Equal(6, iter.Count);
        Assert.Equal(2, iter.SubpathCount);
        Assert.False(iter.HasCurve());

        int count1 = iter.NextSubpath(out int start1, out int end1, out bool closed1);
        Assert.Equal(4, count1);
        Assert.Equal(0, start1);
        Assert.Equal(3, end1);
        Assert.True(closed1);

        int count2 = iter.NextSubpath(out int start2, out int end2, out bool closed2);
        Assert.Equal(2, count2);
        Assert.Equal(4, start2);
        Assert.Equal(5, end2);
        Assert.False(closed2);

        Assert.Equal(0, iter.NextSubpath(out _, out _, out _));

        // Rewind and iterate into GraphicsPath overload.
        iter.Rewind();
        using var target = new GraphicsPath();
        int copied1 = iter.NextSubpath(target, out bool targetClosed1);
        Assert.Equal(4, copied1);
        Assert.True(targetClosed1);
        Assert.Equal(4, target.PointCount);

        int copied2 = iter.NextSubpath(target, out bool targetClosed2);
        Assert.Equal(2, copied2);
        Assert.False(targetClosed2);
        Assert.Equal(2, target.PointCount);

        int copied3 = iter.NextSubpath(target, out _);
        Assert.Equal(0, copied3);
        Assert.Equal(0, target.PointCount);

        Assert.Throws<ArgumentNullException>(() => iter.NextSubpath(null!, out _));
    }

    [Fact]
    public void NextPathTypeAndHasCurve_DetectLinesAndBeziers()
    {
        using var path = new GraphicsPath();
        path.AddLine(0f, 0f, 10f, 0f);
        path.AddBezier(10f, 0f, 15f, 5f, 15f, 15f, 10f, 20f);

        using var iter = new GraphicsPathIterator(path);
        Assert.True(iter.HasCurve());

        int lineCount = iter.NextPathType(out byte lineType, out int lineStart, out int lineEnd);
        Assert.Equal((byte)PathPointType.Line, lineType);
        Assert.Equal(0, lineStart);
        Assert.Equal(1, lineEnd);
        Assert.Equal(2, lineCount);

        int bezierCount = iter.NextPathType(out byte bezierType, out int bezierStart, out int bezierEnd);
        Assert.Equal((byte)PathPointType.Bezier, bezierType);
        Assert.Equal(2, bezierStart);
        Assert.Equal(4, bezierEnd);
        Assert.Equal(3, bezierCount);

        Assert.Equal(0, iter.NextPathType(out _, out _, out _));
    }

    [Fact]
    public void NextMarker_SplitsPathAtMarkers()
    {
        using var path = new GraphicsPath();
        path.AddLine(0f, 0f, 10f, 0f);
        path.SetMarkers();
        path.AddLine(10f, 0f, 20f, 10f);

        using var iter = new GraphicsPathIterator(path);
        int m1 = iter.NextMarker(out int s1, out int e1);
        Assert.Equal(2, m1);
        Assert.Equal(0, s1);
        Assert.Equal(1, e1);

        int m2 = iter.NextMarker(out int s2, out int e2);
        Assert.Equal(1, m2);
        Assert.Equal(2, s2);
        Assert.Equal(2, e2);

        Assert.Equal(0, iter.NextMarker(out _, out _));

        iter.Rewind();
        using var target = new GraphicsPath();
        int copied = iter.NextMarker(target);
        Assert.Equal(2, copied);
        Assert.Equal(2, target.PointCount);

        Assert.Throws<ArgumentNullException>(() => iter.NextMarker(null!));
    }

    [Fact]
    public void EnumerateAndCopyData_ArrayAndSpanOverloads()
    {
        using var path = new GraphicsPath();
        path.AddRectangle(new RectangleF(1f, 2f, 10f, 20f));

        using var iter = new GraphicsPathIterator(path);

        var pts = new PointF[4];
        var types = new byte[4];
        int enumCount = iter.Enumerate(ref pts, ref types);
        Assert.Equal(4, enumCount);
        Assert.Equal(new PointF(1f, 2f), pts[0]);

        var smallPts = new PointF[2];
        var smallTypes = new byte[2];
        Assert.Equal(2, iter.Enumerate(smallPts.AsSpan(), smallTypes.AsSpan()));

        var copyPts = new PointF[2];
        var copyTypes = new byte[2];
        int copied = iter.CopyData(ref copyPts, ref copyTypes, 1, 2);
        Assert.Equal(2, copied);
        Assert.Equal(new PointF(11f, 2f), copyPts[0]);
        Assert.Equal(new PointF(11f, 22f), copyPts[1]);

        // Out-of-range indices return 0.
        Assert.Equal(0, iter.CopyData(copyPts.AsSpan(), copyTypes.AsSpan(), -1, 2));
        Assert.Equal(0, iter.CopyData(copyPts.AsSpan(), copyTypes.AsSpan(), 3, 1));
        Assert.Equal(0, iter.CopyData(copyPts.AsSpan(), copyTypes.AsSpan(), 0, 10));

        PointF[]? nullPts = null;
        byte[]? nullTypes = null;
        Assert.Throws<ArgumentNullException>(() => iter.Enumerate(ref nullPts!, ref types));
        Assert.Throws<ArgumentNullException>(() => iter.Enumerate(ref pts, ref nullTypes!));
        Assert.Throws<ArgumentNullException>(() => iter.CopyData(ref nullPts!, ref types, 0, 1));
        Assert.Throws<ArgumentNullException>(() => iter.CopyData(ref pts, ref nullTypes!, 0, 1));
    }

    [Fact]
    public void DisposedIterator_ThrowsObjectDisposedException()
    {
        using var path = new GraphicsPath();
        path.AddLine(0f, 0f, 10f, 10f);
        var iter = new GraphicsPathIterator(path);
        iter.Dispose();

        Assert.Throws<ObjectDisposedException>(() => _ = iter.Count);
        Assert.Throws<ObjectDisposedException>(() => _ = iter.SubpathCount);
        Assert.Throws<ObjectDisposedException>(() => iter.NextSubpath(out _, out _, out _));
        Assert.Throws<ObjectDisposedException>(() => iter.NextPathType(out _, out _, out _));
        Assert.Throws<ObjectDisposedException>(() => iter.NextMarker(out _, out _));
        Assert.Throws<ObjectDisposedException>(() => iter.HasCurve());
        Assert.Throws<ObjectDisposedException>(() => iter.Rewind());
    }
}
