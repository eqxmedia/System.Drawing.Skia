using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Skia.Tests.Imaging;

public sealed class ImageAttributesTests
{
    [Fact]
    public void SetColorMatrix_AndClearColorMatrix_AffectsDrawImageRendering()
    {
        using var src = CreateSolidBitmap(8, 8, Color.FromArgb(255, 200, 40, 20));
        using var attrs = new ImageAttributes();

        // Swap Red and Blue channels
        var swapRB = new ColorMatrix(
        [
            [0f, 0f, 1f, 0f, 0f],
            [0f, 1f, 0f, 0f, 0f],
            [1f, 0f, 0f, 0f, 0f],
            [0f, 0f, 0f, 1f, 0f],
            [0f, 0f, 0f, 0f, 1f],
        ]);
        attrs.SetColorMatrix(swapRB);

        using Bitmap swapped = RenderWithAttributes(src, attrs);
        Color swappedPixel = swapped.GetPixel(4, 4);
        Assert.InRange(swappedPixel.R, 15, 25);
        Assert.InRange(swappedPixel.G, 35, 45);
        Assert.InRange(swappedPixel.B, 195, 205);

        attrs.ClearColorMatrix();
        using Bitmap cleared = RenderWithAttributes(src, attrs);
        Color clearedPixel = cleared.GetPixel(4, 4);
        Assert.InRange(clearedPixel.R, 195, 205);
        Assert.InRange(clearedPixel.B, 15, 25);
    }

