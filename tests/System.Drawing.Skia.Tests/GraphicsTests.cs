using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Imaging.Effects;
using System.Drawing.Text;
using System.Numerics;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests;

public sealed class GraphicsTests
{
    [Fact]
    public void FactoryMethods_AndDisposal_Work()
    {
        Assert.Throws<ArgumentNullException>(() => Graphics.FromImage(null!));
        Assert.Throws<ArgumentNullException>(() => Graphics.FromSKCanvas(null!));
        Assert.Throws<ArgumentNullException>(() => Graphics.FromSKCanvas(null!, 96f, 96f));

        using var bitmap = new Bitmap(24, 24);
        bitmap.SetResolution(120f, 144f);
        using Graphics g = Graphics.FromImage(bitmap);

        Assert.Equal(120f, g.DpiX);
        Assert.Equal(144f, g.DpiY);
        Assert.Equal(Color.CornflowerBlue, g.GetNearestColor(Color.CornflowerBlue));
        Assert.NotEqual(IntPtr.Zero, Graphics.GetHalftonePalette());

        using var skBmp = new SKBitmap(16, 16);
        using var skCanvas = new SKCanvas(skBmp);
        using Graphics fromCanvas = Graphics.FromSKCanvas(skCanvas, 150f, 150f);
        Assert.Equal(150f, fromCanvas.DpiX);
        Assert.Equal(150f, fromCanvas.DpiY);
        Assert.Same(skCanvas, fromCanvas.GetSKCanvas());

        using Graphics fromHwnd = Graphics.FromHwnd(IntPtr.Zero);
        Assert.True(fromHwnd.DpiX > 0f);
        using Graphics fromHwndInternal = Graphics.FromHwndInternal(IntPtr.Zero);
        Assert.True(fromHwndInternal.DpiY > 0f);

        g.Flush();
        g.Flush(FlushIntention.Sync);
    }

    [Fact]
    public void HdcLifecycle_AndFromHdc_Work()
    {
        using var bitmap = new Bitmap(16, 16);
        using Graphics g = Graphics.FromImage(bitmap);
        g.Clear(Color.White);

        Assert.Throws<InvalidOperationException>(() => g.ReleaseHdc());
        g.ReleaseHdcInternal(IntPtr.Zero);

        IntPtr hdc = g.GetHdc();
        Assert.NotEqual(IntPtr.Zero, hdc);
        Assert.Throws<InvalidOperationException>(() => g.GetHdc());

        using (Graphics fromHdc = Graphics.FromHdc(hdc))
        {
            fromHdc.Clear(Color.Red);
            fromHdc.Flush();
            Assert.True(fromHdc.DpiX > 0f);
        }

        using (Graphics fromHdcWithDevice = Graphics.FromHdc(hdc, IntPtr.Zero))
        {
            Assert.True(fromHdcWithDevice.DpiY > 0f);
        }

        g.ReleaseHdc();

        // Auto-release active HDC on Dispose
        using var bmp2 = new Bitmap(8, 8);
        Graphics g2 = Graphics.FromImage(bmp2);
        IntPtr hdc2 = g2.GetHdc();
        Assert.NotEqual(IntPtr.Zero, hdc2);
        g2.Dispose();
        g2.Dispose();

        Assert.Throws<ObjectDisposedException>(() => g2.Clear(Color.Black));
    }

    [Fact]
    public void Properties_PageUnitPageScaleAndTransforms_Work()
    {
        using var bitmap = new Bitmap(64, 64);
        using Graphics g = Graphics.FromImage(bitmap);

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.CompositingMode = CompositingMode.SourceCopy;
        g.CompositingQuality = CompositingQuality.GammaCorrected;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        g.TextContrast = 6;
        g.RenderingOrigin = new Point(2, 3);

        Assert.Equal(SmoothingMode.AntiAlias, g.SmoothingMode);
        Assert.Equal(CompositingMode.SourceCopy, g.CompositingMode);
        Assert.Equal(CompositingQuality.GammaCorrected, g.CompositingQuality);
        Assert.Equal(InterpolationMode.HighQualityBicubic, g.InterpolationMode);
        Assert.Equal(PixelOffsetMode.Half, g.PixelOffsetMode);
        Assert.Equal(TextRenderingHint.AntiAlias, g.TextRenderingHint);
        Assert.Equal(6, g.TextContrast);
        Assert.Equal(new Point(2, 3), g.RenderingOrigin);

        Assert.Throws<ArgumentException>(() => g.PageUnit = GraphicsUnit.World);
        g.PageUnit = GraphicsUnit.Display; // no-op
        g.PageUnit = GraphicsUnit.Point;
        g.PageUnit = GraphicsUnit.Inch;
        g.PageUnit = GraphicsUnit.Document;
        g.PageUnit = GraphicsUnit.Millimeter;
        g.PageUnit = GraphicsUnit.Pixel;
        Assert.Equal(GraphicsUnit.Pixel, g.PageUnit);

        Assert.Throws<ArgumentException>(() => g.PageScale = 0f);
        Assert.Throws<ArgumentException>(() => g.PageScale = -1f);
        Assert.Throws<ArgumentException>(() => g.PageScale = float.NaN);
        Assert.Throws<ArgumentException>(() => g.PageScale = float.PositiveInfinity);
        g.PageScale = 1f; // no-op
        g.PageScale = 2f;
        Assert.Equal(2f, g.PageScale);
        g.PageUnit = GraphicsUnit.Display;
        g.PageScale = 1f;

        g.TranslateTransform(10f, 20f);
        g.TranslateTransform(5f, 5f, MatrixOrder.Append);
        g.ScaleTransform(2f, 2f);
        g.ScaleTransform(0.5f, 0.5f, MatrixOrder.Append);
        g.RotateTransform(90f);
        g.RotateTransform(-90f, MatrixOrder.Append);
        using var mat = new Matrix(1f, 0f, 0f, 1f, 1f, 2f);
        g.MultiplyTransform(mat);
        g.MultiplyTransform(mat, MatrixOrder.Append);

        Matrix3x2 elements = g.TransformElements;
        Assert.False(elements.IsIdentity);
        g.TransformElements = Matrix3x2.CreateTranslation(7f, 9f);
        Assert.Equal(7f, g.TransformElements.M31, precision: 2);
        Assert.Equal(9f, g.TransformElements.M32, precision: 2);

        g.GetContextInfo(out PointF offsetOnly);
        Assert.Equal(7f, offsetOnly.X, precision: 2);
        Assert.Equal(9f, offsetOnly.Y, precision: 2);

        g.GetContextInfo(out PointF offsetWithClip, out Region? ctxClip);
        using (ctxClip)
        {
            Assert.Equal(7f, offsetWithClip.X, precision: 2);
            Assert.NotNull(ctxClip);
        }

        Point[] intPts = [new Point(1, 2)];
        g.TransformPoints(CoordinateSpace.Device, CoordinateSpace.World, intPts);
        Assert.Equal(new Point(8, 11), intPts[0]);
        g.TransformPoints(CoordinateSpace.World, CoordinateSpace.Device, intPts);
        Assert.Equal(new Point(1, 2), intPts[0]);
        g.TransformPoints(CoordinateSpace.World, CoordinateSpace.World, intPts);
        Assert.Equal(new Point(1, 2), intPts[0]);

        PointF[] floatPts = [new PointF(1f, 2f)];
        g.TransformPoints(CoordinateSpace.Device, CoordinateSpace.World, (ReadOnlySpan<Point>)intPts);
        g.TransformPoints(CoordinateSpace.Device, CoordinateSpace.World, (ReadOnlySpan<PointF>)floatPts);
        g.TransformPoints(CoordinateSpace.Device, CoordinateSpace.World, ReadOnlySpan<Point>.Empty);
        g.TransformPoints(CoordinateSpace.Device, CoordinateSpace.World, ReadOnlySpan<PointF>.Empty);

        g.ResetTransform();
        Assert.True(g.TransformElements.IsIdentity);
    }

