using System.Drawing;
using System.Drawing.Drawing2D;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests;

public sealed class RegionTests
{
    [Fact]
    public void Constructors_InitializeExpectedStates()
    {
        using var bmp = new Bitmap(64, 64);
        using Graphics g = Graphics.FromImage(bmp);

        using var infinite = new Region();
        Assert.True(infinite.IsInfinite(g));
        Assert.False(infinite.IsEmpty(g));
        Assert.True(infinite.IsInfiniteRegion);
        Assert.False(infinite.IsEmptyRegion);
        Assert.Null(infinite.InternalPath);

        using var rectF = new Region(new RectangleF(10f, 20f, 30f, 40f));
        Assert.False(rectF.IsInfinite(g));
        Assert.False(rectF.IsEmpty(g));
        Assert.Equal(new RectangleF(10f, 20f, 30f, 40f), rectF.GetBounds(g));

        using var rectEmpty = new Region(new RectangleF(10f, 20f, 0f, 40f));
        Assert.True(rectEmpty.IsEmpty(g));
        Assert.Equal(RectangleF.Empty, rectEmpty.GetBounds(g));

        using var rectInt = new Region(new Rectangle(5, 6, 15, 25));
        Assert.Equal(new RectangleF(5f, 6f, 15f, 25f), rectInt.GetBounds(g));

        using var path = new GraphicsPath();
        path.AddRectangle(new RectangleF(1f, 2f, 10f, 12f));
        using var fromPath = new Region(path);
        Assert.Equal(new RectangleF(1f, 2f, 10f, 12f), fromPath.GetBounds(g));

        using var emptyPath = new GraphicsPath();
        using var fromEmptyPath = new Region(emptyPath);
        Assert.True(fromEmptyPath.IsEmpty(g));

        Assert.Throws<ArgumentNullException>(() => new Region((GraphicsPath)null!));
        Assert.Throws<ArgumentNullException>(() => new Region((RegionData)null!));
    }

    [Fact]
    public void FromSKPath_HandlesNullEmptyAndOwnership()
    {
        using var fromNull = Region.FromSKPath(null, takeOwnership: false);
        Assert.True(fromNull.IsEmptyRegion);

        using var empty = new SKPath();
        using var fromEmptyOwned = Region.FromSKPath(empty, takeOwnership: true);
        Assert.True(fromEmptyOwned.IsEmptyRegion);

        using var skRect = new SKPath();
        skRect.AddRect(new SKRect(0f, 0f, 10f, 10f));
        using var borrowed = Region.FromSKPath(skRect, takeOwnership: false);
        Assert.False(borrowed.IsEmptyRegion);
        Assert.NotSame(skRect, borrowed.InternalPath);

        var ownedPath = new SKPath();
        ownedPath.AddRect(new SKRect(2f, 3f, 12f, 13f));
        using var owned = Region.FromSKPath(ownedPath, takeOwnership: true);
        Assert.Same(ownedPath, owned.InternalPath);
    }

    [Fact]
    public void CloneMakeInfiniteMakeEmpty_WorkAsExpected()
    {
        using var bmp = new Bitmap(32, 32);
        using Graphics g = Graphics.FromImage(bmp);

        using var inf = new Region();
        using Region infClone = inf.Clone();
        Assert.True(infClone.IsInfinite(g));

        using var finite = new Region(new RectangleF(0f, 0f, 10f, 10f));
        using Region finiteClone = finite.Clone();
        Assert.True(finite.Equals(finiteClone, g));

        finite.MakeEmpty();
        Assert.True(finite.IsEmpty(g));
        Assert.False(finiteClone.IsEmpty(g));

        using Region emptyClone = finite.Clone();
        Assert.True(emptyClone.IsEmpty(g));

        finite.MakeInfinite();
        Assert.True(finite.IsInfinite(g));
    }

