using System.Drawing;
using System.Drawing.Drawing2D;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Drawing2D;

public sealed class LinearGradientBrushTests
{
    [Fact]
    public void PointConstructors_InitializeRectangleAndColors()
    {
        using var brushF = new LinearGradientBrush(new PointF(10f, 20f), new PointF(50f, 60f), Color.Red, Color.Blue);
        Assert.Equal(new RectangleF(10f, 20f, 40f, 40f), brushF.Rectangle);
        Assert.Equal(new[] { Color.Red, Color.Blue }, brushF.LinearColors);
        Assert.Equal(WrapMode.Tile, brushF.WrapMode);
        Assert.False(brushF.GammaCorrection);
        Assert.False(brushF.HasTranslucentColors);

        using var brushI = new LinearGradientBrush(new Point(0, 0), new Point(20, 10), Color.FromArgb(128, 255, 0, 0), Color.Green);
        Assert.Equal(new RectangleF(0f, 0f, 20f, 10f), brushI.Rectangle);
        Assert.True(brushI.HasTranslucentColors);
    }

    [Theory]
    [InlineData(LinearGradientMode.Horizontal)]
    [InlineData(LinearGradientMode.Vertical)]
    [InlineData(LinearGradientMode.ForwardDiagonal)]
    [InlineData(LinearGradientMode.BackwardDiagonal)]
    public void ModeConstructors_SupportAllModes(LinearGradientMode mode)
    {
        using var brushF = new LinearGradientBrush(new RectangleF(0f, 0f, 20f, 10f), Color.Black, Color.White, mode);
        using var brushI = new LinearGradientBrush(new Rectangle(0, 0, 20, 10), Color.Black, Color.White, mode);

        Assert.Equal(new RectangleF(0f, 0f, 20f, 10f), brushF.Rectangle);
        Assert.Equal(new RectangleF(0f, 0f, 20f, 10f), brushI.Rectangle);
    }