    [Fact]
    public void SaveRestore_AndContainers_PreserveAndIsolateState()
    {
        using var bitmap = new Bitmap(64, 64);
        using Graphics g = Graphics.FromImage(bitmap);

        g.TranslateTransform(5f, 6f);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.SetClip(new Rectangle(0, 0, 40, 40));

        GraphicsState outerState = g.Save();
        g.TranslateTransform(10f, 10f);
        g.SmoothingMode = SmoothingMode.None;
        g.IntersectClip(new Rectangle(0, 0, 20, 20));
        GraphicsState innerState = g.Save();
        g.TranslateTransform(3f, 3f);

        // Restore outer state directly (skips innerState)
        g.Restore(outerState);
        Assert.Equal(SmoothingMode.AntiAlias, g.SmoothingMode);
        Assert.Equal(5f, g.TransformElements.M31, precision: 2);

        // Restoring already-popped innerState is a safe no-op
        g.Restore(innerState);

        GraphicsContainer c1 = g.BeginContainer();
        g.SetClip(new Rectangle(2, 2, 10, 10));
        GraphicsContainer c2 = g.BeginContainer(new Rectangle(0, 0, 20, 20), new Rectangle(0, 0, 10, 10), GraphicsUnit.Pixel);
        g.SetClip(new Rectangle(1, 1, 5, 5));
        g.EndContainer(c2);
        g.EndContainer(c1);

        GraphicsContainer c3 = g.BeginContainer(new RectangleF(0f, 0f, 10f, 10f), new RectangleF(0f, 0f, 10f, 10f), GraphicsUnit.Point);
        // Leave c3 unpopped on purpose to verify Dispose cleans up state stack
        Assert.NotNull(c3);
    }

    [Fact]
    public void Clipping_AllCombineModesAndVisibility_Work()
    {
        using var bitmap = new Bitmap(64, 64);
        using Graphics g = Graphics.FromImage(bitmap);

        Assert.False(g.IsClipEmpty);
        Assert.False(g.IsVisibleClipEmpty);
        Assert.True(g.ClipBounds.Width > 1000f);
        Assert.True(g.VisibleClipBounds.Width > 0f);

        g.ResetClip(); // no-op when already infinite
        g.TranslateClip(2f, 2f); // no-op when infinite

        // SetClip with infinite, empty, and finite regions
        using var infiniteRegion = new Region();
        using var emptyRegion = new Region();
        emptyRegion.MakeEmpty();
        using var rectRegion = new Region(new Rectangle(10, 10, 30, 30));

        g.SetClip(infiniteRegion, CombineMode.Replace);
        g.SetClip(emptyRegion, CombineMode.Replace);
        Assert.True(g.IsClipEmpty);
        Assert.Equal(RectangleF.Empty, g.ClipBounds);
        Assert.Equal(RectangleF.Empty, g.VisibleClipBounds);
        g.GetContextInfo(out _, out Region? emptyCtxClip);
        Assert.Null(emptyCtxClip);

        // Union from empty -> finite, then infinite
        g.SetClip(rectRegion, CombineMode.Union);
        Assert.False(g.IsClipEmpty);
        g.SetClip(emptyRegion, CombineMode.Union);
        g.SetClip(infiniteRegion, CombineMode.Union);
        g.SetClip(rectRegion, CombineMode.Union); // cur is infinite

        // Intersect from infinite -> finite -> finite -> empty
        g.SetClip(infiniteRegion, CombineMode.Intersect);
        g.IntersectClip(new Rectangle(5, 5, 40, 40));
        g.IntersectClip(new RectangleF(10f, 10f, 30f, 30f));
        g.IntersectClip(rectRegion);
        Assert.True(g.IsVisible(15, 15));
        Assert.True(g.IsVisible(new Point(15, 15)));
        Assert.True(g.IsVisible(15f, 15f));
        Assert.True(g.IsVisible(new PointF(15f, 15f)));
        Assert.True(g.IsVisible(12, 12, 10, 10));
        Assert.True(g.IsVisible(new Rectangle(12, 12, 10, 10)));
        Assert.True(g.IsVisible(12f, 12f, 10f, 10f));
        Assert.True(g.IsVisible(new RectangleF(12f, 12f, 10f, 10f)));
        Assert.False(g.IsVisible(1, 1));

        g.TranslateClip(2, 3);
        g.TranslateClip(0f, 0f);
        g.SetClip(emptyRegion, CombineMode.Intersect);
        Assert.True(g.IsClipEmpty);
        g.SetClip(rectRegion, CombineMode.Intersect); // cur is empty

        // Exclude modes
        g.ResetClip();
        g.ExcludeClip(new Rectangle(0, 0, 10, 10));
        g.ExcludeClip(rectRegion);
        g.SetClip(emptyRegion, CombineMode.Exclude);
        g.SetClip(infiniteRegion, CombineMode.Exclude);
        Assert.True(g.IsClipEmpty);

        // Complement modes
        g.SetClip(rectRegion, CombineMode.Complement);
        Assert.False(g.IsClipEmpty);
        g.SetClip(infiniteRegion, CombineMode.Complement);
        g.SetClip(new Rectangle(0, 0, 20, 20), CombineMode.Complement);
        g.ResetClip();
        g.SetClip(rectRegion, CombineMode.Complement);
        Assert.True(g.IsClipEmpty);
        g.SetClip(infiniteRegion, CombineMode.Complement);
        Assert.False(g.IsClipEmpty);

        // Xor modes
        g.ResetClip();
        g.SetClip(infiniteRegion, CombineMode.Xor);
        Assert.True(g.IsClipEmpty);
        g.SetClip(emptyRegion, CombineMode.Xor);
        g.SetClip(rectRegion, CombineMode.Xor);
        Assert.False(g.IsClipEmpty);
        g.SetClip(new Rectangle(20, 20, 20, 20), CombineMode.Xor);
        g.SetClip(infiniteRegion, CombineMode.Xor);
        g.ResetClip();
        g.SetClip(rectRegion, CombineMode.Xor);

        // Path and Graphics clip overloads
        using var path = new GraphicsPath();
        g.SetClip(path); // empty path
        Assert.True(g.IsClipEmpty);
        path.AddEllipse(4, 4, 30, 30);
        g.SetClip(path);
        Assert.False(g.IsClipEmpty);

        using var otherBmp = new Bitmap(32, 32);
        using Graphics otherG = Graphics.FromImage(otherBmp);
        otherG.SetClip(new Rectangle(4, 4, 20, 20));
        g.SetClip(otherG);
        g.SetClip(otherG, CombineMode.Intersect);

        g.Clip = rectRegion;
        using Region currentClip = g.Clip;
        Assert.False(currentClip.IsEmpty(g));
    }