    [Fact]
    public void Intersect_AllOverloadsAndEdgeCases()
    {
        using var bmp = new Bitmap(64, 64);
        using Graphics g = Graphics.FromImage(bmp);

        using var r = new Region();
        r.Intersect(new RectangleF(0f, 0f, 20f, 20f));
        Assert.Equal(new RectangleF(0f, 0f, 20f, 20f), r.GetBounds(g));

        r.Intersect(new Rectangle(10, 10, 20, 20));
        Assert.Equal(new RectangleF(10f, 10f, 10f, 10f), r.GetBounds(g));

        using var path = new GraphicsPath();
        path.AddRectangle(new RectangleF(12f, 12f, 6f, 6f));
        r.Intersect(path);
        Assert.Equal(new RectangleF(12f, 12f, 6f, 6f), r.GetBounds(g));

        using var inf = new Region();
        r.Intersect(inf);
        Assert.Equal(new RectangleF(12f, 12f, 6f, 6f), r.GetBounds(g));

        using var other = new Region(new RectangleF(14f, 14f, 10f, 10f));
        r.Intersect(other);
        Assert.Equal(new RectangleF(14f, 14f, 4f, 4f), r.GetBounds(g));

        using var emptyRegion = new Region(RectangleF.Empty);
        r.Intersect(emptyRegion);
        Assert.True(r.IsEmpty(g));

        // Intersecting empty with finite stays empty.
        r.Intersect(new RectangleF(0f, 0f, 10f, 10f));
        Assert.True(r.IsEmpty(g));

        // Intersecting with empty path or zero-width rect makes empty.
        using var r2 = new Region(new RectangleF(0f, 0f, 10f, 10f));
        using var emptyPath = new GraphicsPath();
        r2.Intersect(emptyPath);
        Assert.True(r2.IsEmpty(g));

        using var r3 = new Region(new RectangleF(0f, 0f, 10f, 10f));
        r3.Intersect(new RectangleF(0f, 0f, 0f, 10f));
        Assert.True(r3.IsEmpty(g));

        Assert.Throws<ArgumentNullException>(() => r3.Intersect((GraphicsPath)null!));
        Assert.Throws<ArgumentNullException>(() => r3.Intersect((Region)null!));
    }

    [Fact]
    public void Union_AllOverloadsAndEdgeCases()
    {
        using var bmp = new Bitmap(64, 64);
        using Graphics g = Graphics.FromImage(bmp);

        using var r = new Region(RectangleF.Empty);
        r.Union(new RectangleF(0f, 0f, 10f, 10f));
        Assert.Equal(new RectangleF(0f, 0f, 10f, 10f), r.GetBounds(g));

        r.Union(new Rectangle(10, 0, 10, 10));
        Assert.Equal(new RectangleF(0f, 0f, 20f, 10f), r.GetBounds(g));

        using var path = new GraphicsPath();
        path.AddRectangle(new RectangleF(0f, 10f, 20f, 10f));
        r.Union(path);
        Assert.Equal(new RectangleF(0f, 0f, 20f, 20f), r.GetBounds(g));

        using var emptyPath = new GraphicsPath();
        r.Union(emptyPath);
        Assert.Equal(new RectangleF(0f, 0f, 20f, 20f), r.GetBounds(g));

        using var other = new Region(new RectangleF(20f, 0f, 5f, 20f));
        r.Union(other);
        Assert.Equal(new RectangleF(0f, 0f, 25f, 20f), r.GetBounds(g));

        using var emptyRegion = new Region(RectangleF.Empty);
        r.Union(emptyRegion);
        Assert.Equal(new RectangleF(0f, 0f, 25f, 20f), r.GetBounds(g));

        using var inf = new Region();
        r.Union(inf);
        Assert.True(r.IsInfinite(g));

        // Union on infinite stays infinite.
        r.Union(new RectangleF(0f, 0f, 5f, 5f));
        r.Union(path);
        r.Union(other);
        Assert.True(r.IsInfinite(g));

        Assert.Throws<ArgumentNullException>(() => r.Union((GraphicsPath)null!));
        Assert.Throws<ArgumentNullException>(() => r.Union((Region)null!));
    }

