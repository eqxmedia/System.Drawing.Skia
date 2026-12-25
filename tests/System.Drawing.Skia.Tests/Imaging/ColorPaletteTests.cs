using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Skia.Tests.Imaging;

public sealed class ColorPaletteTests
{
    [Fact]
    public void CustomColorsConstructor_ClonesArrayAndComputesFlags()
    {
        Color[] grays = [Color.Black, Color.Gray, Color.White];
        var grayPalette = new ColorPalette(grays);
        grays[0] = Color.Red;

        Assert.Equal(3, grayPalette.Entries.Length);
        Assert.Equal(Color.Black, grayPalette.Entries[0]);
        Assert.Equal((int)PaletteFlags.GrayScale, grayPalette.Flags);

        var alphaColorPalette = new ColorPalette([Color.FromArgb(128, 255, 0, 0), Color.Blue]);
        Assert.Equal((int)PaletteFlags.HasAlpha, alphaColorPalette.Flags);

        var opaqueColorPalette = new ColorPalette([Color.Red, Color.Green, Color.Blue]);
        Assert.Equal(0, opaqueColorPalette.Flags);

        Assert.Throws<ArgumentNullException>(() => new ColorPalette((Color[])null!));
    }

    [Theory]
    [InlineData(PaletteType.FixedBlackAndWhite, 2, (int)PaletteFlags.GrayScale)]
    [InlineData(PaletteType.FixedHalftone8, 8, (int)PaletteFlags.Halftone)]
    [InlineData(PaletteType.FixedHalftone27, 27, (int)PaletteFlags.Halftone)]
    [InlineData(PaletteType.FixedHalftone64, 64, (int)PaletteFlags.Halftone)]
    [InlineData(PaletteType.FixedHalftone125, 125, (int)PaletteFlags.Halftone)]
    [InlineData(PaletteType.FixedHalftone216, 216, (int)PaletteFlags.Halftone)]
    [InlineData(PaletteType.FixedHalftone252, 216, (int)PaletteFlags.Halftone)]
    [InlineData(PaletteType.FixedHalftone256, 216, (int)PaletteFlags.Halftone)]
    public void FixedPaletteConstructor_BuildsExpectedEntriesAndFlags(PaletteType type, int expectedCount, int expectedFlags)
    {
        var palette = new ColorPalette(type);

        Assert.Equal(expectedCount, palette.Entries.Length);
        Assert.Equal(expectedFlags, palette.Flags);
    }

    [Fact]
    public void CreateOptimalPalette_ExtractsDominantColorsAndRespectsTransparency()
    {
        using var bmp = new Bitmap(8, 8);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Red);
            using var blueBrush = new SolidBrush(Color.Blue);
            g.FillRectangle(blueBrush, 0, 0, 2, 8);
        }

        ColorPalette palette = ColorPalette.CreateOptimalPalette(4, useTransparentColor: true, bmp);

        Assert.Equal(4, palette.Entries.Length);
        Assert.Equal(Color.Transparent, palette.Entries[0]);
        Assert.Contains(palette.Entries, c => c.ToArgb() == Color.Red.ToArgb());
        Assert.Contains(palette.Entries, c => c.ToArgb() == Color.Blue.ToArgb());

        Assert.Throws<ArgumentNullException>(() => ColorPalette.CreateOptimalPalette(4, false, null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorPalette.CreateOptimalPalette(1, false, bmp));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorPalette.CreateOptimalPalette(257, false, bmp));
    }
}