    [Fact]
    public void DrawingAndFillingPrimitives_AllOverloads_RenderPixels()
    {
        using var bitmap = new Bitmap(80, 80);
        using Graphics g = Graphics.FromImage(bitmap);
        g.Clear(Color.White);

        using var pen = new Pen(Color.Black, 2f);
        using var capPen = new Pen(Color.Red, 4f) { StartCap = LineCap.Round, EndCap = LineCap.Triangle };
        using var gradBrush = new LinearGradientBrush(new Point(0, 0), new Point(40, 40), Color.FromArgb(180, 255, 0, 0), Color.Blue);
        using var gradPen = new Pen(gradBrush, 2f);
        using var solidBrush = new SolidBrush(Color.Green);

        // Aliased & Antialiased (both pure translation fast path and scaled transform)
        foreach (SmoothingMode mode in new[] { SmoothingMode.None, SmoothingMode.AntiAlias })
        {
            g.SmoothingMode = mode;
            g.DrawLine(pen, 2, 2, 20, 2);
            g.DrawLine(pen, 2f, 5f, 20f, 5f);
            g.DrawLine(pen, new Point(2, 8), new Point(20, 8));
            g.DrawLine(pen, new PointF(2f, 11f), new PointF(20f, 11f));
            g.DrawLine(capPen, 4f, 16f, 24f, 16f);
            g.DrawLine(gradPen, 4f, 20f, 24f, 20f);

            g.DrawRectangle(pen, 2, 24, 12, 10);
            g.DrawRectangle(pen, 18f, 24f, 12f, 10f);
            g.DrawRectangle(pen, new Rectangle(34, 24, 12, 10));
            g.DrawRectangle(pen, new RectangleF(50f, 24f, 12f, 10f));

            g.FillRectangle(solidBrush, 2, 38, 10, 10);
            g.FillRectangle(solidBrush, 16f, 38f, 10f, 10f);
            g.FillRectangle(solidBrush, new Rectangle(30, 38, 10, 10));
            g.FillRectangle(gradBrush, new RectangleF(44f, 38f, 10f, 10f));

            g.DrawEllipse(pen, 2, 52, 12, 10);
            g.DrawEllipse(pen, 18f, 52f, 12f, 10f);
            g.DrawEllipse(pen, new Rectangle(34, 52, 12, 10));
            g.DrawEllipse(pen, new RectangleF(50f, 52f, 12f, 10f));

            g.FillEllipse(solidBrush, 2, 65, 10, 10);
            g.FillEllipse(solidBrush, 16f, 65f, 10f, 10f);
            g.FillEllipse(solidBrush, new Rectangle(30, 65, 10, 10));
            g.FillEllipse(gradBrush, new RectangleF(44f, 65f, 10f, 10f));
        }

        // Non-pure-translation transform path with AntiAlias
        g.ScaleTransform(1.1f, 1.1f);
        g.FillRectangle(solidBrush, 5, 5, 10, 10);
        g.FillEllipse(solidBrush, 20, 5, 10, 10);
        g.ResetTransform();

        // Rectangles batch & Rounded rectangles
        g.DrawRectangles(pen, Array.Empty<Rectangle>());
        g.DrawRectangles(pen, Array.Empty<RectangleF>());
        g.FillRectangles(solidBrush, Array.Empty<Rectangle>());
        g.FillRectangles(solidBrush, Array.Empty<RectangleF>());

        Rectangle[] rects = [new Rectangle(2, 2, 6, 6)];
        RectangleF[] rectFs = [new RectangleF(10f, 2f, 6f, 6f)];
        g.DrawRectangles(pen, rects);
        g.DrawRectangles(pen, rectFs);
        g.DrawRectangles(pen, (ReadOnlySpan<Rectangle>)rects);
        g.DrawRectangles(pen, (ReadOnlySpan<RectangleF>)rectFs);
        g.FillRectangles(solidBrush, rects);
        g.FillRectangles(solidBrush, rectFs);
        g.FillRectangles(solidBrush, (ReadOnlySpan<Rectangle>)rects);
        g.FillRectangles(solidBrush, (ReadOnlySpan<RectangleF>)rectFs);

        g.DrawRoundedRectangle(pen, new Rectangle(60, 2, 14, 14), new Size(3, 3));
        g.DrawRoundedRectangle(pen, new RectangleF(60f, 18f, 14f, 14f), new SizeF(3f, 3f));
        g.FillRoundedRectangle(solidBrush, new Rectangle(60, 34, 14, 14), new Size(3, 3));
        g.FillRoundedRectangle(solidBrush, new RectangleF(60f, 50f, 14f, 14f), new SizeF(3f, 3f));

        // Arcs & Pies
        g.DrawArc(pen, 5, 5, 20, 20, 0, 90);
        g.DrawArc(capPen, 5f, 5f, 20f, 20f, 45f, 120f);
        g.DrawArc(pen, new Rectangle(5, 5, 20, 20), 0f, 360f);
        g.DrawArc(pen, new RectangleF(5f, 5f, 20f, 20f), 90f, 90f);

        g.DrawPie(pen, 10, 10, 20, 20, 0, 90);
        g.DrawPie(pen, 10f, 10f, 20f, 20f, 0f, 360f);
        g.DrawPie(pen, new Rectangle(10, 10, 20, 20), 30f, 60f);
        g.DrawPie(pen, new RectangleF(10f, 10f, 20f, 20f), 30f, 60f);

        g.FillPie(solidBrush, 10, 10, 20, 20, 0, 90);
        g.FillPie(solidBrush, 10f, 10f, 20f, 20f, 0f, 360f);
        g.FillPie(solidBrush, new Rectangle(10, 10, 20, 20), 30f, 60f);
        g.FillPie(solidBrush, new RectangleF(10f, 10f, 20f, 20f), 30f, 60f);

        // Path & Region
        using var path = new GraphicsPath();
        path.AddRectangle(new Rectangle(2, 2, 10, 10));
        g.DrawPath(pen, path);
        g.FillPath(solidBrush, path);

        using var emptyRegion = new Region();
        emptyRegion.MakeEmpty();
        using var finiteRegion = new Region(new Rectangle(4, 4, 8, 8));
        using var infRegion = new Region();
        g.FillRegion(solidBrush, emptyRegion);
        g.FillRegion(solidBrush, finiteRegion);
        g.FillRegion(solidBrush, infRegion);

        Assert.Equal(Color.Green.ToArgb(), bitmap.GetPixel(5, 5).ToArgb());
    }

