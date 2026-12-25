#if ANDROID || IOS || MACCATALYST || TVOS || BROWSER
using System.Drawing.Internals;
using SkiaSharp;
#endif
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class ScreenCaptureBufferHelperTests
{
#if ANDROID || IOS || MACCATALYST || TVOS || BROWSER
    [Fact]
    public void CropPixels_StrideFour_ExtractsExpectedSubregion()
    {
        const int srcW = 4;
        const int srcH = 4;
        byte[] pixels = new byte[srcW * srcH * 4];
        for (int y = 0; y < srcH; y++)
        {
            for (int x = 0; x < srcW; x++)
            {
                int offset = ((y * srcW) + x) * 4;
                pixels[offset] = (byte)(x * 40);
                pixels[offset + 1] = (byte)(y * 50);
                pixels[offset + 2] = 100;
                pixels[offset + 3] = 255;
            }
        }

        using SKBitmap cropped = ScreenCaptureBufferHelper.CropPixels(
            pixels,
            srcW,
            srcH,
            srcW * 4,
            pixelStride: 4,
            SKColorType.Rgba8888,
            sourceX: 1,
            sourceY: 2,
            width: 2,
            height: 2);

        Assert.Equal(2, cropped.Width);
        Assert.Equal(2, cropped.Height);
        Assert.Equal(new SKColor(40, 100, 100, 255), cropped.GetPixel(0, 0));
        Assert.Equal(new SKColor(80, 150, 100, 255), cropped.GetPixel(1, 1));
    }

    [Fact]
    public void CropPixels_CustomPixelStride_ExtractsExpectedPixels()
    {
        const int srcW = 3;
        const int srcH = 2;
        const int stride = 6;
        const int rowBytes = srcW * stride;
        byte[] pixels = new byte[srcH * rowBytes];

        // Pixel at (1, 1)
        int offset = rowBytes + stride;
        pixels[offset] = 10;
        pixels[offset + 1] = 20;
        pixels[offset + 2] = 30;
        pixels[offset + 3] = 255;

        using SKBitmap cropped = ScreenCaptureBufferHelper.CropPixels(
            pixels,
            srcW,
            srcH,
            rowBytes,
            pixelStride: stride,
            SKColorType.Rgba8888,
            sourceX: 1,
            sourceY: 1,
            width: 1,
            height: 1);

        Assert.Equal(new SKColor(10, 20, 30, 255), cropped.GetPixel(0, 0));
    }

    [Fact]
    public void CropPixels_NegativeOriginAndNoOverlap_PadsWithTransparent()
    {
        byte[] pixels =
        [
            200, 100, 50, 255,
            200, 100, 50, 255,
            200, 100, 50, 255,
            200, 100, 50, 255,
        ];

        using SKBitmap shifted = ScreenCaptureBufferHelper.CropPixels(
            pixels,
            sourceWidth: 2,
            sourceHeight: 2,
            sourceRowBytes: 8,
            pixelStride: 4,
            SKColorType.Rgba8888,
            sourceX: -1,
            sourceY: -1,
            width: 2,
            height: 2);

        Assert.Equal(SKColors.Transparent, shifted.GetPixel(0, 0));
        Assert.Equal(new SKColor(200, 100, 50, 255), shifted.GetPixel(1, 1));

        using SKBitmap noOverlap = ScreenCaptureBufferHelper.CropPixels(
            pixels,
            sourceWidth: 2,
            sourceHeight: 2,
            sourceRowBytes: 8,
            pixelStride: 4,
            SKColorType.Rgba8888,
            sourceX: 10,
            sourceY: 10,
            width: 2,
            height: 2);

        Assert.Equal(SKColors.Transparent, noOverlap.GetPixel(0, 0));
    }

    [Fact]
    public void CropPixels_TruncatedBuffer_StopsSafely()
    {
        byte[] shortBuffer = [10, 20, 30, 255];

        using SKBitmap result = ScreenCaptureBufferHelper.CropPixels(
            shortBuffer,
            sourceWidth: 4,
            sourceHeight: 4,
            sourceRowBytes: 16,
            pixelStride: 4,
            SKColorType.Rgba8888,
            sourceX: 0,
            sourceY: 0,
            width: 4,
            height: 4);

        Assert.Equal(4, result.Width);
        Assert.Equal(4, result.Height);
    }

    [Fact]
    public void TryCaptureFromFrameProvider_BitmapAndRawProviders_ReturnExpectedResults()
    {
        string key = $"ScreenCaptureTest_{Guid.NewGuid():N}";
        try
        {
            Assert.False(ScreenCaptureBufferHelper.TryCaptureFromFrameProvider(key, SKColorType.Rgba8888, 0, 0, 2, 2, out SKBitmap? missing));
            Assert.Null(missing);

            Func<SKBitmap?> bitmapProvider = () =>
            {
                var frame = new SKBitmap(4, 4, SKColorType.Rgba8888, SKAlphaType.Premul);
                frame.Erase(new SKColor(15, 25, 35, 255));
                return frame;
            };
            AppContext.SetData(key, bitmapProvider);

            bool capturedBitmap = ScreenCaptureBufferHelper.TryCaptureFromFrameProvider(key, SKColorType.Rgba8888, 1, 1, 2, 2, out SKBitmap? bmpResult);
            Assert.True(capturedBitmap);
            Assert.NotNull(bmpResult);
            using (bmpResult)
            {
                Assert.Equal(new SKColor(15, 25, 35, 255), bmpResult.GetPixel(0, 0));
            }

            Func<(byte[] Pixels, int Width, int Height, int RowBytes)?> rawProvider = () =>
            {
                byte[] buf = [90, 80, 70, 255, 90, 80, 70, 255, 90, 80, 70, 255, 90, 80, 70, 255];
                return (buf, 2, 2, 8);
            };
            AppContext.SetData(key, rawProvider);

            bool capturedRaw = ScreenCaptureBufferHelper.TryCaptureFromFrameProvider(key, SKColorType.Rgba8888, 0, 0, 2, 2, out SKBitmap? rawResult);
            Assert.True(capturedRaw);
            Assert.NotNull(rawResult);
            using (rawResult)
            {
                Assert.Equal(new SKColor(90, 80, 70, 255), rawResult.GetPixel(0, 0));
            }

            AppContext.SetData(key, (Func<SKBitmap?>)(() => throw new InvalidOperationException("Boom")));
            Assert.False(ScreenCaptureBufferHelper.TryCaptureFromFrameProvider(key, SKColorType.Rgba8888, 0, 0, 2, 2, out SKBitmap? threwResult));
            Assert.Null(threwResult);

            AppContext.SetData(key, "unsupported-provider");
            Assert.False(ScreenCaptureBufferHelper.TryCaptureFromFrameProvider(key, SKColorType.Rgba8888, 0, 0, 2, 2, out SKBitmap? unsupportedResult));
            Assert.Null(unsupportedResult);
        }
        finally
        {
            AppContext.SetData(key, null);
        }
    }
#else
    [Fact]
    public void Type_IsConditionallyExcludedOnDesktopTargets()
    {
        Type? helperType = typeof(Bitmap).Assembly.GetType("System.Drawing.Internals.ScreenCaptureBufferHelper");

        Assert.Null(helperType);
    }
#endif
}
