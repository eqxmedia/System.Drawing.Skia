using System.Drawing.Imaging;
using System.Drawing.Imaging.Effects;
using Xunit;

namespace System.Drawing.Skia.Tests.Imaging.Effects;

public sealed class EffectTests
{
    [Fact]
    public void BlurEffect_BlursEdgesAndValidatesParameters()
    {
        Assert.Throws<ArgumentException>(() => new BlurEffect(-1f, false));
        Assert.Throws<ArgumentException>(() => new BlurEffect(257f, false));
        Assert.Throws<ArgumentException>(() => new BlurEffect(float.NaN, false));

        using var noop = new BlurEffect(0f, false);
        Assert.Equal(0f, noop.Radius);
        Assert.False(noop.ExpandEdge);

        using var bmp = CreateSplitBitmap(16, 8, Color.Black, Color.White);
        using var blur = new BlurEffect(4f, expandEdge: true);
        Assert.Equal(4f, blur.Radius);
        Assert.True(blur.ExpandEdge);

        bmp.ApplyEffect(blur);

        // Pixels across the vertical boundary (x=7..8) should now be softened into intermediate gray.
        Color boundaryPixel = bmp.GetPixel(7, 4);
        Assert.InRange(boundaryPixel.R, 10, 245);
    }

    [Fact]
    public void SharpenEffect_EnhancesEdgeContrastAndValidatesParameters()
    {
        Assert.Throws<ArgumentException>(() => new SharpenEffect(-1f, 50f));
        Assert.Throws<ArgumentException>(() => new SharpenEffect(257f, 50f));
        Assert.Throws<ArgumentException>(() => new SharpenEffect(5f, -1f));
        Assert.Throws<ArgumentException>(() => new SharpenEffect(5f, 101f));

        using var bmp = CreateSplitBitmap(16, 8, Color.FromArgb(255, 80, 80, 80), Color.FromArgb(255, 180, 180, 180));
        using var sharpen = new SharpenEffect(3f, 80f);
        Assert.Equal(3f, sharpen.Radius);
        Assert.Equal(80f, sharpen.Amount);

        bmp.ApplyEffect(sharpen);

        Assert.True(bmp.GetPixel(7, 4).R < 80);
        Assert.True(bmp.GetPixel(8, 4).R > 180);

        using var noop = new SharpenEffect(3f, 0f);
        bmp.ApplyEffect(noop);
    }

    [Fact]
    public void BrightnessContrastEffect_AdjustsPixelsAndValidatesParameters()
    {
        Assert.Throws<ArgumentException>(() => new BrightnessContrastEffect(-256, 0));
        Assert.Throws<ArgumentException>(() => new BrightnessContrastEffect(256, 0));
        Assert.Throws<ArgumentException>(() => new BrightnessContrastEffect(0, -101));
        Assert.Throws<ArgumentException>(() => new BrightnessContrastEffect(0, 101));

        using var bmp = CreateSolidBitmap(4, 4, Color.FromArgb(255, 100, 100, 100));
        using var brighten = new BrightnessContrastEffect(60, 20);
        Assert.Equal(60, brighten.BrightnessLevel);
        Assert.Equal(20, brighten.ContrastLevel);
        bmp.ApplyEffect(brighten);
        Assert.True(bmp.GetPixel(2, 2).R > 120);

        using var bmpMaxContrast = CreateSplitBitmap(4, 4, Color.FromArgb(255, 60, 60, 60), Color.FromArgb(255, 200, 200, 200));
        using var maxContrast = new BrightnessContrastEffect(0, 100);
        bmpMaxContrast.ApplyEffect(maxContrast);
        Assert.Equal(0, bmpMaxContrast.GetPixel(0, 0).R);
        Assert.Equal(255, bmpMaxContrast.GetPixel(3, 0).R);

        using var noop = new BrightnessContrastEffect(0, 0);
        bmpMaxContrast.ApplyEffect(noop);
    }

