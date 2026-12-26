using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Internals;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class GraphicsPaintCacheTests
{
    [Fact]
    public void AcquireFillPaint_SolidBrush_ReusesAndUpdatesState()
    {
        using var cache = new GraphicsPaintCache();
        using var brush = new SolidBrush(Color.Red);

        SKPaint p1 = cache.AcquireFillPaint(brush, isAntialias: false, compensateHalfPixel: false, CompositingMode.SourceOver, gammaCompositingEnabled: false, allowGammaCompositing: true, out bool owns1);
        Assert.False(owns1);
        Assert.Equal(Color.Red.ToSKColor(), p1.Color);
        Assert.False(p1.IsAntialias);
        Assert.Equal(SKBlendMode.SrcOver, p1.BlendMode);

        // Reuse with different color, antialias, and SourceCopy
        brush.Color = Color.FromArgb(128, 0, 255, 0);
        SKPaint p2 = cache.AcquireFillPaint(brush, isAntialias: true, compensateHalfPixel: false, CompositingMode.SourceCopy, gammaCompositingEnabled: true, allowGammaCompositing: true, out bool owns2);
        Assert.False(owns2);
        Assert.Same(p1, p2);
        Assert.Equal(brush.Color.ToSKColor(), p2.Color);
        Assert.True(p2.IsAntialias);
        Assert.Equal(SKBlendMode.Src, p2.BlendMode);

        // Switch to gamma compositing (SourceOver + translucent + gamma enabled)
        SKPaint p3 = cache.AcquireFillPaint(brush, isAntialias: true, compensateHalfPixel: false, CompositingMode.SourceOver, gammaCompositingEnabled: true, allowGammaCompositing: true, out bool owns3);
        Assert.False(owns3);
        Assert.Same(p1, p3);
        Assert.NotNull(p3.Blender);

        // Switch back from gamma to standard SourceOver
        SKPaint p4 = cache.AcquireFillPaint(brush, isAntialias: true, compensateHalfPixel: false, CompositingMode.SourceOver, gammaCompositingEnabled: false, allowGammaCompositing: true, out bool owns4);
        Assert.False(owns4);
        Assert.Same(p1, p4);
        Assert.Null(p4.Blender);
        Assert.Equal(SKBlendMode.SrcOver, p4.BlendMode);
    }

    [Fact]
    public void AcquireFillPaint_InitialGammaAndNonSolidBrushes_Work()
    {
        using var cache = new GraphicsPaintCache();
        using var translucentSolid = new SolidBrush(Color.FromArgb(128, 10, 20, 30));

        SKPaint initialGamma = cache.AcquireFillPaint(translucentSolid, isAntialias: true, compensateHalfPixel: false, CompositingMode.SourceOver, gammaCompositingEnabled: true, allowGammaCompositing: true, out bool ownsSolid);
        Assert.False(ownsSolid);
        Assert.NotNull(initialGamma.Blender);

        using var hatch = new HatchBrush(HatchStyle.Horizontal, Color.Red, Color.White);
        SKPaint hatchPaint = cache.AcquireFillPaint(hatch, isAntialias: true, compensateHalfPixel: true, CompositingMode.SourceCopy, gammaCompositingEnabled: false, allowGammaCompositing: true, out bool ownsHatch);
        Assert.False(ownsHatch);
        Assert.NotNull(hatchPaint.Shader);
        Assert.Equal(SKBlendMode.Src, hatchPaint.BlendMode);

        using var bmp = new Bitmap(4, 4);
        using var texture = new TextureBrush(bmp);
        using SKPaint texPaint = cache.AcquireFillPaint(texture, isAntialias: false, compensateHalfPixel: true, CompositingMode.SourceOver, gammaCompositingEnabled: false, allowGammaCompositing: true, out bool ownsTex);
        Assert.True(ownsTex);
        Assert.NotNull(texPaint.Shader);

        using var grad = new LinearGradientBrush(new Point(0, 0), new Point(10, 0), Color.FromArgb(128, 255, 0, 0), Color.FromArgb(128, 0, 0, 255));
        SKPaint gradPaint = cache.AcquireFillPaint(grad, isAntialias: true, compensateHalfPixel: false, CompositingMode.SourceOver, gammaCompositingEnabled: true, allowGammaCompositing: true, out bool ownsGrad);
        Assert.False(ownsGrad);
        Assert.Same(hatchPaint, gradPaint);
        Assert.NotNull(gradPaint.Shader);
        Assert.NotNull(gradPaint.Blender);

        // Switching back to non-gamma SourceOver clears Blender on the reusable shader fill paint.
        SKPaint gradStandard = cache.AcquireFillPaint(grad, isAntialias: false, compensateHalfPixel: false, CompositingMode.SourceOver, gammaCompositingEnabled: false, allowGammaCompositing: true, out bool ownsGradStandard);
        Assert.False(ownsGradStandard);
        Assert.Same(gradPaint, gradStandard);
        Assert.Null(gradStandard.Blender);
        Assert.Equal(SKBlendMode.SrcOver, gradStandard.BlendMode);
    }

    [Fact]
    public void AcquireStrokePaint_SolidPen_ReusesAndUpdatesAllProperties()
    {
        using var cache = new GraphicsPaintCache();
        using var pen = new Pen(Color.Black, 2f);

        SKPaint p1 = cache.AcquireStrokePaint(pen, antialias: false, deviceScale: 1f, CompositingMode.SourceOver, gammaCompositingEnabled: false, out bool owns1);
        Assert.False(owns1);
        Assert.Equal(SKPaintStyle.Stroke, p1.Style);
        Assert.Equal(2f, p1.StrokeWidth);

        // Mutate every cached stroke attribute
        pen.Color = Color.FromArgb(128, 200, 100, 50);
        pen.Width = 5f;
        pen.StartCap = LineCap.Round;
        pen.LineJoin = LineJoin.Bevel;
        pen.MiterLimit = 4f;
        pen.DashStyle = DashStyle.Dash;

        SKPaint p2 = cache.AcquireStrokePaint(pen, antialias: true, deviceScale: 1f, CompositingMode.SourceOver, gammaCompositingEnabled: true, out bool owns2);
        Assert.False(owns2);
        Assert.Same(p1, p2);
        Assert.Equal(pen.Color.ToSKColor(), p2.Color);
        Assert.Equal(5f, p2.StrokeWidth);
        Assert.True(p2.IsAntialias);
        Assert.Equal(SKStrokeCap.Round, p2.StrokeCap);
        Assert.Equal(SKStrokeJoin.Bevel, p2.StrokeJoin);
        Assert.Equal(4f, p2.StrokeMiter);
        Assert.NotNull(p2.PathEffect);
        Assert.NotNull(p2.Blender);

        // Switch to SourceCopy
        SKPaint p3 = cache.AcquireStrokePaint(pen, antialias: true, deviceScale: 1f, CompositingMode.SourceCopy, gammaCompositingEnabled: true, out bool owns3);
        Assert.False(owns3);
        Assert.Same(p1, p3);
        Assert.Equal(SKBlendMode.Src, p3.BlendMode);
    }

    [Fact]
    public void AcquireStrokePaint_InitialGammaAndNonSolidPen_Work()
    {
        using var cache = new GraphicsPaintCache();
        using var translucentPen = new Pen(Color.FromArgb(128, 0, 0, 255), 3f);

        SKPaint p1 = cache.AcquireStrokePaint(translucentPen, antialias: true, deviceScale: 1f, CompositingMode.SourceOver, gammaCompositingEnabled: true, out bool owns1);
        Assert.False(owns1);
        Assert.NotNull(p1.Blender);

        using var grad = new LinearGradientBrush(new Point(0, 0), new Point(10, 0), Color.FromArgb(128, 255, 0, 0), Color.Blue);
        using var gradPen = new Pen(grad, 3f);

        using SKPaint p2 = cache.AcquireStrokePaint(gradPen, antialias: true, deviceScale: 1f, CompositingMode.SourceOver, gammaCompositingEnabled: true, out bool owns2);
        Assert.True(owns2);
        Assert.NotNull(p2.Blender);

        using SKPaint p3 = cache.AcquireStrokePaint(gradPen, antialias: true, deviceScale: 1f, CompositingMode.SourceCopy, gammaCompositingEnabled: false, out bool owns3);
        Assert.True(owns3);
        Assert.Equal(SKBlendMode.Src, p3.BlendMode);
    }
}