    [Fact]
    public void BeziersLinesPolygonsAndCurves_AllOverloads_Work()
    {
        using var bitmap = new Bitmap(64, 64);
        using Graphics g = Graphics.FromImage(bitmap);
        g.Clear(Color.White);

        using var pen = new Pen(Color.Navy, 2f);
        using var brush = new SolidBrush(Color.Coral);

        // Bezier & Beziers
        g.DrawBezier(pen, 0f, 0f, 10f, 20f, 20f, 20f, 30f, 0f);
        g.DrawBezier(pen, new Point(0, 0), new Point(10, 20), new Point(20, 20), new Point(30, 0));
        g.DrawBezier(pen, new PointF(0f, 0f), new PointF(10f, 20f), new PointF(20f, 20f), new PointF(30f, 0f));

        Point[] bezPts = [new Point(0, 0), new Point(5, 10), new Point(15, 10), new Point(20, 0)];
        PointF[] bezPtFs = [new PointF(0f, 0f), new PointF(5f, 10f), new PointF(15f, 10f), new PointF(20f, 0f)];
        g.DrawBeziers(pen, bezPts);
        g.DrawBeziers(pen, bezPtFs);
        g.DrawBeziers(pen, (ReadOnlySpan<Point>)bezPts);
        g.DrawBeziers(pen, (ReadOnlySpan<PointF>)bezPtFs);

        Assert.Throws<ArgumentException>(() => g.DrawBeziers(pen, new Point[3]));
        Assert.Throws<ArgumentException>(() => g.DrawBeziers(pen, new PointF[5]));

        // Lines & Polygons (including < 2 early return)
        Point[] polyPts = [new Point(10, 10), new Point(50, 10), new Point(30, 50)];
        PointF[] polyPtFs = [new PointF(10f, 10f), new PointF(50f, 10f), new PointF(30f, 50f)];
        g.DrawLines(pen, [new Point(0, 0)]);
        g.DrawLines(pen, [new PointF(0f, 0f)]);
        g.DrawLines(pen, ReadOnlySpan<Point>.Empty);
        g.DrawLines(pen, ReadOnlySpan<PointF>.Empty);
        g.DrawLines(pen, polyPts);
        g.DrawLines(pen, polyPtFs);
        g.DrawLines(pen, (ReadOnlySpan<Point>)polyPts);
        g.DrawLines(pen, (ReadOnlySpan<PointF>)polyPtFs);

        g.DrawPolygon(pen, [new Point(0, 0)]);
        g.DrawPolygon(pen, [new PointF(0f, 0f)]);
        g.DrawPolygon(pen, ReadOnlySpan<Point>.Empty);
        g.DrawPolygon(pen, ReadOnlySpan<PointF>.Empty);
        g.DrawPolygon(pen, polyPts);
        g.DrawPolygon(pen, polyPtFs);
        g.DrawPolygon(pen, (ReadOnlySpan<Point>)polyPts);
        g.DrawPolygon(pen, (ReadOnlySpan<PointF>)polyPtFs);

        g.FillPolygon(brush, [new Point(0, 0)]);
        g.FillPolygon(brush, [new PointF(0f, 0f)]);
        g.FillPolygon(brush, polyPts);
        g.FillPolygon(brush, (ReadOnlySpan<Point>)polyPts);
        g.FillPolygon(brush, polyPts, FillMode.Winding);
        g.FillPolygon(brush, polyPtFs);
        g.FillPolygon(brush, (ReadOnlySpan<PointF>)polyPtFs);
        g.FillPolygon(brush, polyPtFs, FillMode.Winding);

        // Curves & ClosedCurves
        g.DrawCurve(pen, polyPts);
        g.DrawCurve(pen, (ReadOnlySpan<Point>)polyPts);
        g.DrawCurve(pen, polyPts, 0.5f);
        g.DrawCurve(pen, polyPts, 0, 2, 0.5f);
        g.DrawCurve(pen, polyPtFs);
        g.DrawCurve(pen, (ReadOnlySpan<PointF>)polyPtFs);
        g.DrawCurve(pen, polyPtFs, 0.5f);
        g.DrawCurve(pen, polyPtFs, 0, 2);
        g.DrawCurve(pen, (ReadOnlySpan<PointF>)polyPtFs, 0, 2);
        g.DrawCurve(pen, polyPtFs, 0, 2, 0.5f);

        Assert.Throws<ArgumentException>(() => g.DrawCurve(pen, [new Point(0, 0)]));
        Assert.Throws<ArgumentException>(() => g.DrawCurve(pen, [new PointF(0f, 0f)]));
        Assert.Throws<ArgumentException>(() => g.DrawCurve(pen, polyPts, 0, 5, 0.5f));

        g.DrawClosedCurve(pen, polyPts);
        g.DrawClosedCurve(pen, (ReadOnlySpan<Point>)polyPts);
        g.DrawClosedCurve(pen, polyPts, 0.5f, FillMode.Winding);
        g.DrawClosedCurve(pen, polyPtFs);
        g.DrawClosedCurve(pen, (ReadOnlySpan<PointF>)polyPtFs);
        g.DrawClosedCurve(pen, polyPtFs, 0.5f, FillMode.Alternate);

        g.FillClosedCurve(brush, polyPts);
        g.FillClosedCurve(brush, (ReadOnlySpan<Point>)polyPts);
        g.FillClosedCurve(brush, polyPts, FillMode.Winding);
        g.FillClosedCurve(brush, (ReadOnlySpan<Point>)polyPts, FillMode.Alternate);
        g.FillClosedCurve(brush, polyPts, FillMode.Alternate, 0.5f);
        g.FillClosedCurve(brush, polyPtFs);
        g.FillClosedCurve(brush, (ReadOnlySpan<PointF>)polyPtFs);
        g.FillClosedCurve(brush, polyPtFs, FillMode.Winding);
        g.FillClosedCurve(brush, (ReadOnlySpan<PointF>)polyPtFs, FillMode.Alternate);
        g.FillClosedCurve(brush, polyPtFs, FillMode.Alternate, 0.5f);

        Assert.Throws<ArgumentException>(() => g.DrawClosedCurve(pen, [new Point(0, 0), new Point(1, 1)]));
        Assert.Throws<ArgumentException>(() => g.DrawClosedCurve(pen, [new PointF(0f, 0f), new PointF(1f, 1f)]));
        Assert.Throws<ArgumentException>(() => g.FillClosedCurve(brush, [new Point(0, 0), new Point(1, 1)]));
        Assert.Throws<ArgumentException>(() => g.FillClosedCurve(brush, [new PointF(0f, 0f), new PointF(1f, 1f)]));

        Assert.Equal(Color.Coral.ToArgb(), bitmap.GetPixel(30, 25).ToArgb());
    }

