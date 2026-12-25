using System.Drawing.Imaging;
using System.Drawing.Internals;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class ImageAttributesFilterHelperTests
{
    [Fact]
    public void IdentityLut_ContainsSequential0To255()
    {
        byte[] lut = ImageAttributesFilterHelper.IdentityLut;

        Assert.Equal(256, lut.Length);
        Assert.Equal(0, lut[0]);
        Assert.Equal(128, lut[128]);
        Assert.Equal(255, lut[255]);
    }

    [Fact]
    public void CreateColorKeyFilter_MakesPixelsInReversedOrOrderedRangeTransparent()
    {
        using SKColorFilter? filter = ImageAttributesFilterHelper.CreateColorKeyFilter(
            Color.FromArgb(255, 20, 255, 20),
            Color.FromArgb(255, 0, 240, 0));

        Assert.NotNull(filter);

        SKColor keyed = ApplyFilterToColor(filter, new SKColor(10, 250, 10, 255));
        SKColor kept = ApplyFilterToColor(filter, new SKColor(200, 10, 10, 255));

        Assert.Equal(0, keyed.Alpha);
        Assert.Equal(255, kept.Alpha);
    }

    [Theory]
    [InlineData(ColorChannelFlag.ColorChannelC)]
    [InlineData(ColorChannelFlag.ColorChannelM)]
    [InlineData(ColorChannelFlag.ColorChannelY)]
    [InlineData(ColorChannelFlag.ColorChannelK)]
    public void CreateOutputChannelFilter_ProducesGrayscalePlate(ColorChannelFlag channel)
    {
        using SKColorFilter? filter = ImageAttributesFilterHelper.CreateOutputChannelFilter(channel);
        Assert.NotNull(filter);

        SKColor output = ApplyFilterToColor(filter, new SKColor(200, 80, 40, 255));
        Assert.Equal(output.Red, output.Green);
        Assert.Equal(output.Green, output.Blue);
    }

    [Fact]
    public void CreateColorMatrixFilter_SupportsDefaultSkipGraysAndAltGrays()
    {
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

        using SKColorFilter defaultFilter = ImageAttributesFilterHelper.CreateColorMatrixFilter(zeroRed, null, ColorMatrixFlag.Default);
        SKColor defaultRed = ApplyFilterToColor(defaultFilter, new SKColor(200, 50, 50, 255));
        Assert.Equal(0, defaultRed.Red);

        using SKColorFilter skipFilter = ImageAttributesFilterHelper.CreateColorMatrixFilter(zeroRed, null, ColorMatrixFlag.SkipGrays);
        SKColor skippedGray = ApplyFilterToColor(skipFilter, new SKColor(120, 120, 120, 255));
        Assert.InRange(skippedGray.Red, 118, 122);

        using SKColorFilter altFilter = ImageAttributesFilterHelper.CreateColorMatrixFilter(zeroRed, boostBlue, ColorMatrixFlag.AltGrays);
        SKColor altGray = ApplyFilterToColor(altFilter, new SKColor(120, 120, 120, 255));
        Assert.Equal(0, altGray.Red);
        Assert.True(altGray.Blue > 200);
    }

    [Fact]
    public void CreateThresholdFilter_BinarizesAroundThreshold()
    {
        using SKColorFilter filter = ImageAttributesFilterHelper.CreateThresholdFilter(0.5f);

        SKColor low = ApplyFilterToColor(filter, new SKColor(50, 50, 50, 255));
        SKColor high = ApplyFilterToColor(filter, new SKColor(200, 200, 200, 255));

        Assert.Equal(0, low.Red);
        Assert.Equal(255, high.Red);
    }

    [Fact]
    public void CreateRemapFilter_HandlesEmptyNullEntriesAndMultiBatchTables()
    {
        Assert.Null(ImageAttributesFilterHelper.CreateRemapFilter([]));
        Assert.Null(ImageAttributesFilterHelper.CreateRemapFilter([null!]));

        // 18 entries forces two batches (> MaxRemapBatchSize = 16).
        var table = new ColorMap[18];
        for (int i = 0; i < 18; i++)
        {
            table[i] = new ColorMap
            {
                OldColor = Color.FromArgb(255, i * 10, 20, 30),
                NewColor = Color.FromArgb(255, 0, 255, 0),
            };
        }

        using SKColorFilter? filter = ImageAttributesFilterHelper.CreateRemapFilter(table);
        Assert.NotNull(filter);

        // Verify entry from second batch (index 17 => R=170) is remapped.
        SKColor remapped = ApplyFilterToColor(filter, new SKColor(170, 20, 30, 255));
        Assert.Equal(0, remapped.Red);
        Assert.Equal(255, remapped.Green);
        Assert.Equal(0, remapped.Blue);
    }

    [Fact]
    public void AppendFilter_ComposesFiltersAndHandlesNullCurrent()
    {
        SKColorFilter first = ImageAttributesFilterHelper.CreateThresholdFilter(0.5f);
        SKColorFilter same = ImageAttributesFilterHelper.AppendFilter(null, first);
        Assert.Same(first, same);

        SKColorFilter second = ImageAttributesFilterHelper.CreateThresholdFilter(0.25f);
        using SKColorFilter combined = ImageAttributesFilterHelper.AppendFilter(same, second);

        Assert.NotNull(combined);
        Assert.NotSame(first, combined);
    }

    private static SKColor ApplyFilterToColor(SKColorFilter filter, SKColor input)
    {
        using var bmp = new SKBitmap(new SKImageInfo(2, 2, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.Transparent);
        using var paint = new SKPaint
        {
            Color = input,
            BlendMode = SKBlendMode.Src,
            ColorFilter = filter,
        };
        canvas.DrawRect(0, 0, 2, 2, paint);
        return bmp.GetPixel(0, 0);
    }
}
