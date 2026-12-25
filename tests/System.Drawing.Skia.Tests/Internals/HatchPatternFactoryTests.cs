using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Internals;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class HatchPatternFactoryTests
{
    [Fact]
    public void CreateTile_SupportsAll53HatchStyles()
    {
        for (int i = 0; i <= 52; i++)
        {
            var style = (HatchStyle)i;
            using SKBitmap tile = HatchPatternFactory.CreateTile(style, Color.White, Color.Black);
            Assert.Equal(8, tile.Width);
            Assert.Equal(8, tile.Height);
            Assert.Equal(SKColorType.Bgra8888, tile.ColorType);
            Assert.Equal(SKAlphaType.Premul, tile.AlphaType);
        }
    }

    [Fact]
    public void CreateTile_HorizontalAndVertical_MatchExpectedBitmasks()
    {
        using SKBitmap horizontal = HatchPatternFactory.CreateTile(HatchStyle.Horizontal, Color.Red, Color.Blue);
        Assert.Equal(new SKColor(255, 0, 0, 255), horizontal.GetPixel(0, 0));
        Assert.Equal(new SKColor(255, 0, 0, 255), horizontal.GetPixel(7, 0));
        Assert.Equal(new SKColor(0, 0, 255, 255), horizontal.GetPixel(0, 1));

        using SKBitmap vertical = HatchPatternFactory.CreateTile(HatchStyle.Vertical, Color.Red, Color.Blue);
        Assert.Equal(new SKColor(255, 0, 0, 255), vertical.GetPixel(0, 0));
        Assert.Equal(new SKColor(255, 0, 0, 255), vertical.GetPixel(0, 7));
        Assert.Equal(new SKColor(0, 0, 255, 255), vertical.GetPixel(1, 0));
    }

    [Fact]
    public void CreateTile_AntialiasedDiagonals_ProduceCenterEdgeAndBackgroundPixels()
    {
        using SKBitmap fwd = HatchPatternFactory.CreateTile(HatchStyle.ForwardDiagonal, Color.White, Color.Black);
        SKColor fwdCenter = fwd.GetPixel(0, 0);
        SKColor fwdEdge = fwd.GetPixel(1, 0);
        SKColor fwdBack = fwd.GetPixel(3, 0);
        Assert.True(fwdCenter.Red > fwdEdge.Red);
        Assert.True(fwdEdge.Red > fwdBack.Red);
        Assert.Equal((byte)0, fwdBack.Red);

        using SKBitmap bwd = HatchPatternFactory.CreateTile(HatchStyle.BackwardDiagonal, Color.White, Color.Black);
        SKColor bwdCenter = bwd.GetPixel(7, 0);
        SKColor bwdEdge = bwd.GetPixel(6, 0);
        SKColor bwdBack = bwd.GetPixel(3, 0);
        Assert.True(bwdCenter.Red > bwdEdge.Red);
        Assert.True(bwdEdge.Red > bwdBack.Red);
        Assert.Equal((byte)0, bwdBack.Red);

        using SKBitmap cross = HatchPatternFactory.CreateTile(HatchStyle.DiagonalCross, Color.White, Color.Black);
        Assert.True(cross.GetPixel(0, 0).Red > 200);
        Assert.True(cross.GetPixel(7, 0).Red > 200);
        Assert.Equal((byte)0, cross.GetPixel(3, 0).Red);
    }

    [Fact]
    public void CreateTile_HandlesTranslucentColorsAndOutOfRangeStyle()
    {
        Color fore = Color.FromArgb(128, 200, 100, 50);
        Color back = Color.FromArgb(64, 10, 20, 30);

        using SKBitmap translucent = HatchPatternFactory.CreateTile(HatchStyle.Horizontal, fore, back);
        Assert.Equal((byte)128, translucent.GetPixel(0, 0).Alpha);
        Assert.Equal((byte)64, translucent.GetPixel(0, 1).Alpha);

        // Out-of-range style falls back to Horizontal mask.
        using SKBitmap fallback = HatchPatternFactory.CreateTile((HatchStyle)999, Color.Red, Color.Blue);
        Assert.Equal(new SKColor(255, 0, 0, 255), fallback.GetPixel(0, 0));
        Assert.Equal(new SKColor(0, 0, 255, 255), fallback.GetPixel(0, 1));
    }
}