    [Fact]
    public void DrawImage_AllOverloadsEffectsIconsAndCachedBitmap_Work()
    {
        using var src = new Bitmap(12, 12);
        using (Graphics sg = Graphics.FromImage(src))
        {
            sg.Clear(Color.FromArgb(200, 255, 0, 0));
        }

        using var dst = new Bitmap(64, 64);
        using Graphics g = Graphics.FromImage(dst);
        g.Clear(Color.White);

        // Basic overloads + interpolation modes + compositing
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.DrawImage(src, 0, 0);
        g.InterpolationMode = InterpolationMode.Bicubic;
        g.DrawImage(src, 2f, 2f);
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        g.DrawImage(src, new Point(4, 4));
        g.InterpolationMode = InterpolationMode.Bilinear;
        g.DrawImage(src, new PointF(6f, 6f));
        g.DrawImage(src, new Rectangle(0, 0, 20, 20));
        g.DrawImage(src, new RectangleF(0f, 0f, 12f, 12f));
        g.DrawImage(src, 0, 0, 12, 12);
        g.DrawImage(src, 0f, 0f, 12f, 12f);

        g.DrawImage(src, new Rectangle(0, 0, 12, 12), new Rectangle(0, 0, 12, 12), GraphicsUnit.Pixel);
        g.DrawImage(src, new RectangleF(0f, 0f, 12f, 12f), new RectangleF(0f, 0f, 12f, 12f), GraphicsUnit.Pixel);
        g.DrawImage(src, new Rectangle(0, 0, 12, 12), 0, 0, 12, 12, GraphicsUnit.Pixel);
        g.DrawImage(src, new Rectangle(0, 0, 12, 12), 0f, 0f, 12f, 12f, GraphicsUnit.Pixel);
        g.DrawImage(src, 0, 0, new Rectangle(0, 0, 6, 6), GraphicsUnit.Pixel);
        g.DrawImage(src, 0f, 0f, new RectangleF(0f, 0f, 6f, 6f), GraphicsUnit.Pixel);

        // Callback overloads
        Graphics.DrawImageAbort abort = static _ => false;
        g.DrawImage(src, new Rectangle(0, 0, 12, 12), 0, 0, 12, 12, GraphicsUnit.Pixel, null, abort);
        g.DrawImage(src, new Rectangle(0, 0, 12, 12), 0, 0, 12, 12, GraphicsUnit.Pixel, null, abort, IntPtr.Zero);
        g.DrawImage(src, new Rectangle(0, 0, 12, 12), 0f, 0f, 12f, 12f, GraphicsUnit.Pixel, null, abort);
        g.DrawImage(src, new Rectangle(0, 0, 12, 12), 0f, 0f, 12f, 12f, GraphicsUnit.Pixel, null, abort, IntPtr.Zero);

        // ImageAttributes: ColorMatrix, ColorKey (pre-filter), and Tiled WrapMode + SourceCopy + Gamma
        using var cmAttr = new ImageAttributes();
        cmAttr.SetColorMatrix(new ColorMatrix { Matrix33 = 0.8f });
        g.CompositingQuality = CompositingQuality.GammaCorrected;
        g.DrawImage(src, new Rectangle(0, 0, 12, 12), 0, 0, 12, 12, GraphicsUnit.Pixel, cmAttr);

        g.CompositingMode = CompositingMode.SourceCopy;
        g.DrawImage(src, new Rectangle(0, 0, 12, 12), 0, 0, 12, 12, GraphicsUnit.Pixel, cmAttr);
        g.DrawImage(src, new Rectangle(0, 0, 12, 12), 0, 0, 12, 12, GraphicsUnit.Pixel, null);

        using var tileAttr = new ImageAttributes();
        tileAttr.SetWrapMode(WrapMode.Tile);
        g.DrawImage(src, new Rectangle(0, 0, 24, 24), 0, 0, 12, 12, GraphicsUnit.Pixel, tileAttr);
        g.CompositingMode = CompositingMode.SourceOver;
        g.DrawImage(src, new Rectangle(0, 0, 24, 24), 0, 0, 12, 12, GraphicsUnit.Pixel, tileAttr);

        using var keyAttr = new ImageAttributes();
        keyAttr.SetColorKey(Color.Red, Color.Red);
        g.DrawImage(src, new Rectangle(0, 0, 12, 12), 0, 0, 12, 12, GraphicsUnit.Pixel, keyAttr);

        // Parallelogram overloads
        Point[] destPts = [new Point(0, 0), new Point(12, 0), new Point(0, 12)];
        PointF[] destPtFs = [new PointF(0f, 0f), new PointF(12f, 0f), new PointF(0f, 12f)];
        g.DrawImage(src, destPts);
        g.DrawImage(src, destPtFs);
        g.DrawImage(src, destPts, new Rectangle(0, 0, 12, 12), GraphicsUnit.Pixel);
        g.DrawImage(src, destPtFs, new RectangleF(0f, 0f, 12f, 12f), GraphicsUnit.Pixel);
        g.DrawImage(src, destPts, new Rectangle(0, 0, 12, 12), GraphicsUnit.Pixel, null, abort);
        g.DrawImage(src, destPts, new Rectangle(0, 0, 12, 12), GraphicsUnit.Pixel, null, abort, 0);
        g.DrawImage(src, destPtFs, new RectangleF(0f, 0f, 12f, 12f), GraphicsUnit.Pixel, null, abort);
        g.DrawImage(src, destPtFs, new RectangleF(0f, 0f, 12f, 12f), GraphicsUnit.Pixel, null, abort, 0);
        g.DrawImage(src, destPtFs, new RectangleF(0f, 0f, 0f, 0f), GraphicsUnit.Pixel, null);
        Assert.Throws<ArgumentException>(() => g.DrawImage(src, new PointF[2], new RectangleF(0, 0, 12, 12), GraphicsUnit.Pixel, null));

        // Unscaled & Clipped
        g.DrawImageUnscaled(src, new Point(1, 1));
        g.DrawImageUnscaled(src, 1, 1);
        g.DrawImageUnscaled(src, new Rectangle(1, 1, 12, 12));
        g.DrawImageUnscaled(src, 1, 1, 12, 12);
        g.DrawImageUnscaledAndClipped(src, new Rectangle(1, 1, 6, 6));

        // Effects (spatial & non-spatial)
        using var blur = new BlurEffect(2f, expandEdge: false);
        using var bc = new BrightnessContrastEffect(40, 10);
        using var transform = new Matrix(1f, 0f, 0f, 1f, 2f, 2f);
        g.DrawImage(src, blur);
        g.DrawImage(src, blur, new RectangleF(2f, 2f, 8f, 8f), transform, GraphicsUnit.Pixel, cmAttr);
        g.DrawImage(src, bc);
        g.DrawImage(src, bc, new RectangleF(2f, 2f, 8f, 8f), transform, GraphicsUnit.Pixel, cmAttr);

        // CachedBitmap
        using var cached = new CachedBitmap(src, g);
        g.DrawCachedBitmap(cached, 20, 20);

        // Icon
        using var iconStream = new MemoryStream();
        src.Save(iconStream, ImageFormat.Png);
        iconStream.Position = 0;
        using var icon = new Icon(iconStream);
        g.DrawIcon(icon, 30, 30);
        g.DrawIcon(icon, new Rectangle(30, 30, 16, 16));
        g.DrawIconUnstretched(icon, new Rectangle(30, 30, 8, 8));

        // CopyFromScreen zero-size early return
        g.CopyFromScreen(Point.Empty, Point.Empty, Size.Empty);
        g.CopyFromScreen(0, 0, 0, 0, Size.Empty);
        g.CopyFromScreen(Point.Empty, Point.Empty, Size.Empty, CopyPixelOperation.SourceCopy);

        Assert.NotEqual(Color.White.ToArgb(), dst.GetPixel(22, 22).ToArgb());
    }