    [Fact]
    public void Xor_AllOverloadsAndEdgeCases()
    {
        using var bmp = new Bitmap(64, 64);
        using Graphics g = Graphics.FromImage(bmp);

        using var r = new Region(RectangleF.Empty);
        r.Xor(new RectangleF(0f, 0f, 10f, 10f));
        Assert.True(r.IsVisible(5f, 5f));

        // Xor with identical rectangle empties the region.
        r.Xor(new Rectangle(0, 0, 10, 10));
        Assert.True(r.IsEmpty(g));

        // Xor with zero-size rect or empty path or empty region is no-op.
        r.Xor(new RectangleF(0f, 0f, 0f, 10f));
        using var emptyPath = new GraphicsPath();
        r.Xor(emptyPath);
        using var emptyRegion = new Region(RectangleF.Empty);
        r.Xor(emptyRegion);
        Assert.True(r.IsEmpty(g));

        // Xor with GraphicsPath and Region.
        using var path = new GraphicsPath();
        path.AddRectangle(new RectangleF(0f, 0f, 20f, 20f));
        r.Xor(path);
        using var inner = new Region(new RectangleF(5f, 5f, 10f, 10f));
        r.Xor(inner);
        Assert.True(r.IsVisible(2f, 2f));
        Assert.False(r.IsVisible(10f, 10f));

        // Infinite Xor Infinite -> Empty.
        using var inf1 = new Region();
        using var inf2 = new Region();
        inf1.Xor(inf2);
        Assert.True(inf1.IsEmpty(g));

        // Empty Xor Infinite -> Infinite.
        inf1.Xor(inf2);
        Assert.True(inf1.IsInfinite(g));

        // Infinite Xor finite -> hole in materialized infinite region.
        inf1.Xor(new RectangleF(10f, 10f, 10f, 10f));
        Assert.False(inf1.IsInfinite(g));
        Assert.False(inf1.IsVisible(15f, 15f));
        Assert.True(inf1.IsVisible(0f, 0f));

        // Finite Xor Infinite -> complement inside materialized infinite region.
        using var fin = new Region(new RectangleF(10f, 10f, 10f, 10f));
        fin.Xor(inf2);
        Assert.False(fin.IsVisible(15f, 15f));
        Assert.True(fin.IsVisible(0f, 0f));

        Assert.Throws<ArgumentNullException>(() => r.Xor((GraphicsPath)null!));
        Assert.Throws<ArgumentNullException>(() => r.Xor((Region)null!));
    }

    [Fact]
    public void Exclude_AllOverloadsAndEdgeCases()
    {
        using var bmp = new Bitmap(64, 64);
        using Graphics g = Graphics.FromImage(bmp);

        using var r = new Region(new RectangleF(0f, 0f, 20f, 20f));
        r.Exclude(new RectangleF(0f, 0f, 10f, 20f));
        Assert.Equal(new RectangleF(10f, 0f, 10f, 20f), r.GetBounds(g));

        r.Exclude(new Rectangle(10, 0, 10, 10));
        Assert.Equal(new RectangleF(10f, 10f, 10f, 10f), r.GetBounds(g));

        using var path = new GraphicsPath();
        path.AddRectangle(new RectangleF(10f, 10f, 5f, 10f));
        r.Exclude(path);
        Assert.Equal(new RectangleF(15f, 10f, 5f, 10f), r.GetBounds(g));

        using var emptyRegion = new Region(RectangleF.Empty);
        r.Exclude(emptyRegion);
        Assert.Equal(new RectangleF(15f, 10f, 5f, 10f), r.GetBounds(g));

        using var other = new Region(new RectangleF(15f, 10f, 5f, 10f));
        r.Exclude(other);
        Assert.True(r.IsEmpty(g));

        // Exclude on empty stays empty.
        r.Exclude(new RectangleF(0f, 0f, 5f, 5f));
        Assert.True(r.IsEmpty(g));

        // Exclude finite from infinite.
        using var inf = new Region();
        inf.Exclude(new RectangleF(5f, 5f, 10f, 10f));
        Assert.False(inf.IsInfinite(g));
        Assert.False(inf.IsVisible(10f, 10f));
        Assert.True(inf.IsVisible(0f, 0f));

        // Exclude infinite makes empty.
        using var inf2 = new Region();
        inf.Exclude(inf2);
        Assert.True(inf.IsEmpty(g));

        // Exclude zero-size rect or empty path is no-op.
        using var r2 = new Region(new RectangleF(0f, 0f, 10f, 10f));
        r2.Exclude(new RectangleF(0f, 0f, 0f, 10f));
        using var emptyPath = new GraphicsPath();
        r2.Exclude(emptyPath);
        Assert.Equal(new RectangleF(0f, 0f, 10f, 10f), r2.GetBounds(g));

        Assert.Throws<ArgumentNullException>(() => r2.Exclude((GraphicsPath)null!));
        Assert.Throws<ArgumentNullException>(() => r2.Exclude((Region)null!));
    }