    [Fact]
    public void ColorBalanceEffect_ScalesChannelsAndValidatesParameters()
    {
        Assert.Throws<ArgumentException>(() => new ColorBalanceEffect(-101, 0, 0));
        Assert.Throws<ArgumentException>(() => new ColorBalanceEffect(0, 101, 0));
        Assert.Throws<ArgumentException>(() => new ColorBalanceEffect(0, 0, -101));

        using var bmp = CreateSolidBitmap(4, 4, Color.FromArgb(255, 100, 100, 100));
        using var balance = new ColorBalanceEffect(50, 0, -50);
        Assert.Equal(50, balance.CyanRed);
        Assert.Equal(0, balance.MagentaGreen);
        Assert.Equal(-50, balance.YellowBlue);

        bmp.ApplyEffect(balance);
        Color px = bmp.GetPixel(1, 1);

        Assert.InRange(px.R, 145, 155);
        Assert.InRange(px.G, 95, 105);
        Assert.InRange(px.B, 45, 55);
    }

    [Fact]
    public void ColorLookupTableEffect_AppliesChannelTablesAndValidatesLengths()
    {
        byte[] identity = new byte[256];
        byte[] inverted = new byte[256];
        for (int i = 0; i < 256; i++)
        {
            identity[i] = (byte)i;
            inverted[i] = (byte)(255 - i);
        }

        Assert.Throws<ArgumentNullException>(() => new ColorLookupTableEffect(null!, identity, identity, identity));
        Assert.Throws<ArgumentException>(() => new ColorLookupTableEffect(new byte[10], identity, identity, identity));
        Assert.Throws<ArgumentException>(() => new ColorLookupTableEffect(identity, new byte[10], identity, identity));
        Assert.Throws<ArgumentException>(() => new ColorLookupTableEffect(identity, identity, new byte[10], identity));
        Assert.Throws<ArgumentException>(() => new ColorLookupTableEffect(identity, identity, identity, new byte[10]));

        using var effect = new ColorLookupTableEffect(inverted, identity, identity, identity);
        Assert.Equal(255, effect.RedLookupTable.Span[0]);
        Assert.Equal(0, effect.GreenLookupTable.Span[0]);
        Assert.Equal(0, effect.BlueLookupTable.Span[0]);
        Assert.Equal(255, effect.AlphaLookupTable.Span[255]);

        using var bmp = CreateSolidBitmap(4, 4, Color.FromArgb(255, 200, 100, 50));
        bmp.ApplyEffect(effect);
        Color px = bmp.GetPixel(1, 1);

        Assert.InRange(px.R, 50, 60);
        Assert.InRange(px.G, 95, 105);
        Assert.InRange(px.B, 45, 55);
    }

    [Fact]
    public void MatrixBasedEffects_TransformColorsAsExpected()
    {
        Assert.Throws<ArgumentNullException>(() => new ColorMatrixEffect(null!));

        var swapMatrix = new ColorMatrix(
        [
            [0f, 0f, 1f, 0f, 0f],
            [0f, 1f, 0f, 0f, 0f],
            [1f, 0f, 0f, 0f, 0f],
            [0f, 0f, 0f, 1f, 0f],
            [0f, 0f, 0f, 0f, 1f],
        ]);
        using var matrixBmp = CreateSolidBitmap(4, 4, Color.FromArgb(255, 200, 40, 20));
        using var matrixEffect = new ColorMatrixEffect(swapMatrix);
        Assert.Same(swapMatrix, matrixEffect.Matrix);
        matrixBmp.ApplyEffect(matrixEffect);
        Assert.InRange(matrixBmp.GetPixel(1, 1).R, 15, 25);
        Assert.InRange(matrixBmp.GetPixel(1, 1).B, 195, 205);

        using var grayBmp = CreateSolidBitmap(4, 4, Color.FromArgb(255, 200, 40, 20));
        using var gray = new GrayScaleEffect();
        grayBmp.ApplyEffect(gray);
        Color gpx = grayBmp.GetPixel(1, 1);
        Assert.Equal(gpx.R, gpx.G);
        Assert.Equal(gpx.G, gpx.B);

        using var invertBmp = CreateSolidBitmap(4, 4, Color.FromArgb(255, 200, 100, 50));
        using var invert = new InvertEffect();
        invertBmp.ApplyEffect(invert);
        Color ipx = invertBmp.GetPixel(1, 1);
        Assert.InRange(ipx.R, 50, 60);
        Assert.InRange(ipx.G, 150, 160);
        Assert.InRange(ipx.B, 200, 210);

        using var sepiaBmp = CreateSolidBitmap(4, 4, Color.FromArgb(255, 120, 120, 120));
        using var sepia = new SepiaEffect();
        sepiaBmp.ApplyEffect(sepia);
        Color spx = sepiaBmp.GetPixel(1, 1);
        Assert.True(spx.R > spx.B);

        using var vividBmp = CreateSolidBitmap(4, 4, Color.FromArgb(255, 180, 100, 100));
        using var vivid = new VividEffect();
        vividBmp.ApplyEffect(vivid);
        Color vpx = vividBmp.GetPixel(1, 1);
        Assert.True(vpx.R > 180);
        Assert.True(vpx.G < 100);
    }