    [Fact]
    public void AngleConstructorsAndValidation_WorkCorrectly()
    {
        using var b1 = new LinearGradientBrush(new RectangleF(0f, 0f, 20f, 10f), Color.Red, Color.Blue, 30f);
        using var b2 = new LinearGradientBrush(new RectangleF(0f, 0f, 20f, 10f), Color.Red, Color.Blue, 30f, isAngleScaleable: true);
        using var b3 = new LinearGradientBrush(new Rectangle(0, 0, 20, 10), Color.Red, Color.Blue, 45f);
        using var b4 = new LinearGradientBrush(new Rectangle(0, 0, 20, 10), Color.Red, Color.Blue, 45f, isAngleScaleable: true);

        Assert.Equal(new RectangleF(0f, 0f, 20f, 10f), b1.Rectangle);
        Assert.Equal(new RectangleF(0f, 0f, 20f, 10f), b2.Rectangle);
        Assert.Equal(new RectangleF(0f, 0f, 20f, 10f), b3.Rectangle);
        Assert.Equal(new RectangleF(0f, 0f, 20f, 10f), b4.Rectangle);

        Assert.Throws<ArgumentException>(() => new LinearGradientBrush(new RectangleF(0f, 0f, 0f, 10f), Color.Red, Color.Blue, 0f));
        Assert.Throws<ArgumentException>(() => new LinearGradientBrush(new RectangleF(0f, 0f, 10f, 0f), Color.Red, Color.Blue, 0f));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LinearGradientBrush(new RectangleF(0f, 0f, 10f, 10f), Color.Red, Color.Blue, (LinearGradientMode)99));
    }

    [Fact]
    public void PropertiesBlendInterpolationColorsAndShapes_WorkCorrectly()
    {
        using var brush = new LinearGradientBrush(new RectangleF(0f, 0f, 100f, 20f), Color.Red, Color.Blue, 0f);

        brush.LinearColors = [Color.Yellow, Color.Cyan];
        Assert.Equal(new[] { Color.Yellow, Color.Cyan }, brush.LinearColors);
        Assert.Throws<ArgumentNullException>(() => brush.LinearColors = null!);
        Assert.Throws<ArgumentException>(() => brush.LinearColors = [Color.Red]);

        brush.GammaCorrection = true;
        Assert.True(brush.GammaCorrection);
        brush.WrapMode = WrapMode.TileFlipX;
        Assert.Equal(WrapMode.TileFlipX, brush.WrapMode);

        // Default Blend and InterpolationColors return single-element objects.
        Assert.Single(brush.Blend.Factors);
        Assert.Single(brush.InterpolationColors.Colors);

        // Set Blend clears InterpolationColors and vice versa.
        var blend = new Blend(2) { Factors = [0f, 1f], Positions = [0f, 1f] };
        brush.Blend = blend;
        Assert.Same(blend, brush.Blend);

        var cb = new ColorBlend(3)
        {
            Colors = [Color.Red, Color.FromArgb(128, 0, 255, 0), Color.Blue],
            Positions = [0f, 0.5f, 1f],
        };
        brush.InterpolationColors = cb;
        Assert.Same(cb, brush.InterpolationColors);
        Assert.True(brush.HasTranslucentColors);

        brush.InterpolationColors = new ColorBlend(2)
        {
            Colors = [Color.Red, Color.Blue],
            Positions = [0f, 1f],
        };
        Assert.False(brush.HasTranslucentColors);

        brush.SetSigmaBellShape(0.5f);
        Assert.Equal(17, brush.Blend.Factors.Length);

        brush.SetSigmaBellShape(0.5f, 0.8f);
        Assert.Equal(17, brush.Blend.Factors.Length);

        brush.SetBlendTriangularShape(0.5f);
        Assert.Equal(3, brush.Blend.Factors.Length);

        brush.SetBlendTriangularShape(0.25f, 0.9f);
        Assert.Equal(0.9f, brush.Blend.Factors[1]);

        Assert.Throws<ArgumentNullException>(() => brush.Blend = null!);
        Assert.Throws<ArgumentNullException>(() => brush.InterpolationColors = null!);
    }

    [Fact]
    public void TransformMethods_ModifyAndResetLocalMatrix()
    {
        using var brush = new LinearGradientBrush(new RectangleF(0f, 0f, 20f, 20f), Color.Red, Color.Blue, 0f);

        brush.TranslateTransform(5f, 10f);
        brush.TranslateTransform(1f, 2f, MatrixOrder.Append);
        brush.ScaleTransform(2f, 2f);
        brush.ScaleTransform(0.5f, 0.5f, MatrixOrder.Append);
        brush.RotateTransform(45f);
        brush.RotateTransform(-45f, MatrixOrder.Append);

        using var m = new Matrix();
        m.Translate(3f, 4f);
        brush.MultiplyTransform(m);
        brush.MultiplyTransform(m, MatrixOrder.Append);

        using Matrix current = brush.Transform;
        Assert.False(current.IsIdentity);

        brush.Transform = m;
        using Matrix assigned = brush.Transform;
        Assert.Equal(3f, assigned.OffsetX);
        Assert.Equal(4f, assigned.OffsetY);

        brush.ResetTransform();
        using Matrix reset = brush.Transform;
        Assert.True(reset.IsIdentity);

        Assert.Throws<ArgumentNullException>(() => brush.Transform = null!);
    }

    [Fact]
    public void CloneAndCreateSKPaint_PreserveSettingsAndRenderGradient()
    {
        using var brush = new LinearGradientBrush(new RectangleF(0f, 0f, 20f, 10f), Color.Red, Color.Blue, LinearGradientMode.Horizontal)
        {
            GammaCorrection = true,
            WrapMode = WrapMode.TileFlipXY,
        };
        brush.SetBlendTriangularShape(0.5f, 1f);

        using var cloneWithBlend = (LinearGradientBrush)brush.Clone();
        Assert.NotSame(brush, cloneWithBlend);
        Assert.Equal(brush.GammaCorrection, cloneWithBlend.GammaCorrection);
        Assert.Equal(brush.WrapMode, cloneWithBlend.WrapMode);
        Assert.Equal(brush.Blend.Factors, cloneWithBlend.Blend.Factors);

        brush.InterpolationColors = new ColorBlend(2)
        {
            Colors = [Color.Red, Color.Blue],
            Positions = [0f, 1f],
        };
        using var cloneWithColorBlend = (LinearGradientBrush)brush.Clone();
        Assert.Equal(2, cloneWithColorBlend.InterpolationColors.Colors.Length);

        using SKPaint paint = brush.CreateSKPaint();
        Assert.NotNull(paint.Shader);
        Assert.Equal(SKPaintStyle.Fill, paint.Style);

        using var bmp = new Bitmap(20, 10);
        using Graphics g = Graphics.FromImage(bmp);
        g.FillRectangle(brush, 0, 0, 20, 10);
        Color left = bmp.GetPixel(1, 5);
        Color right = bmp.GetPixel(18, 5);
        Assert.True(left.R > left.B);
        Assert.True(right.B > right.R);
    }
}