    [Fact]
    public void Complement_AllOverloadsAndEdgeCases()
    {
        using var bmp = new Bitmap(64, 64);
        using Graphics g = Graphics.FromImage(bmp);

        using var r = new Region(new RectangleF(0f, 0f, 10f, 10f));
        r.Complement(new RectangleF(0f, 0f, 20f, 10f));
        Assert.Equal(new RectangleF(10f, 0f, 10f, 10f), r.GetBounds(g));

        r.Complement(new Rectangle(10, 0, 10, 20));
        Assert.Equal(new RectangleF(10f, 10f, 10f, 10f), r.GetBounds(g));

        using var path = new GraphicsPath();
        path.AddRectangle(new RectangleF(0f, 10f, 20f, 10f));
        r.Complement(path);
        Assert.Equal(new RectangleF(0f, 10f, 10f, 10f), r.GetBounds(g));

        using var other = new Region(new RectangleF(0f, 0f, 10f, 20f));
        r.Complement(other);
        Assert.Equal(new RectangleF(0f, 0f, 10f, 10f), r.GetBounds(g));

        // Complement of infinite is always empty.
        using var inf = new Region();
        inf.Complement(new RectangleF(0f, 0f, 10f, 10f));
        Assert.True(inf.IsEmpty(g));

        // Empty complemented with finite becomes finite.
        inf.Complement(new RectangleF(2f, 3f, 4f, 5f));
        Assert.Equal(new RectangleF(2f, 3f, 4f, 5f), inf.GetBounds(g));

        // Complement with empty path/region/zero rect makes empty.
        using var emptyPath = new GraphicsPath();
        inf.Complement(emptyPath);
        Assert.True(inf.IsEmpty(g));

        // Empty complemented with infinite becomes infinite.
        using var inf2 = new Region();
        inf.Complement(inf2);
        Assert.True(inf.IsInfinite(g));

        // Finite complemented with infinite.
        using var fin = new Region(new RectangleF(5f, 5f, 10f, 10f));
        fin.Complement(inf2);
        Assert.False(fin.IsVisible(10f, 10f));
        Assert.True(fin.IsVisible(0f, 0f));

        // Complement with empty region makes empty.
        using var emptyRegion = new Region(RectangleF.Empty);
        fin.Complement(emptyRegion);
        Assert.True(fin.IsEmpty(g));

        Assert.Throws<ArgumentNullException>(() => fin.Complement((GraphicsPath)null!));
        Assert.Throws<ArgumentNullException>(() => fin.Complement((Region)null!));
    }

