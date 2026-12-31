using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using SkiaSharp;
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

    [Fact]
    public void PreFilterBitmapCpu_FastPremulPath_AppliesRemapColorKeyMatricesChannelsGammaAndThreshold()
    {
        using var source = new SKBitmap(new SKImageInfo(6, 1, SKColorType.Bgra8888, SKAlphaType.Premul));
        source.SetPixel(0, 0, SKColors.Empty);
        source.SetPixel(1, 0, new SKColor(255, 0, 0, 255));
        source.SetPixel(2, 0, new SKColor(64, 128, 32, 128));
        source.SetPixel(3, 0, new SKColor(10, 250, 10, 255));
        source.SetPixel(4, 0, new SKColor(128, 128, 128, 255));
        source.SetPixel(5, 0, new SKColor(0, 0, 0, 255));

        using var attrs = new ImageAttributes();
        attrs.SetRemapTable(
        [
            new ColorMap { OldColor = Color.FromArgb(255, 255, 0, 0), NewColor = Color.FromArgb(200, 0, 180, 240) },
            new ColorMap { OldColor = Color.FromArgb(128, 128, 255, 64), NewColor = Color.FromArgb(128, 220, 100, 40) },
        ]);
        attrs.SetColorKey(Color.FromArgb(255, 20, 255, 20), Color.FromArgb(255, 0, 240, 0));

        var mainMatrix = new ColorMatrix();
        var grayMatrix = new ColorMatrix { Matrix00 = 0.5f, Matrix11 = 0.5f, Matrix22 = 0.5f };
        attrs.SetColorMatrices(mainMatrix, grayMatrix, ColorMatrixFlag.AltGrays);
        attrs.SetGamma(1.2f);

        using SKBitmap filtered = attrs.PreFilterBitmapCpu(source, out bool allOpaque);
        Assert.False(allOpaque);
        Assert.Equal(0, filtered.GetPixel(0, 0).Alpha);
        Assert.Equal(200, filtered.GetPixel(1, 0).Alpha);
        Assert.Equal(128, filtered.GetPixel(2, 0).Alpha);
        Assert.Equal(0, filtered.GetPixel(3, 0).Alpha);
        Assert.InRange(filtered.GetPixel(4, 0).Red, (byte)40, (byte)80);

        // Exercise overload without out allOpaque, SkipGrays, ColorChannelFlag plates (including black maxC == 0), and threshold LUT.
        using var channelAttrs = new ImageAttributes();
        channelAttrs.SetColorMatrix(mainMatrix, ColorMatrixFlag.SkipGrays);
        channelAttrs.SetThreshold(0.35f);
        foreach (ColorChannelFlag channel in new[]
        {
            ColorChannelFlag.ColorChannelC,
            ColorChannelFlag.ColorChannelM,
            ColorChannelFlag.ColorChannelY,
            ColorChannelFlag.ColorChannelK,
        })
        {
            channelAttrs.SetOutputChannel(channel);
            using SKBitmap plate = channelAttrs.PreFilterBitmapCpu(source);
            Assert.Equal(6, plate.Width);
            Assert.Equal(255, plate.GetPixel(4, 0).Alpha);
        }

        // All-opaque source without alpha reduction reports allOpaque == true.
        using var opaqueSrc = new SKBitmap(new SKImageInfo(2, 2, SKColorType.Bgra8888, SKAlphaType.Premul));
        opaqueSrc.Erase(new SKColor(180, 90, 45, 255));
        using var gammaOnly = new ImageAttributes();
        gammaOnly.SetGamma(1.1f);
        using SKBitmap opaqueOut = gammaOnly.PreFilterBitmapCpu(opaqueSrc, out bool stillOpaque);
        Assert.True(stillOpaque);
        Assert.Equal(255, opaqueOut.GetPixel(0, 0).Alpha);
    }

    [Fact]
    public void PreFilterBitmapCpu_NonPremulAndRgb565FallbackPath_ClonesAndProcessesByteSpan()
    {
        using var unpremul = new SKBitmap(new SKImageInfo(4, 1, SKColorType.Bgra8888, SKAlphaType.Unpremul));
        unpremul.SetPixel(0, 0, SKColors.Empty);
        unpremul.SetPixel(1, 0, new SKColor(200, 100, 50, 255));
        unpremul.SetPixel(2, 0, new SKColor(200, 100, 50, 128));
        unpremul.SetPixel(3, 0, new SKColor(10, 250, 10, 255));

        using var attrs = new ImageAttributes();
        attrs.SetRemapTable([new ColorMap { OldColor = Color.FromArgb(255, 200, 100, 50), NewColor = Color.FromArgb(180, 40, 200, 120) }]);
        attrs.SetColorKey(Color.FromArgb(255, 0, 240, 0), Color.FromArgb(255, 20, 255, 20));
        attrs.SetOutputChannel(ColorChannelFlag.ColorChannelC);
        attrs.SetGamma(1.15f);

        using SKBitmap filteredUnpremul = attrs.PreFilterBitmapCpu(unpremul, out bool unpremulOpaque);
        Assert.False(unpremulOpaque);
        Assert.Equal(0, filteredUnpremul.GetPixel(0, 0).Alpha);
        Assert.Equal(180, filteredUnpremul.GetPixel(1, 0).Alpha);
        Assert.Equal(128, filteredUnpremul.GetPixel(2, 0).Alpha);
        Assert.Equal(0, filteredUnpremul.GetPixel(3, 0).Alpha);

        using var rgb565 = new SKBitmap(new SKImageInfo(2, 2, SKColorType.Rgb565, SKAlphaType.Opaque));
        rgb565.Erase(new SKColor(180, 120, 60, 255));
        using var gammaAttrs = new ImageAttributes();
        gammaAttrs.SetGamma(1.3f);
        using SKBitmap filtered565 = gammaAttrs.PreFilterBitmapCpu(rgb565, out bool rgb565Opaque);
        Assert.True(rgb565Opaque);
        Assert.Equal(255, filtered565.GetPixel(0, 0).Alpha);
    }

    [Fact]
    public void CanReduceAlpha_EvaluatesNoOpColorKeyRemapAndColorMatrixBranches()
    {
        using var attrs = new ImageAttributes();
        Assert.False(attrs.CanReduceAlpha());

        attrs.SetColorKey(Color.Black, Color.Black);
        Assert.True(attrs.CanReduceAlpha());
        attrs.SetNoOp();
        Assert.False(attrs.CanReduceAlpha());
        attrs.ClearNoOp();
        attrs.ClearColorKey();

        attrs.SetRemapTable([new ColorMap { OldColor = Color.Red, NewColor = Color.Blue }]);
        Assert.False(attrs.CanReduceAlpha());
        attrs.SetRemapTable([new ColorMap { OldColor = Color.Red, NewColor = Color.FromArgb(128, 0, 0, 255) }]);
        Assert.True(attrs.CanReduceAlpha());
        attrs.ClearRemapTable();

        attrs.SetColorMatrix(new ColorMatrix());
        Assert.False(attrs.CanReduceAlpha());

        attrs.SetColorMatrix(new ColorMatrix { Matrix03 = 0.1f });
        Assert.True(attrs.CanReduceAlpha());

        attrs.SetColorMatrix(new ColorMatrix { Matrix13 = 0.1f });
        Assert.True(attrs.CanReduceAlpha());

        attrs.SetColorMatrix(new ColorMatrix { Matrix23 = 0.1f });
        Assert.True(attrs.CanReduceAlpha());

        attrs.SetColorMatrix(new ColorMatrix { Matrix33 = 0.9f });
        Assert.True(attrs.CanReduceAlpha());

        attrs.SetColorMatrix(new ColorMatrix { Matrix43 = -0.1f });
        Assert.True(attrs.CanReduceAlpha());
    }

    [Fact]
    public void DisposedImageAttributes_RemainingMutators_ThrowObjectDisposedException()
    {
        var attrs = new ImageAttributes();
        attrs.Dispose();

        var cm = new ColorMatrix();
        ColorMap[] map = [new ColorMap { OldColor = Color.Black, NewColor = Color.White }];
        var palette = new ColorPalette([Color.Black]);

        Assert.Throws<ObjectDisposedException>(() => attrs.ClearColorMatrix());
        Assert.Throws<ObjectDisposedException>(() => attrs.SetColorMatrices(cm, cm));
        Assert.Throws<ObjectDisposedException>(() => attrs.ClearThreshold());
        Assert.Throws<ObjectDisposedException>(() => attrs.ClearGamma());
        Assert.Throws<ObjectDisposedException>(() => attrs.SetNoOp());
        Assert.Throws<ObjectDisposedException>(() => attrs.ClearNoOp());
        Assert.Throws<ObjectDisposedException>(() => attrs.SetColorKey(Color.Black, Color.White));
        Assert.Throws<ObjectDisposedException>(() => attrs.ClearColorKey());
        Assert.Throws<ObjectDisposedException>(() => attrs.SetOutputChannel(ColorChannelFlag.ColorChannelC));
        Assert.Throws<ObjectDisposedException>(() => attrs.ClearOutputChannel());
        Assert.Throws<ObjectDisposedException>(() => attrs.SetOutputChannelColorProfile("test.icc"));
        Assert.Throws<ObjectDisposedException>(() => attrs.ClearOutputChannelColorProfile());
        Assert.Throws<ObjectDisposedException>(() => attrs.SetRemapTable(map));
        Assert.Throws<ObjectDisposedException>(() => attrs.ClearRemapTable());
        Assert.Throws<ObjectDisposedException>(() => attrs.SetBrushRemapTable(map));
        Assert.Throws<ObjectDisposedException>(() => attrs.ClearBrushRemapTable());
        Assert.Throws<ObjectDisposedException>(() => attrs.GetAdjustedPalette(palette, ColorAdjustType.Bitmap));
        Assert.Throws<ObjectDisposedException>(() => attrs.SetWrapMode(WrapMode.Tile));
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