    [Fact]
    public void SetColorMatrices_SkipGraysAndAltGrays_AppliesSeparateGrayTransform()
    {
        using var src = new Bitmap(8, 4);
        using (Graphics g = Graphics.FromImage(src))
        {
            g.Clear(Color.FromArgb(255, 128, 128, 128));
            using var redBrush = new SolidBrush(Color.FromArgb(255, 200, 20, 20));
            g.FillRectangle(redBrush, 4, 0, 4, 4);
        }

        var zeroRed = new ColorMatrix(
        [
            [0f, 0f, 0f, 0f, 0f],
            [0f, 1f, 0f, 0f, 0f],
            [0f, 0f, 1f, 0f, 0f],
            [0f, 0f, 0f, 1f, 0f],
            [0f, 0f, 0f, 0f, 1f],
        ]);

        var boostBlue = new ColorMatrix(
        [
            [0f, 0f, 0f, 0f, 0f],
            [0f, 0f, 0f, 0f, 0f],
            [0f, 0f, 1f, 0f, 0f],
            [0f, 0f, 0f, 1f, 0f],
            [0f, 0f, 0.5f, 0f, 1f],
        ]);

        using var skipAttrs = new ImageAttributes();
        skipAttrs.SetColorMatrix(zeroRed, ColorMatrixFlag.SkipGrays);
        using Bitmap skipResult = RenderWithAttributes(src, skipAttrs);
        Color grayUnchanged = skipResult.GetPixel(1, 1);
        Color redZeroed = skipResult.GetPixel(6, 1);
        Assert.InRange(grayUnchanged.R, 124, 132);
        Assert.InRange(redZeroed.R, 0, 5);

        using var altAttrs = new ImageAttributes();
        altAttrs.SetColorMatrices(zeroRed, boostBlue, ColorMatrixFlag.AltGrays);
        using Bitmap altResult = RenderWithAttributes(src, altAttrs);
        Color altGray = altResult.GetPixel(1, 1);
        Assert.InRange(altGray.R, 0, 5);
        Assert.True(altGray.B > 200);

        altAttrs.SetColorMatrices(zeroRed, null, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
        altAttrs.ClearColorMatrix(ColorAdjustType.Bitmap);
        altAttrs.ClearColorMatrix(ColorAdjustType.Default);
        Assert.Null(altAttrs.CreateSKColorFilter(ColorAdjustType.Bitmap));
    }

    [Fact]
    public void SetThreshold_AndClearThreshold_BinarizesPixels()
    {
        using var src = new Bitmap(8, 4);
        using (Graphics g = Graphics.FromImage(src))
        {
            g.Clear(Color.FromArgb(255, 60, 60, 60));
            using var lightBrush = new SolidBrush(Color.FromArgb(255, 200, 200, 200));
            g.FillRectangle(lightBrush, 4, 0, 4, 4);
        }

        using var attrs = new ImageAttributes();
        attrs.SetThreshold(0.5f);

        using Bitmap thresholded = RenderWithAttributes(src, attrs);
        Assert.Equal(0, thresholded.GetPixel(1, 1).R);
        Assert.Equal(255, thresholded.GetPixel(6, 1).R);

        attrs.ClearThreshold();
        attrs.SetThreshold(0.5f, ColorAdjustType.Bitmap);
        attrs.ClearThreshold(ColorAdjustType.Bitmap);
        Assert.Null(attrs.CreateSKColorFilter(ColorAdjustType.Bitmap));
    }

    [Fact]
    public void SetGamma_AndClearGamma_AdjustsMidtonesAndValidatesRange()
    {
        using var src = CreateSolidBitmap(8, 8, Color.FromArgb(255, 128, 128, 128));
        using var attrs = new ImageAttributes();

        Assert.Throws<ArgumentOutOfRangeException>(() => attrs.SetGamma(0f));
        Assert.Throws<ArgumentOutOfRangeException>(() => attrs.SetGamma(-1f));

        attrs.SetGamma(2.2f);
        using Bitmap darkened = RenderWithAttributes(src, attrs);
        Assert.True(darkened.GetPixel(4, 4).R < 100);

        attrs.ClearGamma();
        attrs.SetGamma(0.5f, ColorAdjustType.Bitmap);
        attrs.ClearGamma(ColorAdjustType.Bitmap);
        Assert.Null(attrs.CreateSKColorFilter(ColorAdjustType.Bitmap));
    }

    [Fact]
    public void SetNoOp_AndClearNoOp_SuspendsAndRestoresAdjustments()
    {
        using var src = CreateSolidBitmap(8, 8, Color.FromArgb(255, 200, 50, 50));
        using var attrs = new ImageAttributes();
        attrs.SetThreshold(0.9f);
        attrs.SetNoOp();

        using Bitmap noOpResult = RenderWithAttributes(src, attrs);
        Assert.InRange(noOpResult.GetPixel(4, 4).R, 195, 205);

        attrs.ClearNoOp();
        using Bitmap activeResult = RenderWithAttributes(src, attrs);
        Assert.Equal(0, activeResult.GetPixel(4, 4).R);

        attrs.SetNoOp(ColorAdjustType.Bitmap);
        Assert.Null(attrs.CreateSKColorFilter(ColorAdjustType.Bitmap));
        attrs.ClearNoOp(ColorAdjustType.Bitmap);
    }

    [Fact]
    public void SetColorKey_AndClearColorKey_MakesMatchingRangeTransparent()
    {
        using var src = new Bitmap(8, 4);
        using (Graphics g = Graphics.FromImage(src))
        {
            g.Clear(Color.FromArgb(255, 10, 250, 10));
            using var blueBrush = new SolidBrush(Color.FromArgb(255, 10, 20, 240));
            g.FillRectangle(blueBrush, 4, 0, 4, 4);
        }

        using var attrs = new ImageAttributes();
        attrs.SetColorKey(Color.FromArgb(255, 0, 240, 0), Color.FromArgb(255, 20, 255, 20));

        using Bitmap rendered = RenderWithAttributes(src, attrs, Color.Transparent);
        Assert.Equal(0, rendered.GetPixel(1, 1).A);
        Assert.Equal(255, rendered.GetPixel(6, 1).A);

        attrs.ClearColorKey();
        attrs.SetColorKey(Color.Black, Color.White, ColorAdjustType.Bitmap);
        attrs.ClearColorKey(ColorAdjustType.Bitmap);
        Assert.Null(attrs.CreateSKColorFilter(ColorAdjustType.Bitmap));
    }

    [Theory]
    [InlineData(ColorChannelFlag.ColorChannelC)]
    [InlineData(ColorChannelFlag.ColorChannelM)]
    [InlineData(ColorChannelFlag.ColorChannelY)]
    [InlineData(ColorChannelFlag.ColorChannelK)]
    public void SetOutputChannel_AndClearOutputChannel_ProducesGrayscalePlate(ColorChannelFlag channel)
    {
        using var src = CreateSolidBitmap(8, 8, Color.FromArgb(255, 200, 100, 50));
        using var attrs = new ImageAttributes();
        attrs.SetOutputChannel(channel);

        using Bitmap plate = RenderWithAttributes(src, attrs);
        Color px = plate.GetPixel(4, 4);
        Assert.Equal(px.R, px.G);
        Assert.Equal(px.G, px.B);

        attrs.ClearOutputChannel();
        attrs.SetOutputChannel(channel, ColorAdjustType.Bitmap);
        attrs.ClearOutputChannel(ColorAdjustType.Bitmap);
        Assert.Null(attrs.CreateSKColorFilter(ColorAdjustType.Bitmap));
    }

    [Fact]
    public void SetOutputChannelColorProfile_ValidatesAndClears()
    {
        using var attrs = new ImageAttributes();

        Assert.Throws<ArgumentNullException>(() => attrs.SetOutputChannelColorProfile(null!));

        attrs.SetOutputChannelColorProfile("srgb.icc");
        attrs.ClearOutputChannelColorProfile();
        attrs.SetOutputChannelColorProfile("cmyk.icc", ColorAdjustType.Bitmap);
        attrs.ClearOutputChannelColorProfile(ColorAdjustType.Bitmap);

        Assert.Null(attrs.CreateSKColorFilter(ColorAdjustType.Bitmap));
    }

    [Fact]
    public void SetRemapTable_AndBrushRemapTable_RemapsColorsAndPalette()
    {
        using var src = CreateSolidBitmap(8, 8, Color.Red);
        using var attrs = new ImageAttributes();

        ColorMap[] table = [new ColorMap { OldColor = Color.Red, NewColor = Color.Lime }];
        attrs.SetRemapTable(table);

        using Bitmap remapped = RenderWithAttributes(src, attrs);
        Color px = remapped.GetPixel(4, 4);
        Assert.Equal(0, px.R);
        Assert.Equal(255, px.G);
        Assert.Equal(0, px.B);

        var palette = new ColorPalette([Color.Red, Color.Blue]);
        attrs.GetAdjustedPalette(palette, ColorAdjustType.Bitmap);
        Assert.Equal(Color.Lime.ToArgb(), palette.Entries[0].ToArgb());
        Assert.Equal(Color.Blue.ToArgb(), palette.Entries[1].ToArgb());

        attrs.ClearRemapTable();

        // Span overloads and Brush remap table
        ReadOnlySpan<(Color OldColor, Color NewColor)> tupleMap = [(Color.Red, Color.Yellow)];
        attrs.SetRemapTable(tupleMap);
        using Bitmap tupleRemapped = RenderWithAttributes(src, attrs);
        Assert.Equal(Color.Yellow.ToArgb(), tupleRemapped.GetPixel(4, 4).ToArgb());

        attrs.SetRemapTable((ReadOnlySpan<ColorMap>)table);
        attrs.ClearRemapTable(ColorAdjustType.Default);
        attrs.SetBrushRemapTable(table);
        attrs.SetBrushRemapTable((ReadOnlySpan<ColorMap>)table);
        attrs.SetBrushRemapTable(tupleMap);
        attrs.ClearBrushRemapTable();

        Assert.Null(attrs.CreateSKColorFilter(ColorAdjustType.Brush));
    }

    [Fact]
    public void SetWrapMode_AndClone_PreserveConfiguration()
    {
        using var attrs = new ImageAttributes();
        attrs.SetWrapMode(WrapMode.TileFlipXY);
        attrs.SetWrapMode(WrapMode.Clamp, Color.CornflowerBlue);
        attrs.SetWrapMode(WrapMode.Tile, Color.Coral, clamp: true);
        attrs.SetGamma(1.5f);
        attrs.SetThreshold(0.4f);

        Assert.Equal(WrapMode.Tile, attrs.WrapMode);
        Assert.Equal(Color.Coral, attrs.WrapColor);
        Assert.True(attrs.WrapClamp);

        using var clone = Assert.IsType<ImageAttributes>(attrs.Clone());
        Assert.NotSame(attrs, clone);
        Assert.Equal(WrapMode.Tile, clone.WrapMode);
        Assert.Equal(Color.Coral, clone.WrapColor);
        Assert.True(clone.WrapClamp);

        attrs.ClearGamma();
        using SkiaSharp.SKColorFilter? clonedFilter = clone.CreateSKColorFilter(ColorAdjustType.Bitmap);
        Assert.NotNull(clonedFilter);
    }

    [Fact]
    public void DisposedImageAttributes_ThrowsObjectDisposedException()
    {
        var attrs = new ImageAttributes();
        attrs.Dispose();

        Assert.Throws<ObjectDisposedException>(() => attrs.SetGamma(1.2f));
        Assert.Throws<ObjectDisposedException>(() => attrs.SetThreshold(0.5f));
        Assert.Throws<ObjectDisposedException>(() => attrs.SetColorMatrix(new ColorMatrix()));
        Assert.Throws<ObjectDisposedException>(() => attrs.Clone());
    }

    [Fact]
    public void GetCachedBitmapColorFilter_ReusesFilterUntilMutated()
    {
        using var attrs = new ImageAttributes();
        Assert.Null(attrs.GetCachedBitmapColorFilter());

        attrs.SetGamma(1.4f);
        SkiaSharp.SKColorFilter? f1 = attrs.GetCachedBitmapColorFilter();
        Assert.NotNull(f1);
        SkiaSharp.SKColorFilter? f2 = attrs.GetCachedBitmapColorFilter();
        Assert.Same(f1, f2);

        attrs.SetGamma(1.8f);
        SkiaSharp.SKColorFilter? f3 = attrs.GetCachedBitmapColorFilter();
        Assert.NotNull(f3);
        Assert.NotSame(f1, f3);

        attrs.ClearGamma();
        Assert.Null(attrs.GetCachedBitmapColorFilter());
    }

    [Fact]
    public void TryGetPureOpacity_DetectsPureAlphaScaleAndRejectsOtherEffects()
    {
        using var attrs = new ImageAttributes();
        Assert.True(attrs.TryGetPureOpacity(out float opDefault));
        Assert.Equal(1f, opDefault);

        attrs.SetColorMatrix(new ColorMatrix { Matrix33 = 0.35f });
        Assert.True(attrs.TryGetPureOpacity(out float opScaled));
        Assert.Equal(0.35f, opScaled, 3);

        // NoOp bypasses matrix and yields opacity 1.
        attrs.SetNoOp();
        Assert.True(attrs.TryGetPureOpacity(out float opNoOp));
        Assert.Equal(1f, opNoOp);
        attrs.ClearNoOp();

        // SkipGrays mode cannot be reduced to a uniform opacity multiplier.
        attrs.SetColorMatrix(new ColorMatrix { Matrix33 = 0.5f }, ColorMatrixFlag.SkipGrays);
        Assert.False(attrs.TryGetPureOpacity(out _));

        // Translation offset in matrix is not pure opacity.
        attrs.SetColorMatrix(new ColorMatrix { Matrix33 = 0.5f, Matrix40 = 0.2f });
        Assert.False(attrs.TryGetPureOpacity(out _));

        // Additional pipeline stages (gamma, threshold, color key, remap, output channel) reject pure opacity.
        attrs.ClearColorMatrix();
        attrs.SetGamma(1.5f);
        Assert.False(attrs.TryGetPureOpacity(out _));
        attrs.ClearGamma();

        attrs.SetThreshold(0.5f);
        Assert.False(attrs.TryGetPureOpacity(out _));
        attrs.ClearThreshold();

        attrs.SetColorKey(Color.Black, Color.Black);
        Assert.False(attrs.TryGetPureOpacity(out _));
        attrs.ClearColorKey();
    }

    private static Bitmap CreateSolidBitmap(int width, int height, Color color)
    {
        var bmp = new Bitmap(width, height);
        using Graphics g = Graphics.FromImage(bmp);
        g.Clear(color);
        return bmp;
    }

    private static Bitmap RenderWithAttributes(Bitmap source, ImageAttributes attrs, Color? background = null)
    {
        var dest = new Bitmap(source.Width, source.Height);
        using Graphics g = Graphics.FromImage(dest);
        g.Clear(background ?? Color.Black);
        g.DrawImage(
            source,
            new Rectangle(0, 0, source.Width, source.Height),
            0,
            0,
            source.Width,
            source.Height,
            GraphicsUnit.Pixel,
            attrs);
        return dest;
    }
}
