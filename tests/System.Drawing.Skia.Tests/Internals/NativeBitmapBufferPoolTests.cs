using System.Drawing.Internals;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class NativeBitmapBufferPoolTests
{
    [Fact]
    public void CreateBitmap_BelowMinPooledThreshold_ReturnsValidZeroedBitmap()
    {
        using SKBitmap bitmap = NativeBitmapBufferPool.CreateBitmap(16, 16);

        Assert.Equal(16, bitmap.Width);
        Assert.Equal(16, bitmap.Height);
        Assert.Equal(SKColorType.Bgra8888, bitmap.ColorType);
        Assert.Equal(SKAlphaType.Premul, bitmap.AlphaType);
        Assert.Equal(SKColors.Empty, bitmap.GetPixel(0, 0));

        bitmap.SetPixel(5, 7, SKColors.CornflowerBlue);
        Assert.Equal(SKColors.CornflowerBlue, bitmap.GetPixel(5, 7));
    }

    [Fact]
    public void CreateBitmap_WithinPooledRange_ReturnsZeroInitializedBitmap()
    {
        using SKBitmap bitmap = NativeBitmapBufferPool.CreateBitmap(64, 64, zeroInitialize: true);

        Assert.Equal(64, bitmap.Width);
        Assert.Equal(64, bitmap.Height);
        Assert.Equal(SKColorType.Bgra8888, bitmap.ColorType);
        Assert.Equal(SKAlphaType.Premul, bitmap.AlphaType);
        Assert.NotEqual(IntPtr.Zero, bitmap.GetPixels());
        Assert.Equal(SKColors.Empty, bitmap.GetPixel(0, 0));
        Assert.Equal(SKColors.Empty, bitmap.GetPixel(63, 63));
    }

    [Fact]
    public void CreateBitmap_PooledReuse_ZeroInitializeClearsPreviousPixels()
    {
        using (SKBitmap first = NativeBitmapBufferPool.CreateBitmap(100, 100, zeroInitialize: true))
        {
            first.Erase(SKColors.Crimson);
            Assert.Equal(SKColors.Crimson, first.GetPixel(50, 50));
        }

        using SKBitmap reused = NativeBitmapBufferPool.CreateBitmap(100, 100, zeroInitialize: true);

        Assert.Equal(100, reused.Width);
        Assert.Equal(100, reused.Height);
        Assert.Equal(SKColors.Empty, reused.GetPixel(0, 0));
        Assert.Equal(SKColors.Empty, reused.GetPixel(50, 50));
        Assert.Equal(SKColors.Empty, reused.GetPixel(99, 99));
    }

    [Fact]
    public void CreateBitmap_ZeroInitializeFalse_ReturnsUsableBitmap()
    {
        using (SKBitmap first = NativeBitmapBufferPool.CreateBitmap(96, 96, zeroInitialize: true))
        {
            first.Erase(SKColors.Teal);
        }

        using SKBitmap second = NativeBitmapBufferPool.CreateBitmap(96, 96, zeroInitialize: false);

        Assert.Equal(96, second.Width);
        Assert.Equal(96, second.Height);
        Assert.NotEqual(IntPtr.Zero, second.GetPixels());

        second.SetPixel(10, 20, SKColors.Gold);
        Assert.Equal(SKColors.Gold, second.GetPixel(10, 20));
    }

    [Fact]
    public void CreateBitmap_AboveMaxSingleBufferThreshold_ReturnsValidUnpooledBitmap()
    {
        using SKBitmap bitmap = NativeBitmapBufferPool.CreateBitmap(1600, 1600, zeroInitialize: true);

        Assert.Equal(1600, bitmap.Width);
        Assert.Equal(1600, bitmap.Height);
        Assert.Equal(SKColorType.Bgra8888, bitmap.ColorType);
        Assert.NotEqual(IntPtr.Zero, bitmap.GetPixels());
    }

    [Fact]
    public void CreateBitmap_ExceedingMaxPooledBuffers_DisposesAllCleanly()
    {
        var bitmaps = new List<SKBitmap>(10);
        try
        {
            for (int i = 0; i < 10; i++)
            {
                SKBitmap bmp = NativeBitmapBufferPool.CreateBitmap(128, 128, zeroInitialize: true);
                bmp.SetPixel(i, i, SKColors.LimeGreen);
                bitmaps.Add(bmp);
            }

            Assert.Equal(10, bitmaps.Count);
            Assert.Equal(SKColors.LimeGreen, bitmaps[9].GetPixel(9, 9));
        }
        finally
        {
            foreach (SKBitmap bmp in bitmaps)
            {
                bmp.Dispose();
            }
        }

        using SKBitmap afterPoolFill = NativeBitmapBufferPool.CreateBitmap(128, 128, zeroInitialize: true);
        Assert.Equal(SKColors.Empty, afterPoolFill.GetPixel(0, 0));
    }

    [Fact]
    public void CreateBitmap_VaryingSizes_SelectsBestFitAndRemainsValid()
    {
        using (SKBitmap small = NativeBitmapBufferPool.CreateBitmap(64, 64))
        using (SKBitmap medium = NativeBitmapBufferPool.CreateBitmap(128, 128))
        {
            small.Erase(SKColors.Blue);
            medium.Erase(SKColors.Green);
        }

        using SKBitmap fitted = NativeBitmapBufferPool.CreateBitmap(96, 96, zeroInitialize: true);

        Assert.Equal(96, fitted.Width);
        Assert.Equal(96, fitted.Height);
        Assert.Equal(SKColors.Empty, fitted.GetPixel(48, 48));
    }

    [Fact]
    public void CreateBitmap_ConcurrentRentAndDispose_IsThreadSafe()
    {
        int completed = 0;

        Parallel.For(0, 32, i =>
        {
            using SKBitmap bitmap = NativeBitmapBufferPool.CreateBitmap(80, 80, zeroInitialize: true);
            Assert.Equal(SKColors.Empty, bitmap.GetPixel(0, 0));
            bitmap.SetPixel(i % 80, i % 80, SKColors.Orange);
            Assert.Equal(SKColors.Orange, bitmap.GetPixel(i % 80, i % 80));
            Interlocked.Increment(ref completed);
        });

        Assert.Equal(32, completed);
    }
}