    [Fact]
    public void TranslateAndTransform_UpdateBounds()
    {
        using var bmp = new Bitmap(64, 64);
        using Graphics g = Graphics.FromImage(bmp);

        using var r = new Region(new RectangleF(10f, 20f, 30f, 40f));
        r.Translate(5f, -10f);
        Assert.Equal(new RectangleF(15f, 10f, 30f, 40f), r.GetBounds(g));

        r.Translate(5, 10);
        Assert.Equal(new RectangleF(20f, 20f, 30f, 40f), r.GetBounds(g));

        // Zero translation is no-op.
        r.Translate(0f, 0f);
        Assert.Equal(new RectangleF(20f, 20f, 30f, 40f), r.GetBounds(g));

        using var matrix = new Matrix();
        matrix.Scale(2f, 0.5f);
        r.Transform(matrix);
        Assert.Equal(new RectangleF(40f, 10f, 60f, 20f), r.GetBounds(g));

        // Transform on infinite or empty is no-op.
        using var inf = new Region();
        inf.Transform(matrix);
        Assert.True(inf.IsInfinite(g));

        using var empty = new Region(RectangleF.Empty);
        empty.Transform(matrix);
        Assert.True(empty.IsEmpty(g));

        Assert.Throws<ArgumentNullException>(() => r.Transform(null!));
    }

    [Fact]
    public void Equals_HandlesAllRegionCombinations()
    {
        using var bmp = new Bitmap(32, 32);
        using Graphics g = Graphics.FromImage(bmp);

        using var inf1 = new Region();
        using var inf2 = new Region();
        using var empty1 = new Region(RectangleF.Empty);
        using var empty2 = new Region(RectangleF.Empty);
        using var r1 = new Region(new RectangleF(0f, 0f, 10f, 10f));
        using var r2 = new Region(new RectangleF(0f, 0f, 10f, 10f));
        using var r3 = new Region(new RectangleF(0f, 0f, 20f, 10f));

        Assert.True(r1.Equals(r1, g));
        Assert.True(inf1.Equals(inf2, g));
        Assert.False(inf1.Equals(r1, g));
        Assert.True(empty1.Equals(empty2, g));
        Assert.False(empty1.Equals(r1, g));
        Assert.True(r1.Equals(r2, g));
        Assert.False(r1.Equals(r3, g));

        Assert.Throws<ArgumentNullException>(() => r1.Equals(null!, g));
        Assert.Throws<ArgumentNullException>(() => r1.Equals(r2, null!));
    }

    [Fact]
    public void GetRegionData_RoundTripsInfiniteEmptyRectCurvesAndLegacyRgn1()
    {
        using var bmp = new Bitmap(64, 64);
        using Graphics g = Graphics.FromImage(bmp);

        // Infinite roundtrip.
        using var inf = new Region();
        RegionData infData = inf.GetRegionData();
        using var infRebuilt = new Region(infData);
        Assert.True(infRebuilt.IsInfinite(g));

        // Empty roundtrip.
        using var empty = new Region(RectangleF.Empty);
        RegionData emptyData = empty.GetRegionData();
        using var emptyRebuilt = new Region(emptyData);
        Assert.True(emptyRebuilt.IsEmpty(g));

        // Complex SKPath with Move, Line, Quad, Conic, Cubic, Close verbs.
        using var complexPath = new SKPath();
        complexPath.MoveTo(0f, 0f);
        complexPath.LineTo(20f, 0f);
        complexPath.QuadTo(30f, 10f, 20f, 20f);
        complexPath.ConicTo(15f, 30f, 10f, 20f, 0.7f);
        complexPath.CubicTo(5f, 25f, 2f, 15f, 0f, 10f);
        complexPath.Close();

        using var complexRegion = Region.FromSKPath(complexPath, takeOwnership: false);
        RegionData complexData = complexRegion.GetRegionData();
        using var complexRebuilt = new Region(complexData);
        Assert.True(complexRegion.Equals(complexRebuilt, g));

        // Legacy RGN1 format.
        using var ms = new MemoryStream();
        using (var bw = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            bw.Write(0x52474E31); // "RGN1"
            bw.Write(false);
            bw.Write(2);
            bw.Write(0);
            bw.Write(0);
            bw.Write(10);
            bw.Write(10);
            bw.Write(10);
            bw.Write(0);
            bw.Write(20);
            bw.Write(10);
        }

        using var legacyRegion = new Region(new RegionData(ms.ToArray()));
        Assert.Equal(new RectangleF(0f, 0f, 20f, 10f), legacyRegion.GetBounds(g));
    }