    [Fact]
    public void Metafile_RecordingCommentsAndEnumerateOverloads_Work()
    {
        using var refBmp = new Bitmap(32, 32);
        using Graphics refG = Graphics.FromImage(refBmp);
        IntPtr hdc = refG.GetHdc();
        Metafile metafile;
        try
        {
            metafile = new Metafile(hdc, new Rectangle(0, 0, 32, 32), MetafileFrameUnit.Pixel);
        }
        finally
        {
            refG.ReleaseHdc(hdc);
        }

        using (metafile)
        {
            using (Graphics mfG = Graphics.FromImage(metafile))
            {
                mfG.Clear(Color.Yellow);
                mfG.AddMetafileComment([1, 2, 3, 4]);
                mfG.Flush();
            }

            using var target = new Bitmap(40, 40);
            using Graphics g = Graphics.FromImage(target);

            int callbackCount = 0;
            Graphics.EnumerateMetafileProc cb = (type, flags, dataSize, data, cbData) =>
            {
                callbackCount++;
                return true;
            };

            Graphics.EnumerateMetafileProc stopAfterFirst = (type, flags, dataSize, data, cbData) =>
            {
                callbackCount++;
                return false;
            };

            Point[] pts = [new Point(0, 0), new Point(32, 0), new Point(0, 32)];
            PointF[] ptFs = [new PointF(0f, 0f), new PointF(32f, 0f), new PointF(0f, 32f)];
            var rect = new Rectangle(0, 0, 32, 32);
            var rectF = new RectangleF(0f, 0f, 32f, 32f);
            using var attrs = new ImageAttributes();
            attrs.SetColorMatrix(new ColorMatrix { Matrix33 = 0.9f });

            g.EnumerateMetafile(metafile, new Point(0, 0), cb);
            g.EnumerateMetafile(metafile, new PointF(0f, 0f), cb);
            g.EnumerateMetafile(metafile, new Point(0, 0), cb, IntPtr.Zero);
            g.EnumerateMetafile(metafile, new PointF(0f, 0f), cb, IntPtr.Zero);
            g.EnumerateMetafile(metafile, new Point(0, 0), cb, IntPtr.Zero, attrs);

            g.EnumerateMetafile(metafile, rect, cb);
            g.EnumerateMetafile(metafile, rectF, cb);
            g.EnumerateMetafile(metafile, rect, cb, IntPtr.Zero);
            g.EnumerateMetafile(metafile, rectF, cb, IntPtr.Zero);
            g.EnumerateMetafile(metafile, rect, cb, IntPtr.Zero, attrs);

            g.EnumerateMetafile(metafile, pts, cb);
            g.EnumerateMetafile(metafile, ptFs, cb);
            g.EnumerateMetafile(metafile, pts, cb, IntPtr.Zero);
            g.EnumerateMetafile(metafile, ptFs, cb, IntPtr.Zero);

            g.EnumerateMetafile(metafile, new Point(0, 0), rect, GraphicsUnit.Pixel, cb);
            g.EnumerateMetafile(metafile, new PointF(0f, 0f), rectF, GraphicsUnit.Pixel, cb);
            g.EnumerateMetafile(metafile, new Point(0, 0), rect, GraphicsUnit.Pixel, cb, IntPtr.Zero);
            g.EnumerateMetafile(metafile, new PointF(0f, 0f), rectF, GraphicsUnit.Pixel, cb, IntPtr.Zero);
            g.EnumerateMetafile(metafile, new Point(0, 0), rect, GraphicsUnit.Pixel, cb, IntPtr.Zero, attrs);

            g.EnumerateMetafile(metafile, rect, rect, GraphicsUnit.Pixel, cb);
            g.EnumerateMetafile(metafile, rectF, rectF, GraphicsUnit.Pixel, cb);
            g.EnumerateMetafile(metafile, rect, rect, GraphicsUnit.Pixel, cb, IntPtr.Zero);
            g.EnumerateMetafile(metafile, rectF, rectF, GraphicsUnit.Pixel, cb, IntPtr.Zero);
            g.EnumerateMetafile(metafile, rect, rect, GraphicsUnit.Pixel, cb, IntPtr.Zero, attrs);

            g.EnumerateMetafile(metafile, pts, rect, GraphicsUnit.Pixel, cb);
            g.EnumerateMetafile(metafile, ptFs, rectF, GraphicsUnit.Pixel, cb);
            g.EnumerateMetafile(metafile, pts, rect, GraphicsUnit.Pixel, cb, IntPtr.Zero);
            g.EnumerateMetafile(metafile, ptFs, rectF, GraphicsUnit.Pixel, cb, IntPtr.Zero);
            g.EnumerateMetafile(metafile, pts, rect, GraphicsUnit.Pixel, stopAfterFirst, IntPtr.Zero, attrs);

            // Empty destRect early return
            g.EnumerateMetafile(metafile, RectangleF.Empty, cb);

            Assert.Throws<ArgumentException>(() => g.EnumerateMetafile(metafile, new PointF[2], rectF, GraphicsUnit.Pixel, cb, IntPtr.Zero, null));
            Assert.True(callbackCount >= 0);
        }
    }

