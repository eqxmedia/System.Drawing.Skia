using System.Drawing.Internals;
using System.Runtime.InteropServices;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class GdiHandleInteropTests
{
    private const nint UnrecognizedHandle = 0x7FFF_1234;

    [Fact]
    public void CreateHbitmap_NullSource_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => GdiHandleInterop.CreateHbitmap(null!, Color.White));
    }

    [Fact]
    public void CreateHbitmapAndBitmapFromHbitmap_RoundTripsCompositedColor()
    {
        using var source = new SKBitmap(8, 6, SKColorType.Bgra8888, SKAlphaType.Premul);
        source.Erase(SKColors.Transparent);
        source.SetPixel(2, 3, new SKColor(200, 50, 25, 255));

        Color background = Color.FromArgb(255, 10, 20, 30);
        nint hbitmap = GdiHandleInterop.CreateHbitmap(source, background);
        try
        {
            Assert.NotEqual(0, hbitmap);

            using Bitmap roundTripped = GdiHandleInterop.BitmapFromHbitmap(hbitmap, 0);

            Assert.Equal(8, roundTripped.Width);
            Assert.Equal(6, roundTripped.Height);

            Color bgPixel = roundTripped.GetPixel(0, 0);
            Assert.Equal(10, bgPixel.R);
            Assert.Equal(20, bgPixel.G);
            Assert.Equal(30, bgPixel.B);

            Color fgPixel = roundTripped.GetPixel(2, 3);
            Assert.Equal(200, fgPixel.R);
            Assert.Equal(50, fgPixel.G);
            Assert.Equal(25, fgPixel.B);
        }
        finally
        {
            if (OperatingSystem.IsWindows())
            {
                WindowsGdiHandleInterop.DeleteWin32Object(hbitmap);
            }
        }
    }

    [Fact]
    public void BitmapFromHbitmap_InvalidHandles_ThrowArgumentException()
    {
        Assert.Throws<ArgumentException>(() => GdiHandleInterop.BitmapFromHbitmap(0, 0));
        Assert.Throws<ArgumentException>(() => GdiHandleInterop.BitmapFromHbitmap(UnrecognizedHandle, 0));
    }

    [Fact]
    public void CreateHicon_NullSource_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => GdiHandleInterop.CreateHicon(null!));
    }

    [Fact]
    public void CreateHiconAndBitmapFromHicon_RoundTripsBitmap()
    {
        using var source = new SKBitmap(16, 16, SKColorType.Bgra8888, SKAlphaType.Premul);
        source.Erase(new SKColor(40, 120, 200, 255));

        nint hicon = GdiHandleInterop.CreateHicon(source);
        try
        {
            Assert.NotEqual(0, hicon);

            using Bitmap roundTripped = GdiHandleInterop.BitmapFromHicon(hicon);

            Assert.Equal(16, roundTripped.Width);
            Assert.Equal(16, roundTripped.Height);

            Color pixel = roundTripped.GetPixel(4, 4);
            Assert.Equal(40, pixel.R);
            Assert.Equal(120, pixel.G);
            Assert.Equal(200, pixel.B);
        }
        finally
        {
            if (OperatingSystem.IsWindows())
            {
                _ = DestroyIcon(hicon);
            }
        }
    }

    [Fact]
    public void BitmapFromHicon_InvalidHandles_ThrowArgumentException()
    {
        Assert.Throws<ArgumentException>(() => GdiHandleInterop.BitmapFromHicon(0));
        Assert.Throws<ArgumentException>(() => GdiHandleInterop.BitmapFromHicon(UnrecognizedHandle));
    }

    [Fact]
    public void BitmapFromResource_InvalidArguments_ThrowExpectedException()
    {
        Assert.Throws<ArgumentNullException>(() => GdiHandleInterop.BitmapFromResource(0, null!));
        Assert.Throws<ArgumentException>(() => GdiHandleInterop.BitmapFromResource(0, string.Empty));

        if (OperatingSystem.IsWindows())
        {
            Assert.Throws<ArgumentException>(() => GdiHandleInterop.BitmapFromResource(0, "NON_EXISTENT_BITMAP_RESOURCE"));
        }
        else
        {
            Assert.Throws<PlatformNotSupportedException>(() => GdiHandleInterop.BitmapFromResource(0, "NON_EXISTENT_BITMAP_RESOURCE"));
        }
    }

    [Fact]
    public void CreateHfont_NullFont_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => GdiHandleInterop.CreateHfont(null!));
    }

    [Fact]
    public void CreateHfontAndFontFromHfont_RoundTripsStyleAndSize()
    {
        using var font = new Font(FontFamily.GenericSansSerif, 14f, FontStyle.Bold | FontStyle.Italic, GraphicsUnit.Point);

        nint hfont = GdiHandleInterop.CreateHfont(font);
        try
        {
            Assert.NotEqual(0, hfont);

            using Font roundTripped = GdiHandleInterop.FontFromHfont(hfont);

            Assert.True(roundTripped.Bold);
            Assert.True(roundTripped.Italic);
            Assert.InRange(roundTripped.SizeInPoints, 12f, 16f);
        }
        finally
        {
            if (OperatingSystem.IsWindows())
            {
                WindowsGdiHandleInterop.DeleteWin32Object(hfont);
            }
        }
    }

    [Fact]
    public void FontFromHfont_InvalidHandles_ThrowArgumentException()
    {
        Assert.Throws<ArgumentException>(() => GdiHandleInterop.FontFromHfont(0));
        Assert.Throws<ArgumentException>(() => GdiHandleInterop.FontFromHfont(UnrecognizedHandle));
    }

    [Fact]
    public void FontFromHdc_ZeroThrowsAndNonZeroReturnsValidFont()
    {
        Assert.Throws<ArgumentException>(() => GdiHandleInterop.FontFromHdc(0));

        using Font fallbackFont = GdiHandleInterop.FontFromHdc(UnrecognizedHandle);
        Assert.NotNull(fallbackFont);
        Assert.True(fallbackFont.SizeInPoints > 0f);
    }

    [Fact]
    public void GetHalftonePalette_ReturnsNonZeroHandle()
    {
        nint palette = GdiHandleInterop.GetHalftonePalette();
        try
        {
            Assert.NotEqual(0, palette);
        }
        finally
        {
            if (OperatingSystem.IsWindows())
            {
                WindowsGdiHandleInterop.DeleteWin32Object(palette);
            }
        }
    }

    [Fact]
    public void AcquireHdc_NullCanvas_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => GdiHandleInterop.AcquireHdc(null!, null, null, 96f, 96f));
    }

    [Fact]
    public void AcquireAndReleaseHdc_WithTargetBitmap_PreservesMetricsAndBlitsPixels()
    {
        using var target = new Bitmap(12, 10);
        target.SetPixel(1, 1, Color.FromArgb(255, 10, 120, 230));

        using var canvas = new SKCanvas(target.NativeBitmap!);
        nint hdc = GdiHandleInterop.AcquireHdc(canvas, null, target, 96f, 96f);
        try
        {
            Assert.NotEqual(0, hdc);

            (int width, int height, float dpiX, float dpiY) = GdiHandleInterop.GetHdcMetrics(hdc);
            Assert.Equal(12, width);
            Assert.Equal(10, height);
            Assert.True(dpiX > 0f);
            Assert.True(dpiY > 0f);

            using var overlay = new SKBitmap(4, 4, SKColorType.Bgra8888, SKAlphaType.Premul);
            overlay.Erase(new SKColor(220, 30, 40, 255));
            GdiHandleInterop.BlitBitmapToHdc(overlay, hdc, new Rectangle(4, 4, 4, 4));
        }
        finally
        {
            GdiHandleInterop.ReleaseHdc(hdc);
        }

        Color originalPixel = target.GetPixel(1, 1);
        Assert.Equal(10, originalPixel.R);
        Assert.Equal(120, originalPixel.G);
        Assert.Equal(230, originalPixel.B);

        Color blittedPixel = target.GetPixel(5, 5);
        Assert.Equal(220, blittedPixel.R);
        Assert.Equal(30, blittedPixel.G);
        Assert.Equal(40, blittedPixel.B);
    }

    [Fact]
    public void AcquireHdc_WithSurface_CopyLeasedHdcToSurfaceAndBlitSurfaceToHdc_WorkCleanly()
    {
        using var surface = SKSurface.Create(new SKImageInfo(10, 8, SKColorType.Bgra8888, SKAlphaType.Premul));
        surface.Canvas.Clear(new SKColor(15, 180, 90, 255));

        nint hdc = GdiHandleInterop.AcquireHdc(surface.Canvas, surface, null, 96f, 96f);
        try
        {
            Assert.NotEqual(0, hdc);

            using var copyTarget = SKSurface.Create(new SKImageInfo(10, 8, SKColorType.Bgra8888, SKAlphaType.Premul));
            GdiHandleInterop.CopyLeasedHdcToSurface(hdc, copyTarget);

            using var snapshot = new SKBitmap(10, 8, SKColorType.Bgra8888, SKAlphaType.Premul);
            Assert.True(copyTarget.ReadPixels(snapshot.Info, snapshot.GetPixels(), snapshot.RowBytes, 0, 0));
            SKColor copied = snapshot.GetPixel(3, 3);
            Assert.Equal(15, copied.Red);
            Assert.Equal(180, copied.Green);
            Assert.Equal(90, copied.Blue);

            using var blitSource = SKSurface.Create(new SKImageInfo(10, 8, SKColorType.Bgra8888, SKAlphaType.Premul));
            blitSource.Canvas.Clear(new SKColor(70, 80, 240, 255));
            GdiHandleInterop.BlitSurfaceToHdc(blitSource, hdc);
        }
        finally
        {
            GdiHandleInterop.ReleaseHdc(hdc);
        }

        using var finalBmp = new SKBitmap(10, 8, SKColorType.Bgra8888, SKAlphaType.Premul);
        Assert.True(surface.ReadPixels(finalBmp.Info, finalBmp.GetPixels(), finalBmp.RowBytes, 0, 0));
        SKColor finalPixel = finalBmp.GetPixel(2, 2);
        Assert.Equal(70, finalPixel.Red);
        Assert.Equal(80, finalPixel.Green);
        Assert.Equal(240, finalPixel.Blue);
    }

    [Fact]
    public void AcquireAndReleaseHdc_CanvasOnly_CompletesCleanly()
    {
        using var backing = new SKBitmap(8, 8, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(backing);

        nint hdc = GdiHandleInterop.AcquireHdc(canvas, null, null, 96f, 96f);
        try
        {
            Assert.NotEqual(0, hdc);
        }
        finally
        {
            GdiHandleInterop.ReleaseHdc(hdc);
        }

        // Calling ReleaseHdc / Copy / Blit with zero or already-released handles is a safe no-op.
        GdiHandleInterop.ReleaseHdc(0);
        GdiHandleInterop.ReleaseHdc(hdc);
        GdiHandleInterop.BlitBitmapToHdc(backing, 0, new Rectangle(0, 0, 8, 8));
        GdiHandleInterop.BlitBitmapToHdc(backing, UnrecognizedHandle, new Rectangle(0, 0, 0, 0));
    }

    [Fact]
    public void CreateHrgnRegionFromHrgnAndReleaseHrgn_RoundTripsTransformedRegion()
    {
        using var bitmap = new Bitmap(100, 100);
        using Graphics graphics = Graphics.FromImage(bitmap);
        graphics.TranslateTransform(10f, 20f);

        using var region = new Region(new Rectangle(5, 5, 20, 15));

        nint hrgn = GdiHandleInterop.CreateHrgn(region, graphics);
        try
        {
            Assert.NotEqual(0, hrgn);

            using Region roundTripped = GdiHandleInterop.RegionFromHrgn(hrgn);
            graphics.ResetTransform();
            RectangleF bounds = roundTripped.GetBounds(graphics);

            Assert.Equal(15f, bounds.X, precision: 0);
            Assert.Equal(25f, bounds.Y, precision: 0);
            Assert.Equal(20f, bounds.Width, precision: 0);
            Assert.Equal(15f, bounds.Height, precision: 0);
        }
        finally
        {
            GdiHandleInterop.ReleaseHrgn(hrgn);
        }
    }

    [Fact]
    public void RegionHrgnMethods_InvalidArguments_ThrowExpectedExceptions()
    {
        using var bitmap = new Bitmap(16, 16);
        using Graphics graphics = Graphics.FromImage(bitmap);
        using var region = new Region(new Rectangle(0, 0, 8, 8));

        Assert.Throws<ArgumentNullException>(() => GdiHandleInterop.CreateHrgn(null!, graphics));
        Assert.Throws<ArgumentNullException>(() => GdiHandleInterop.CreateHrgn(region, null!));
        Assert.Throws<ArgumentException>(() => GdiHandleInterop.RegionFromHrgn(0));
        Assert.Throws<ArgumentException>(() => GdiHandleInterop.RegionFromHrgn(UnrecognizedHandle));
        Assert.Throws<ArgumentNullException>(() => GdiHandleInterop.ReleaseHrgn(0));
    }

    [Fact]
    public void GetHdcMetricsAndGetHwndMetrics_ZeroHandles_ReturnDefaultMetrics()
    {
        (int hdcW, int hdcH, float hdcDpiX, float hdcDpiY) = GdiHandleInterop.GetHdcMetrics(0);
        (int hwndW, int hwndH, float hwndDpiX, float hwndDpiY) = GdiHandleInterop.GetHwndMetrics(0);

        Assert.Equal(1, hdcW);
        Assert.Equal(1, hdcH);
        Assert.InRange(hdcDpiX, 48f, 480f);
        Assert.InRange(hdcDpiY, 48f, 480f);

        Assert.Equal(1, hwndW);
        Assert.Equal(1, hwndH);
        Assert.InRange(hwndDpiX, 48f, 480f);
        Assert.InRange(hwndDpiY, 48f, 480f);
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint hIcon);
}