    [Fact]
    public void IsVisible_AllOverloadsAndNonRectPath()
    {
        using var bmp = new Bitmap(64, 64);
        using Graphics g = Graphics.FromImage(bmp);

        using var rectRegion = new Region(new RectangleF(10f, 10f, 20f, 20f));
        Assert.True(rectRegion.IsVisible(15f, 15f));
        Assert.False(rectRegion.IsVisible(5f, 5f));
        Assert.True(rectRegion.IsVisible(new PointF(15f, 15f)));
        Assert.True(rectRegion.IsVisible(15f, 15f, g));
        Assert.True(rectRegion.IsVisible(new PointF(15f, 15f), g));
        Assert.True(rectRegion.IsVisible(15, 15, g));
        Assert.True(rectRegion.IsVisible(new Point(15, 15)));
        Assert.True(rectRegion.IsVisible(new Point(15, 15), g));

        Assert.True(rectRegion.IsVisible(5f, 5f, 10f, 10f));
        Assert.False(rectRegion.IsVisible(0f, 0f, 5f, 5f));
        Assert.False(rectRegion.IsVisible(15f, 15f, 0f, 5f));
        Assert.True(rectRegion.IsVisible(new RectangleF(25f, 25f, 10f, 10f)));
        Assert.True(rectRegion.IsVisible(25f, 25f, 10f, 10f, g));
        Assert.True(rectRegion.IsVisible(new RectangleF(25f, 25f, 10f, 10f), g));
        Assert.True(rectRegion.IsVisible(25, 25, 10, 10));
        Assert.True(rectRegion.IsVisible(new Rectangle(25, 25, 10, 10)));
        Assert.True(rectRegion.IsVisible(25, 25, 10, 10, g));
        Assert.True(rectRegion.IsVisible(new Rectangle(25, 25, 10, 10), g));

        // Non-rectangular (ellipse) region exercises SKPathOp.Intersect branch.
        using var ellipsePath = new GraphicsPath();
        ellipsePath.AddEllipse(0f, 0f, 40f, 40f);
        using var ellipseRegion = new Region(ellipsePath);
        Assert.True(ellipseRegion.IsVisible(new RectangleF(15f, 15f, 10f, 10f)));
        Assert.False(ellipseRegion.IsVisible(new RectangleF(0f, 0f, 2f, 2f)));

        // Infinite and empty regions.
        using var inf = new Region();
        Assert.True(inf.IsVisible(1000f, 1000f));
        Assert.True(inf.IsVisible(new RectangleF(0f, 0f, 1f, 1f)));

        using var empty = new Region(RectangleF.Empty);
        Assert.False(empty.IsVisible(0f, 0f));
        Assert.False(empty.IsVisible(new RectangleF(0f, 0f, 10f, 10f)));
    }

    [Fact]
    public void GetRegionScans_HandlesInfiniteEmptyAxisAlignedAndRotated()
    {
        using var identity = new Matrix();

        using var inf = new Region();
        RectangleF[] infScans = inf.GetRegionScans(identity);
        Assert.Single(infScans);
        Assert.Equal(-Region.InfiniteBound, infScans[0].X);

        using var empty = new Region(RectangleF.Empty);
        Assert.Empty(empty.GetRegionScans(identity));

        using var rectRegion = new Region(new RectangleF(10f, 20f, 30f, 40f));
        RectangleF[] rectScans = rectRegion.GetRegionScans(identity);
        Assert.Single(rectScans);
        Assert.Equal(new RectangleF(10f, 20f, 30f, 40f), rectScans[0]);

        // Rotated rectangle forces rasterized scanline path.
        using var rotated = new Matrix();
        rotated.RotateAt(45f, new PointF(25f, 40f));
        RectangleF[] rotatedScans = rectRegion.GetRegionScans(rotated);
        Assert.NotEmpty(rotatedScans);

        Assert.Throws<ArgumentNullException>(() => rectRegion.GetRegionScans(null!));
    }