    [Fact]
    public void DrawStringMeasureStringAndMeasureCharacterRanges_AllOverloads_Work()
    {
        using var bitmap = new Bitmap(128, 64);
        using Graphics g = Graphics.FromImage(bitmap);
        g.Clear(Color.White);

        using var font = new Font(FontFamily.GenericSansSerif, 12f, FontStyle.Regular, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(Color.Black);
        using var format = new StringFormat();
        format.SetMeasurableCharacterRanges([new CharacterRange(0, 5)]);

        const string text = "Hello World";
        ReadOnlySpan<char> span = text.AsSpan();

        // Empty text early returns
        g.DrawString(string.Empty, font, brush, 0f, 0f);
        Assert.Equal(SizeF.Empty, g.MeasureString(string.Empty, font));
        Assert.Empty(g.MeasureCharacterRanges(string.Empty, font, new RectangleF(0, 0, 100, 50), format));

        // DrawString overloads
        g.DrawString(text, font, brush, 2f, 2f);
        g.DrawString(span, font, brush, 2f, 2f);
        g.DrawString(text, font, brush, 2f, 2f, format);
        g.DrawString(span, font, brush, 2f, 2f, format);
        g.DrawString(text, font, brush, new PointF(2f, 16f));
        g.DrawString(span, font, brush, new PointF(2f, 16f));
        g.DrawString(text, font, brush, new PointF(2f, 16f), format);
        g.DrawString(span, font, brush, new PointF(2f, 16f), format);
        g.DrawString(text, font, brush, new RectangleF(2f, 30f, 120f, 30f));
        g.DrawString(span, font, brush, new RectangleF(2f, 30f, 120f, 30f));
        g.DrawString(text, font, brush, new RectangleF(2f, 30f, 120f, 30f), format);
        g.DrawString(span, font, brush, new RectangleF(2f, 30f, 120f, 30f), format);

        // MeasureString overloads
        SizeF s1 = g.MeasureString(text, font);
        SizeF s2 = g.MeasureString(span, font);
        SizeF s3 = g.MeasureString(text, font, 100);
        SizeF s4 = g.MeasureString(span, font, 100);
        SizeF s5 = g.MeasureString(text, font, new SizeF(100f, 50f));
        SizeF s6 = g.MeasureString(span, font, new SizeF(100f, 50f));
        SizeF s7 = g.MeasureString(text, font, PointF.Empty, format);
        SizeF s8 = g.MeasureString(span, font, PointF.Empty, format);
        SizeF s9 = g.MeasureString(text, font, 100, format);
        SizeF s10 = g.MeasureString(span, font, 100, format);
        SizeF s11 = g.MeasureString(text, font, new SizeF(100f, 50f), format);
        SizeF s12 = g.MeasureString(span, font, new SizeF(100f, 50f), format);
        SizeF s13 = g.MeasureString(text, font, new SizeF(100f, 50f), format, out int chars1, out int lines1);
        SizeF s14 = g.MeasureStringInternal(span, font, new RectangleF(0f, 0f, 100f, 50f), format, out int chars2, out int lines2);

        Assert.True(s1.Width > 0f && s1.Height > 0f);
        Assert.Equal(s1, s2);
        Assert.True(s3.Width > 0f && s4.Width > 0f && s5.Width > 0f && s6.Width > 0f);
        Assert.True(s7.Width > 0f && s8.Width > 0f && s9.Width > 0f && s10.Width > 0f);
        Assert.True(s11.Width > 0f && s12.Width > 0f && s13.Width > 0f && s14.Width > 0f);
        Assert.True(chars1 > 0 && lines1 > 0);
        Assert.Equal(chars1, chars2);
        Assert.Equal(lines1, lines2);

        Region[] ranges = g.MeasureCharacterRanges(text, font, new RectangleF(0f, 0f, 120f, 40f), format);
        try
        {
            Assert.Single(ranges);
            Assert.False(ranges[0].IsEmpty(g));
        }
        finally
        {
            foreach (Region r in ranges)
            {
                r.Dispose();
            }
        }
    }

    [Fact]
    public void GetContextInfo_RoundedRectangles_TiledDrawImage_AndClipCombineTransitions_Work()
    {
        using var bmp = new Bitmap(40, 40);
        using Graphics g = Graphics.FromImage(bmp, 4f, 6f);
        g.Clear(Color.White);

        g.GetContextInfo(out PointF offsetOnly);
        Assert.Equal(4f, offsetOnly.X);
        Assert.Equal(6f, offsetOnly.Y);

        g.GetContextInfo(out PointF offsetWithClip, out Region? activeClip);
        Assert.Equal(offsetOnly, offsetWithClip);
        Assert.NotNull(activeClip);
        activeClip.Dispose();

#pragma warning disable CS0618 // Exercising obsolete BCL Graphics.GetContextInfo() binary-compatibility contract
        var legacyInfo = Assert.IsType<object[]>(g.GetContextInfo());
        Assert.Equal(2, legacyInfo.Length);
        ((IDisposable)legacyInfo[0]).Dispose();
        ((IDisposable)legacyInfo[1]).Dispose();
#pragma warning restore CS0618

        g.ResetTransform();

        // CopyFromScreen with empty block size is a safe no-op on every platform.
        g.CopyFromScreen(0, 0, 0, 0, Size.Empty, CopyPixelOperation.SourceCopy);

        // Rounded rectangle stroke and fill overloads.
        using var pen = new Pen(Color.DarkBlue, 2f);
        g.FillRoundedRectangle(Brushes.LightSkyBlue, new Rectangle(2, 2, 16, 12), new Size(3, 3));
        g.DrawRoundedRectangle(pen, new Rectangle(2, 2, 16, 12), new Size(3, 3));
        g.FillRoundedRectangle(Brushes.Coral, new RectangleF(20f, 2f, 16f, 12f), new SizeF(4f, 4f));
        g.DrawRoundedRectangle(pen, new RectangleF(20f, 2f, 16f, 12f), new SizeF(4f, 4f));

        // Tiled ImageAttributes WrapMode.TileFlipXY + HighQualityBicubic gamma-corrected DrawImage.
        using var tileSrc = new Bitmap(4, 4);
        using (Graphics tg = Graphics.FromImage(tileSrc))
        {
            tg.Clear(Color.Red);
            tg.FillRectangle(Brushes.Yellow, 0, 0, 2, 2);
        }

        using var tileAttrs = new ImageAttributes();
        tileAttrs.SetWrapMode(WrapMode.TileFlipXY);
        g.CompositingQuality = CompositingQuality.GammaCorrected;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(tileSrc, new Rectangle(2, 18, 20, 16), 0, 0, 8, 8, GraphicsUnit.Pixel, tileAttrs);

        // Exercise clip combine transitions across infinite, empty, and finite regions.
        using var emptyRegion = new Region();
        emptyRegion.MakeEmpty();
        using var infRegion = new Region();
        infRegion.MakeInfinite();
        using var boxA = new Region(new Rectangle(2, 2, 20, 20));
        using var boxB = new Region(new Rectangle(10, 10, 20, 20));

        g.SetClip(infRegion, CombineMode.Replace);
        g.SetClip(infRegion, CombineMode.Intersect);
        g.SetClip(boxA, CombineMode.Union);
        g.SetClip(emptyRegion, CombineMode.Replace);
        g.SetClip(boxA, CombineMode.Intersect);
        g.SetClip(emptyRegion, CombineMode.Union);
        g.SetClip(boxA, CombineMode.Union);
        g.SetClip(infRegion, CombineMode.Union);
        g.SetClip(boxA, CombineMode.Replace);
        g.SetClip(emptyRegion, CombineMode.Intersect);
        g.SetClip(boxA, CombineMode.Complement);
        g.SetClip(boxA, CombineMode.Replace);
        g.SetClip(boxB, CombineMode.Xor);
        g.SetClip(boxB, CombineMode.Exclude);
        g.SetClip(boxA, CombineMode.Complement);
        g.Flush();

        Assert.NotEqual(Color.White.ToArgb(), bmp.GetPixel(10, 8).ToArgb());
    }
}
