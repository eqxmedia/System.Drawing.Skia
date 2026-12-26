using System.Drawing.Internals;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class SkiaBitmapCopyTests
{
    [Theory]
    [InlineData(SKColorType.Bgra8888)]
    [InlineData(SKColorType.Rgba8888)]
    [InlineData(SKColorType.Rgb565)]
    [InlineData(SKColorType.Gray8)]
    [InlineData(SKColorType.Alpha8)]
    public void Copy_WithColorType_IsPixelIdenticalToSkiaSharpCopy(SKColorType colorType)
    {
        using SKBitmap source = CreateGradientSource();

        using SKBitmap? expected = source.Copy(colorType);
        using SKBitmap? actual = SkiaBitmapCopy.Copy(source, colorType);

        Assert.NotNull(expected);
        Assert.NotNull(actual);
        Assert.Equal(expected.Info, actual.Info);
        Assert.Equal(expected.GetPixelSpan().ToArray(), actual.GetPixelSpan().ToArray());
    }

    [Fact]
    public void Copy_SameColorType_ProducesIndependentIdenticalBitmap()
    {
        using SKBitmap source = CreateGradientSource();

        using SKBitmap copy = SkiaBitmapCopy.Copy(source);

        Assert.Equal(source.Info, copy.Info);
        Assert.Equal(source.GetPixelSpan().ToArray(), copy.GetPixelSpan().ToArray());
        Assert.NotEqual(source.GetPixels(), copy.GetPixels());

        source.Erase(SKColors.Black);
        Assert.NotEqual(source.GetPixel(5, 5), copy.GetPixel(5, 5));
    }

    [Fact]
    public void CopyTo_UnknownColorTypeOrNoPixels_ReturnsFalseAndLeavesDestinationEmpty()
    {
        using SKBitmap source = CreateGradientSource();
        using var destination = new SKBitmap();
        using var emptySource = new SKBitmap();

        Assert.False(SkiaBitmapCopy.CopyTo(source, destination, SKColorType.Unknown));
        Assert.False(SkiaBitmapCopy.CopyTo(emptySource, destination, SKColorType.Bgra8888));
        Assert.Null(SkiaBitmapCopy.Copy(source, SKColorType.Unknown));
        Assert.True(destination.IsNull || destination.Width == 0);
    }

    [Fact]
    public void Methods_NullArguments_ThrowArgumentNullException()
    {
        using SKBitmap source = CreateGradientSource();

        Assert.Throws<ArgumentNullException>(() => SkiaBitmapCopy.Copy(null!));
        Assert.Throws<ArgumentNullException>(() => SkiaBitmapCopy.Copy(null!, SKColorType.Bgra8888));
        Assert.Throws<ArgumentNullException>(() => SkiaBitmapCopy.CopyTo(null!, new SKBitmap(), SKColorType.Bgra8888));
        Assert.Throws<ArgumentNullException>(() => SkiaBitmapCopy.CopyTo(source, null!, SKColorType.Bgra8888));
    }

    private static SKBitmap CreateGradientSource()
    {
        var bitmap = new SKBitmap(new SKImageInfo(24, 16, SKColorType.Bgra8888, SKAlphaType.Premul));
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                bitmap.SetPixel(x, y, new SKColor((byte)(x * 10), (byte)(y * 15), (byte)((x + y) * 5), (byte)(128 + x * 5)));
            }
        }

        return bitmap;
    }
}