    [Fact]
    public void LevelsEffect_AdjustsLevelsAndValidatesParameters()
    {
        Assert.Throws<ArgumentException>(() => new LevelsEffect(-1, 0, 0));
        Assert.Throws<ArgumentException>(() => new LevelsEffect(101, 0, 0));
        Assert.Throws<ArgumentException>(() => new LevelsEffect(100, -101, 0));
        Assert.Throws<ArgumentException>(() => new LevelsEffect(100, 101, 0));
        Assert.Throws<ArgumentException>(() => new LevelsEffect(100, 0, -1));
        Assert.Throws<ArgumentException>(() => new LevelsEffect(100, 0, 101));

        using var bmp = CreateSolidBitmap(4, 4, Color.FromArgb(255, 128, 128, 128));
        using var levels = new LevelsEffect(90, 40, 10);
        Assert.Equal(90, levels.Highlight);
        Assert.Equal(40, levels.Midtone);
        Assert.Equal(10, levels.Shadow);

        bmp.ApplyEffect(levels);
        Assert.True(bmp.GetPixel(1, 1).R > 140);

        using var noop = new LevelsEffect(100, 0, 0);
        bmp.ApplyEffect(noop);
    }

    [Fact]
    public void TintEffect_AppliesTintAndValidatesParameters()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TintEffect(-1, 50));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TintEffect(361, 50));
        Assert.Throws<ArgumentException>(() => new TintEffect(120, -101));
        Assert.Throws<ArgumentException>(() => new TintEffect(120, 101));

        using var wrapped = new TintEffect(360, 0);
        Assert.Equal(0, wrapped.Hue);
        Assert.Equal(0, wrapped.Amount);

        using var whiteColorTint = new TintEffect(Color.White, 50);
        Assert.Equal(0, whiteColorTint.Amount);

        using var bmp = CreateSolidBitmap(4, 4, Color.FromArgb(255, 128, 128, 128));
        using var redTint = new TintEffect(Color.Red, 80);
        bmp.ApplyEffect(redTint);
        Color px = bmp.GetPixel(1, 1);
        Assert.True(px.R > px.B);
    }

    [Fact]
    public void ColorCurveEffects_AdjustTargetedChannelsAndValidateParameters()
    {
        Assert.Throws<ArgumentException>(() => new ExposureCurveEffect(CurveChannel.All, 300));
        Assert.Throws<ArgumentException>(() => new DensityCurveEffect(CurveChannel.All, -300));
        Assert.Throws<ArgumentException>(() => new ContrastCurveEffect(CurveChannel.All, 101));
        Assert.Throws<ArgumentException>(() => new HighlightCurveEffect(CurveChannel.All, -101));
        Assert.Throws<ArgumentException>(() => new ShadowCurveEffect(CurveChannel.All, 101));
        Assert.Throws<ArgumentException>(() => new MidtoneCurveEffect(CurveChannel.All, -101));
        Assert.Throws<ArgumentOutOfRangeException>(() => new WhiteSaturationCurveEffect(CurveChannel.All, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BlackSaturationCurveEffect(CurveChannel.All, 255));

        using var expBmp = CreateSolidBitmap(4, 4, Color.FromArgb(255, 100, 100, 100));
        using var exp = new ExposureCurveEffect(CurveChannel.Red, 50);
        Assert.Equal(CurveChannel.Red, exp.Channel);
        Assert.Equal(50, exp.Exposure);
        expBmp.ApplyEffect(exp);
        Assert.InRange(expBmp.GetPixel(1, 1).R, 145, 155);
        Assert.InRange(expBmp.GetPixel(1, 1).G, 95, 105);

        using var denBmp = CreateSolidBitmap(4, 4, Color.FromArgb(255, 100, 100, 100));
        using var den = new DensityCurveEffect(CurveChannel.Green, -40);
        Assert.Equal(-40, den.Density);
        denBmp.ApplyEffect(den);
        Assert.InRange(denBmp.GetPixel(1, 1).G, 55, 65);

        using var conBmp = CreateSolidBitmap(4, 4, Color.FromArgb(255, 200, 200, 200));
        using var con = new ContrastCurveEffect(CurveChannel.Blue, 50);
        Assert.Equal(50, con.Contrast);
        conBmp.ApplyEffect(con);
        Assert.True(conBmp.GetPixel(1, 1).B > 200);

        using var hiBmp = CreateSolidBitmap(4, 4, Color.FromArgb(255, 200, 200, 200));
        using var hi = new HighlightCurveEffect(CurveChannel.All, 50);
        Assert.Equal(50, hi.Highlight);
        hiBmp.ApplyEffect(hi);
        Assert.True(hiBmp.GetPixel(1, 1).R > 200);

        using var shBmp = CreateSolidBitmap(4, 4, Color.FromArgb(255, 60, 60, 60));
        using var sh = new ShadowCurveEffect(CurveChannel.All, 50);
        Assert.Equal(50, sh.Shadow);
        shBmp.ApplyEffect(sh);
        Assert.True(shBmp.GetPixel(1, 1).R > 60);

        using var midBmp = CreateSolidBitmap(4, 4, Color.FromArgb(255, 128, 128, 128));
        using var mid = new MidtoneCurveEffect(CurveChannel.All, 50);
        Assert.Equal(50, mid.Midtone);
        midBmp.ApplyEffect(mid);
        Assert.True(midBmp.GetPixel(1, 1).R > 128);

        using var whiteSatBmp = CreateSolidBitmap(4, 4, Color.FromArgb(255, 200, 200, 200));
        using var whiteSat = new WhiteSaturationCurveEffect(CurveChannel.All, 180);
        Assert.Equal(180, whiteSat.WhiteSaturation);
        whiteSatBmp.ApplyEffect(whiteSat);
        Assert.Equal(255, whiteSatBmp.GetPixel(1, 1).R);

        using var blackSatBmp = CreateSolidBitmap(4, 4, Color.FromArgb(255, 40, 40, 40));
        using var blackSat = new BlackSaturationCurveEffect(CurveChannel.All, 50);
        Assert.Equal(50, blackSat.BlackSaturation);
        blackSatBmp.ApplyEffect(blackSat);
        Assert.Equal(0, blackSatBmp.GetPixel(1, 1).R);
    }

    [Fact]
    public void ApplyEffect_WithAreaAndDisposedEffect_BehavesCorrectly()
    {
        using var bmp = CreateSolidBitmap(8, 8, Color.FromArgb(255, 200, 200, 200));
        using var invert = new InvertEffect();

        bmp.ApplyEffect(invert, new Rectangle(0, 0, 4, 4));

        Assert.InRange(bmp.GetPixel(1, 1).R, 50, 60);
        Assert.InRange(bmp.GetPixel(6, 6).R, 195, 205);

        invert.Dispose();
        Assert.Throws<ObjectDisposedException>(() => bmp.ApplyEffect(invert));
    }

    private static Bitmap CreateSolidBitmap(int width, int height, Color color)
    {
        var bmp = new Bitmap(width, height);
        using Graphics g = Graphics.FromImage(bmp);
        g.Clear(color);
        return bmp;
    }

    private static Bitmap CreateSplitBitmap(int width, int height, Color left, Color right)
    {
        var bmp = new Bitmap(width, height);
        using Graphics g = Graphics.FromImage(bmp);
        g.Clear(left);
        using var rightBrush = new SolidBrush(right);
        g.FillRectangle(rightBrush, width / 2, 0, width - (width / 2), height);
        return bmp;
    }
}
