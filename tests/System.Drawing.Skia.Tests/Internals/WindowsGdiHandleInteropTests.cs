using System.Drawing.Internals;
using System.Runtime.InteropServices;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class WindowsGdiHandleInteropTests
{
    [Fact]
    public void CreateHbitmapAndReadHbitmap_RoundTripsPixelsWithAndWithoutPalette()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var source = new SKBitmap(8, 8, SKColorType.Bgra8888, SKAlphaType.Premul);
        source.Erase(new SKColor(12, 134, 210, 255));

        nint hbitmap = WindowsGdiHandleInterop.CreateHbitmap(source);
        nint palette = WindowsGdiHandleInterop.TryCreateHalftonePalette();
        try
        {
            Assert.NotEqual(0, hbitmap);
            Assert.NotEqual(0, palette);

            using SKBitmap readPlain = WindowsGdiHandleInterop.ReadHbitmap(hbitmap, 0);
            Assert.Equal(8, readPlain.Width);
            Assert.Equal(8, readPlain.Height);
            Assert.Equal(new SKColor(12, 134, 210, 255), readPlain.GetPixel(3, 4));

            using SKBitmap readWithPalette = WindowsGdiHandleInterop.ReadHbitmap(hbitmap, palette);
            Assert.Equal(8, readWithPalette.Width);
            Assert.Equal(8, readWithPalette.Height);
            Assert.Equal(new SKColor(12, 134, 210, 255), readWithPalette.GetPixel(3, 4));
        }
        finally
        {
            if (palette != 0)
            {
                WindowsGdiHandleInterop.DeleteWin32Object(palette);
            }

            if (hbitmap != 0)
            {
                WindowsGdiHandleInterop.DeleteWin32Object(hbitmap);
            }
        }
    }

    [Fact]
    public void ReadHbitmap_InvalidHandle_ThrowsArgumentException()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.Throws<ArgumentException>(() => WindowsGdiHandleInterop.ReadHbitmap(0, 0));
    }

    [Fact]
    public void LoadBitmapResource_MissingResource_ThrowsArgumentException()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.Throws<ArgumentException>(() => WindowsGdiHandleInterop.LoadBitmapResource(0, "MISSING_BITMAP_RESOURCE"));
    }

    [Fact]
    public void CreateHiconAndReadHicon_RoundTripsPixels()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var source = new SKBitmap(16, 16, SKColorType.Bgra8888, SKAlphaType.Premul);
        source.Erase(new SKColor(80, 160, 240, 255));

        nint hicon = WindowsGdiHandleInterop.CreateHicon(source);
        try
        {
            Assert.NotEqual(0, hicon);

            using SKBitmap read = WindowsGdiHandleInterop.ReadHicon(hicon);
            Assert.Equal(16, read.Width);
            Assert.Equal(16, read.Height);
            SKColor pixel = read.GetPixel(5, 5);
            Assert.Equal(80, pixel.Red);
            Assert.Equal(160, pixel.Green);
            Assert.Equal(240, pixel.Blue);
        }
        finally
        {
            if (hicon != 0)
            {
                _ = DestroyIcon(hicon);
            }
        }
    }

    [Fact]
    public void ReadHicon_InvalidHandle_ThrowsArgumentException()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.Throws<ArgumentException>(() => WindowsGdiHandleInterop.ReadHicon(0));
    }

    [Fact]
    public void CreateHfontAndReadHfont_RoundTripsStylesAndVerticalFlag()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        FontStyle style = FontStyle.Bold | FontStyle.Italic | FontStyle.Underline | FontStyle.Strikeout;
        using var font = new Font("Arial", 12f, style, GraphicsUnit.Point, gdiCharSet: 1, gdiVerticalFont: true);

        nint hfont = WindowsGdiHandleInterop.CreateHfont(font);
        try
        {
            Assert.NotEqual(0, hfont);

            using Font read = WindowsGdiHandleInterop.ReadHfont(hfont);
            Assert.Equal(style, read.Style);
            Assert.True(read.GdiVerticalFont);
            Assert.InRange(read.SizeInPoints, 10f, 14f);
        }
        finally
        {
            if (hfont != 0)
            {
                WindowsGdiHandleInterop.DeleteWin32Object(hfont);
            }
        }
    }

    [Fact]
    public void ReadHfont_InvalidHandle_ThrowsArgumentException()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.Throws<ArgumentException>(() => WindowsGdiHandleInterop.ReadHfont(0));
    }

    [Fact]
    public void TryReadFontFromHdc_ZeroReturnsNullAndLeasedDcReturnsFont()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.Null(WindowsGdiHandleInterop.TryReadFontFromHdc(0));

        using var backing = new SKBitmap(8, 8, SKColorType.Bgra8888, SKAlphaType.Premul);
        bool leased = WindowsGdiHandleInterop.TryLeaseMemoryDc(
            backing,
            8,
            8,
            out nint memDc,
            out nint hDib,
            out nint oldBmp,
            out nint dibBits);
        try
        {
            Assert.True(leased);

            using Font? dcFont = WindowsGdiHandleInterop.TryReadFontFromHdc(memDc);
            Assert.NotNull(dcFont);
            Assert.True(dcFont.SizeInPoints > 0f);
        }
        finally
        {
            if (leased)
            {
                WindowsGdiHandleInterop.ReleaseMemoryDc(backing, memDc, hDib, oldBmp, dibBits);
            }
        }
    }

    [Fact]
    public unsafe void LeasedMemoryDc_SyncsModifiedDibPixelsAndFixesZeroAlpha()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var backing = new SKBitmap(4, 4, SKColorType.Bgra8888, SKAlphaType.Premul);
        backing.Erase(SKColors.Empty);

        bool leased = WindowsGdiHandleInterop.TryLeaseMemoryDc(
            backing,
            4,
            4,
            out nint memDc,
            out nint hDib,
            out nint oldBmp,
            out nint dibBits);
        try
        {
            Assert.True(leased);
            Assert.NotEqual(0, memDc);
            Assert.NotEqual(0, hDib);
            Assert.NotEqual(0, dibBits);

            // Simulate a GDI draw that writes RGB with alpha=0 (0x00RRGGBB in BGRA memory layout).
            ((uint*)dibBits)[0] = 0x00FF_0000u;

            WindowsGdiHandleInterop.FlushAndSyncLeasedDib(backing, dibBits, repopulateSentinels: true);
            Assert.Equal(new SKColor(255, 0, 0, 255), backing.GetPixel(0, 0));

            WindowsGdiHandleInterop.RepopulateLeasedDib(backing, dibBits);
        }
        finally
        {
            if (leased)
            {
                WindowsGdiHandleInterop.ReleaseMemoryDc(backing, memDc, hDib, oldBmp, dibBits);
            }
        }
    }

    [Fact]
    public void BlitBitmapToNativeHdc_HandlesInvalidDcAndConvertsNonBgraSource()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var rgbaSource = new SKBitmap(4, 4, SKColorType.Rgba8888, SKAlphaType.Premul);
        rgbaSource.Erase(new SKColor(30, 200, 90, 255));

        // Zero DC should return safely without throwing.
        WindowsGdiHandleInterop.BlitBitmapToNativeHdc(rgbaSource, 0, new Rectangle(0, 0, 4, 4));

        using var backing = new SKBitmap(8, 8, SKColorType.Bgra8888, SKAlphaType.Premul);
        backing.Erase(SKColors.Empty);

        bool leased = WindowsGdiHandleInterop.TryLeaseMemoryDc(
            backing,
            8,
            8,
            out nint memDc,
            out nint hDib,
            out nint oldBmp,
            out nint dibBits);
        try
        {
            Assert.True(leased);
            WindowsGdiHandleInterop.BlitBitmapToNativeHdc(rgbaSource, memDc, new Rectangle(2, 2, 4, 4));
        }
        finally
        {
            if (leased)
            {
                WindowsGdiHandleInterop.ReleaseMemoryDc(backing, memDc, hDib, oldBmp, dibBits);
            }
        }

        SKColor pixel = backing.GetPixel(3, 3);
        Assert.Equal(30, pixel.Red);
        Assert.Equal(200, pixel.Green);
        Assert.Equal(90, pixel.Blue);
    }

    [Fact]
    public void QueryHdcAndHwndMetrics_PopulateValidValues()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var backing = new SKBitmap(8, 8, SKColorType.Bgra8888, SKAlphaType.Premul);
        bool leased = WindowsGdiHandleInterop.TryLeaseMemoryDc(
            backing,
            8,
            8,
            out nint memDc,
            out nint hDib,
            out nint oldBmp,
            out nint dibBits);
        try
        {
            Assert.True(leased);

            int width = 1;
            int height = 1;
            float dpiX = 0f;
            float dpiY = 0f;
            WindowsGdiHandleInterop.QueryHdcMetrics(memDc, ref width, ref height, ref dpiX, ref dpiY);

            Assert.True(width > 0);
            Assert.True(height > 0);
            Assert.InRange(dpiX, 48f, 480f);
            Assert.InRange(dpiY, 48f, 480f);

            int hwndW = 1;
            int hwndH = 1;
            float hwndDpiX = 0f;
            float hwndDpiY = 0f;
            WindowsGdiHandleInterop.QueryHwndMetrics(0, ref hwndW, ref hwndH, ref hwndDpiX, ref hwndDpiY);

            Assert.InRange(hwndDpiX, 48f, 480f);
            Assert.InRange(hwndDpiY, 48f, 480f);
        }
        finally
        {
            if (leased)
            {
                WindowsGdiHandleInterop.ReleaseMemoryDc(backing, memDc, hDib, oldBmp, dibBits);
            }
        }
    }

    [Fact]
    public void CreateHrgnAndReadHrgn_RoundTripsInfiniteEmptySingleAndMultiRectRegions()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var canvasBmp = new Bitmap(100, 100);
        using Graphics graphics = Graphics.FromImage(canvasBmp);

        // Infinite region
        using var infiniteRegion = new Region();
        nint hInfinite = WindowsGdiHandleInterop.CreateHrgn(infiniteRegion);
        try
        {
            using Region readInfinite = WindowsGdiHandleInterop.ReadHrgn(hInfinite);
            Assert.True(readInfinite.IsInfinite(graphics));
        }
        finally
        {
            WindowsGdiHandleInterop.DeleteWin32Object(hInfinite);
        }

        // Empty region
        using var emptyRegion = new Region();
        emptyRegion.MakeEmpty();
        nint hEmpty = WindowsGdiHandleInterop.CreateHrgn(emptyRegion);
        try
        {
            using Region readEmpty = WindowsGdiHandleInterop.ReadHrgn(hEmpty);
            Assert.True(readEmpty.IsEmpty(graphics));
        }
        finally
        {
            WindowsGdiHandleInterop.DeleteWin32Object(hEmpty);
        }

        // Single-rectangle region
        using var singleRect = new Region(new Rectangle(5, 10, 20, 30));
        nint hSingle = WindowsGdiHandleInterop.CreateHrgn(singleRect);
        try
        {
            using Region readSingle = WindowsGdiHandleInterop.ReadHrgn(hSingle);
            RectangleF bounds = readSingle.GetBounds(graphics);
            Assert.Equal(5f, bounds.X);
            Assert.Equal(10f, bounds.Y);
            Assert.Equal(20f, bounds.Width);
            Assert.Equal(30f, bounds.Height);
        }
        finally
        {
            WindowsGdiHandleInterop.DeleteWin32Object(hSingle);
        }

        // Multi-rectangle region
        using var multiRect = new Region(new Rectangle(0, 0, 10, 10));
        multiRect.Union(new Rectangle(30, 30, 10, 10));
        nint hMulti = WindowsGdiHandleInterop.CreateHrgn(multiRect);
        try
        {
            using Region readMulti = WindowsGdiHandleInterop.ReadHrgn(hMulti);
            Assert.True(readMulti.IsVisible(5, 5));
            Assert.True(readMulti.IsVisible(35, 35));
            Assert.False(readMulti.IsVisible(20, 20));
        }
        finally
        {
            WindowsGdiHandleInterop.DeleteWin32Object(hMulti);
        }
    }

    [Fact]
    public void ReadHrgn_InvalidHandle_ThrowsArgumentException()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.Throws<ArgumentException>(() => WindowsGdiHandleInterop.ReadHrgn(0));
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint hIcon);
}