    [Fact]
    public void GetHrgnFromHrgnReleaseHrgn_RoundTrips()
    {
        using var bmp = new Bitmap(64, 64);
        using Graphics g = Graphics.FromImage(bmp);
        using var original = new Region(new RectangleF(5f, 10f, 20f, 30f));

        nint hrgn = original.GetHrgn(g);
        Assert.NotEqual(IntPtr.Zero, hrgn);
        try
        {
            using Region rebuilt = Region.FromHrgn(hrgn);
            Assert.True(original.Equals(rebuilt, g));
        }
        finally
        {
            original.ReleaseHrgn(hrgn);
        }

        Assert.Throws<ArgumentNullException>(() => original.GetHrgn(null!));
        Assert.Throws<ArgumentNullException>(() => original.ReleaseHrgn(IntPtr.Zero));
    }

    [Fact]
    public void TryExtractAxisAlignedRect_ValidatesRectanglesAndRejectsNonRectangles()
    {
        using var rectPath = new SKPath();
        rectPath.AddRect(new SKRect(1f, 2f, 11f, 22f));
        Assert.True(Region.TryExtractAxisAlignedRect(rectPath, out SKRect extracted));
        Assert.Equal(new SKRect(1f, 2f, 11f, 22f), extracted);

        // Closed 5-vertex path where 5th vertex duplicates 1st.
        using var fivePtRect = new SKPath();
        fivePtRect.MoveTo(0f, 0f);
        fivePtRect.LineTo(10f, 0f);
        fivePtRect.LineTo(10f, 10f);
        fivePtRect.LineTo(0f, 10f);
        fivePtRect.LineTo(0f, 0f);
        fivePtRect.Close();
        Assert.True(Region.TryExtractAxisAlignedRect(fivePtRect, out SKRect extracted5));
        Assert.Equal(new SKRect(0f, 0f, 10f, 10f), extracted5);

        // Triangle should fail.
        using var tri = new SKPath();
        tri.MoveTo(0f, 0f);
        tri.LineTo(10f, 0f);
        tri.LineTo(5f, 10f);
        tri.Close();
        Assert.False(Region.TryExtractAxisAlignedRect(tri, out _));

        // Rotated quad should fail.
        using var diamond = new SKPath();
        diamond.MoveTo(5f, 0f);
        diamond.LineTo(10f, 5f);
        diamond.LineTo(5f, 10f);
        diamond.LineTo(0f, 5f);
        diamond.Close();
        Assert.False(Region.TryExtractAxisAlignedRect(diamond, out _));
    }

    [Fact]
    public void DisposedRegion_ThrowsObjectDisposedException()
    {
        using var bmp = new Bitmap(16, 16);
        using Graphics g = Graphics.FromImage(bmp);

        var r = new Region(new RectangleF(0f, 0f, 10f, 10f));
        r.Dispose();
        r.Dispose(); // Double dispose is safe.

        Assert.Throws<ObjectDisposedException>(() => r.Clone());
        Assert.Throws<ObjectDisposedException>(() => r.MakeEmpty());
        Assert.Throws<ObjectDisposedException>(() => r.MakeInfinite());
        Assert.Throws<ObjectDisposedException>(() => r.GetBounds(g));
        Assert.Throws<ObjectDisposedException>(() => r.IsEmpty(g));
        Assert.Throws<ObjectDisposedException>(() => r.IsInfinite(g));
        Assert.Throws<ObjectDisposedException>(() => r.GetRegionData());
        Assert.Throws<ObjectDisposedException>(() => r.IsVisible(5f, 5f));
    }
}
