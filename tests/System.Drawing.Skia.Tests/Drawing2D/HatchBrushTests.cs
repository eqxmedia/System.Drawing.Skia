using System.Drawing;
using System.Drawing.Drawing2D;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Drawing2D;

public sealed class HatchBrushTests
{
    [Fact]
    public void Constructors_SetPropertiesCorrectly()
    {
        using var twoArg = new HatchBrush(HatchStyle.Horizontal, Color.Red);
        Assert.Equal(HatchStyle.Horizontal, twoArg.HatchStyle);
        Assert.Equal(Color.Red, twoArg.ForegroundColor);
        Assert.Equal(Color.FromArgb(255, 0, 0, 0), twoArg.BackgroundColor);
        Assert.False(twoArg.HasTranslucentColors);

        using var threeArg = new HatchBrush(HatchStyle.Cross, Color.Blue, Color.FromArgb(128, 255, 255, 0));
        Assert.Equal(HatchStyle.Cross, threeArg.HatchStyle);
        Assert.Equal(Color.Blue, threeArg.ForegroundColor);
        Assert.Equal(Color.FromArgb(128, 255, 255, 0), threeArg.BackgroundColor);
        Assert.True(threeArg.HasTranslucentColors);

        using var foreTranslucent = new HatchBrush(HatchStyle.Vertical, Color.FromArgb(100, 10, 20, 30), Color.White);
        Assert.True(foreTranslucent.HasTranslucentColors);
    }

    [Fact]
    public void Clone_CopiesStyleAndColors()
    {
        using var brush = new HatchBrush(HatchStyle.DiagonalCross, Color.Green, Color.Yellow);
        using var clone = (HatchBrush)brush.Clone();

        Assert.NotSame(brush, clone);
        Assert.Equal(brush.HatchStyle, clone.HatchStyle);
        Assert.Equal(brush.ForegroundColor, clone.ForegroundColor);
        Assert.Equal(brush.BackgroundColor, clone.BackgroundColor);
    }

    [Fact]
    public void CreateSKPaint_CreatesAndCachesShadersWithAndWithoutHalfPixelOffset()
    {
        using var brush = new HatchBrush(HatchStyle.Percent50, Color.Black, Color.White);

        using SKPaint paint1 = brush.CreateSKPaint();
        using SKPaint paint2 = brush.CreateSKPaint(compensateHalfPixel: false);
        using SKPaint paintOffset1 = brush.CreateSKPaint(compensateHalfPixel: true);
        using SKPaint paintOffset2 = brush.CreateSKPaint(compensateHalfPixel: true);

        Assert.NotNull(paint1.Shader);
        Assert.Equal(SKPaintStyle.Fill, paint1.Style);
        Assert.False(paint1.IsAntialias);
        Assert.Same(paint1.Shader, paint2.Shader);
        Assert.NotSame(paint1.Shader, paintOffset1.Shader);
        Assert.Same(paintOffset1.Shader, paintOffset2.Shader);
    }

    [Fact]
    public void FillRectangle_RendersHatchPattern()
    {
        using var bmp = new Bitmap(16, 16);
        using Graphics g = Graphics.FromImage(bmp);
        using var brush = new HatchBrush(HatchStyle.Horizontal, Color.Red, Color.Blue);

        g.FillRectangle(brush, 0, 0, 16, 16);

        Assert.Equal(Color.Red.ToArgb(), bmp.GetPixel(0, 0).ToArgb());
        Assert.Equal(Color.Blue.ToArgb(), bmp.GetPixel(0, 1).ToArgb());
    }
}
