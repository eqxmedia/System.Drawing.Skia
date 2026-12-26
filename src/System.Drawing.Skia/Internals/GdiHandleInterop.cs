using System.Collections.Concurrent;
using System.Drawing.Drawing2D;
using SkiaSharp;

namespace System.Drawing.Internals;

internal static class GdiHandleInterop
{
    private sealed record ManagedFontHandle(
        string FamilyName,
        float SizeInPoints,
        FontStyle Style,
        byte GdiCharSet,
        bool GdiVerticalFont,
        FontFamily? PrivateFamily);

    private sealed class LeasedHdcSession
    {
        public required SKCanvas Canvas { get; init; }
        public required SKSurface? Surface { get; init; }
        public required Image? TargetImage { get; init; }
        public required SKBitmap BackingBitmap { get; init; }
        public required float DpiX { get; init; }
        public required float DpiY { get; init; }
        public nint MemDc { get; init; }
        public nint DibBitmap { get; init; }
        public nint OldBitmap { get; init; }
        public nint DibBits { get; init; }
    }

    private static readonly ConcurrentDictionary<nint, SKBitmap> s_managedBitmaps = new();
    private static readonly ConcurrentDictionary<nint, SKBitmap> s_managedIcons = new();
    private static readonly ConcurrentDictionary<nint, ManagedFontHandle> s_managedFonts = new();
    private static readonly ConcurrentDictionary<nint, byte[]> s_managedRegions = new();
    private static readonly ConcurrentDictionary<nint, LeasedHdcSession> s_leasedHdcs = new();
    private static long s_nextSyntheticHandle = 0x4000_0000L;
    private static readonly nint s_syntheticHalftonePalette = AllocateSyntheticHandle();

    private static nint AllocateSyntheticHandle()
        => (nint)Interlocked.Increment(ref s_nextSyntheticHandle);

    public static nint CreateHbitmap(SKBitmap source, Color background)
    {
        ArgumentNullException.ThrowIfNull(source);

        using SKBitmap composited = CompositeOnBackground(source, background);

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows())
        {
            return WindowsGdiHandleInterop.CreateHbitmap(composited);
        }
#endif

        nint handle = AllocateSyntheticHandle();
        s_managedBitmaps[handle] = SkiaBitmapCopy.Copy(composited);
        return handle;
    }

    public static Bitmap BitmapFromHbitmap(nint hbitmap, nint hpalette)
    {
        if (hbitmap == 0)
        {
            throw new ArgumentException("Invalid bitmap handle.", nameof(hbitmap));
        }

        if (s_managedBitmaps.TryGetValue(hbitmap, out SKBitmap? managed))
        {
            return new Bitmap(SkiaBitmapCopy.Copy(managed));
        }

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows())
        {
            return new Bitmap(WindowsGdiHandleInterop.ReadHbitmap(hbitmap, hpalette));
        }
#endif

        throw new ArgumentException("Unrecognized bitmap handle.", nameof(hbitmap));
    }

    public static nint CreateHicon(SKBitmap source)
    {
        ArgumentNullException.ThrowIfNull(source);

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows())
        {
            return WindowsGdiHandleInterop.CreateHicon(source);
        }
#endif

        nint handle = AllocateSyntheticHandle();
        s_managedIcons[handle] = SkiaBitmapCopy.Copy(source);
        return handle;
    }

    public static Bitmap BitmapFromHicon(nint hicon)
    {
        if (hicon == 0)
        {
            throw new ArgumentException("Invalid icon handle.", nameof(hicon));
        }

        if (s_managedIcons.TryGetValue(hicon, out SKBitmap? managed))
        {
            return new Bitmap(SkiaBitmapCopy.Copy(managed));
        }

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows())
        {
            return new Bitmap(WindowsGdiHandleInterop.ReadHicon(hicon));
        }
#endif

        throw new ArgumentException("Unrecognized icon handle.", nameof(hicon));
    }

    public static Bitmap BitmapFromResource(nint hinstance, string bitmapName)
    {
        ArgumentException.ThrowIfNullOrEmpty(bitmapName);

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows())
        {
            return new Bitmap(WindowsGdiHandleInterop.LoadBitmapResource(hinstance, bitmapName));
        }
#endif

        throw new PlatformNotSupportedException("Bitmap.FromResource requires Windows Win32 module resources.");
    }

    public static nint CreateHfont(Font font)
    {
        ArgumentNullException.ThrowIfNull(font);

        FontFamily? privateFamily = font.FontFamily.IsPrivateCollection ? font.FontFamily : null;

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows())
        {
            nint winHandle = WindowsGdiHandleInterop.CreateHfont(font);
            if (privateFamily is not null)
            {
                s_managedFonts[winHandle] = new ManagedFontHandle(
                    font.Name,
                    font.SizeInPoints,
                    font.Style,
                    font.GdiCharSet,
                    font.GdiVerticalFont,
                    privateFamily);
            }

            return winHandle;
        }
#endif

        nint handle = AllocateSyntheticHandle();
        s_managedFonts[handle] = new ManagedFontHandle(
            font.Name,
            font.SizeInPoints,
            font.Style,
            font.GdiCharSet,
            font.GdiVerticalFont,
            privateFamily);
        return handle;
    }

    public static Font FontFromHfont(nint hfont)
    {
        if (hfont == 0)
        {
            throw new ArgumentException("Invalid font handle.", nameof(hfont));
        }

        if (s_managedFonts.TryGetValue(hfont, out ManagedFontHandle? managed))
        {
            if (managed.PrivateFamily is not null)
            {
                return new Font(
                    managed.PrivateFamily,
                    managed.SizeInPoints,
                    managed.Style,
                    GraphicsUnit.Point,
                    managed.GdiCharSet,
                    managed.GdiVerticalFont);
            }

            return new Font(
                managed.FamilyName,
                managed.SizeInPoints,
                managed.Style,
                GraphicsUnit.Point,
                managed.GdiCharSet,
                managed.GdiVerticalFont);
        }

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows())
        {
            return WindowsGdiHandleInterop.ReadHfont(hfont);
        }
#endif

        throw new ArgumentException("Unrecognized font handle.", nameof(hfont));
    }

    public static Font FontFromHdc(nint hdc)
    {
        if (hdc == 0)
        {
            throw new ArgumentException("Invalid device context handle.", nameof(hdc));
        }

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows() && WindowsGdiHandleInterop.TryReadFontFromHdc(hdc) is { } winFont)
        {
            return winFont;
        }
#endif

        return new Font(FontFamily.GenericSansSerif, 9f, FontStyle.Regular, GraphicsUnit.Point);
    }

    public static nint GetHalftonePalette()
    {
#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows())
        {
            nint palette = WindowsGdiHandleInterop.TryCreateHalftonePalette();
            if (palette != 0)
            {
                return palette;
            }
        }
#endif

        return s_syntheticHalftonePalette;
    }

    public static nint AcquireHdc(SKCanvas canvas, SKSurface? surface, Image? targetImage, float dpiX, float dpiY)
    {
        ArgumentNullException.ThrowIfNull(canvas);

        (int width, int height) = ResolveHdcDimensions(canvas, surface, targetImage);
        SKBitmap backing = CreateHdcBackingBitmap(surface, targetImage, width, height);

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows()
            && WindowsGdiHandleInterop.TryLeaseMemoryDc(
                backing,
                width,
                height,
                out nint memDc,
                out nint hDib,
                out nint oldBmp,
                out nint dibBits))
        {
            s_leasedHdcs[memDc] = new LeasedHdcSession
            {
                Canvas = canvas,
                Surface = surface,
                TargetImage = targetImage,
                BackingBitmap = backing,
                DpiX = dpiX,
                DpiY = dpiY,
                MemDc = memDc,
                DibBitmap = hDib,
                OldBitmap = oldBmp,
                DibBits = dibBits,
            };
            return memDc;
        }
#endif

        nint syntheticHdc = AllocateSyntheticHandle();
        s_leasedHdcs[syntheticHdc] = new LeasedHdcSession
        {
            Canvas = canvas,
            Surface = surface,
            TargetImage = targetImage,
            BackingBitmap = backing,
            DpiX = dpiX,
            DpiY = dpiY,
        };
        return syntheticHdc;
    }

    private static (int Width, int Height) ResolveHdcDimensions(SKCanvas canvas, SKSurface? surface, Image? targetImage)
    {
        if (targetImage?.NativeBitmap is { } targetBmp)
        {
            return (Math.Max(1, targetBmp.Width), Math.Max(1, targetBmp.Height));
        }

        if (surface is not null)
        {
            using SKPixmap? pix = surface.PeekPixels();
            if (pix is not null)
            {
                return (Math.Max(1, pix.Width), Math.Max(1, pix.Height));
            }

            return (1, 1);
        }

        SKRectI devBounds = canvas.DeviceClipBounds;
        if (devBounds.Right > 0 && devBounds.Bottom > 0)
        {
            return (Math.Clamp(devBounds.Right, 1, 4096), Math.Clamp(devBounds.Bottom, 1, 4096));
        }

        return (1, 1);
    }

    private static SKBitmap CreateHdcBackingBitmap(SKSurface? surface, Image? targetImage, int width, int height)
    {
        var backing = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        if (targetImage?.NativeBitmap is { } imgBmp)
        {
            CopyImageToBackingBitmap(imgBmp, backing, width, height);
            return backing;
        }

        backing.Erase(SKColors.Empty);
        if (surface is not null)
        {
            surface.ReadPixels(backing.Info, backing.GetPixels(), backing.RowBytes, 0, 0);
        }

        return backing;
    }

    private static void CopyImageToBackingBitmap(SKBitmap source, SKBitmap backing, int width, int height)
    {
        if (source.ColorType == SKColorType.Bgra8888
            && source.AlphaType == SKAlphaType.Premul
            && source.Width == width
            && source.Height == height)
        {
            source.GetPixelSpan().CopyTo(backing.GetPixelSpan());
            return;
        }

        backing.Erase(SKColors.Empty);
        using var bc = new SKCanvas(backing);
        bc.DrawBitmap(source, 0f, 0f);
    }

    public static void ReleaseHdc(nint hdc)
    {
        if (hdc == 0 || !s_leasedHdcs.TryRemove(hdc, out LeasedHdcSession? session))
        {
            return;
        }

        try
        {
            int width = session.BackingBitmap.Width;
            int height = session.BackingBitmap.Height;

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
            if (OperatingSystem.IsWindows() && session.MemDc != 0 && session.DibBits != 0)
            {
                WindowsGdiHandleInterop.ReleaseMemoryDc(
                    session.BackingBitmap,
                    session.MemDc,
                    session.DibBitmap,
                    session.OldBitmap,
                    session.DibBits);
            }
#endif

            if (session.TargetImage?.NativeBitmap is { } targetBmp)
            {
                if (targetBmp.ColorType == SKColorType.Bgra8888
                    && targetBmp.AlphaType == SKAlphaType.Premul
                    && targetBmp.Width == width
                    && targetBmp.Height == height)
                {
                    session.BackingBitmap.GetPixelSpan().CopyTo(targetBmp.GetPixelSpan());
                }
                else
                {
                    using var tc = new SKCanvas(targetBmp);
                    using var srcPaint = new SKPaint { BlendMode = SKBlendMode.Src };
                    tc.DrawBitmap(session.BackingBitmap, 0f, 0f, srcPaint);
                }

                session.TargetImage.InvalidateCachedImage();
            }
            else
            {
                session.Canvas.Save();
                session.Canvas.ResetMatrix();
                using var srcPaint = new SKPaint { BlendMode = SKBlendMode.Src };
                session.Canvas.DrawBitmap(session.BackingBitmap, 0f, 0f, srcPaint);
                session.Canvas.Restore();
                session.Surface?.Flush();
            }
        }
        finally
        {
            session.BackingBitmap.Dispose();
        }
    }

    public static void CopyLeasedHdcToSurface(nint hdc, SKSurface surface)
    {
        if (hdc == 0 || !s_leasedHdcs.TryGetValue(hdc, out LeasedHdcSession? session))
        {
            return;
        }

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows() && session.DibBits != 0)
        {
            WindowsGdiHandleInterop.FlushAndSyncLeasedDib(session.BackingBitmap, session.DibBits, repopulateSentinels: true);
        }
#endif

        using var srcPaint = new SKPaint { BlendMode = SKBlendMode.Src };
        surface.Canvas.DrawBitmap(session.BackingBitmap, 0f, 0f, srcPaint);
    }

    public static void BlitSurfaceToHdc(SKSurface surface, nint targetDc)
    {
        if (targetDc == 0)
        {
            return;
        }

        using SKPixmap? pix = surface.PeekPixels();
        if (pix is null || pix.Width <= 0 || pix.Height <= 0)
        {
            return;
        }

        using var bmp = new SKBitmap(pix.Width, pix.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        if (surface.ReadPixels(bmp.Info, bmp.GetPixels(), bmp.RowBytes, 0, 0))
        {
            BlitBitmapToHdc(bmp, targetDc, new Rectangle(0, 0, bmp.Width, bmp.Height));
        }
    }

    public static void BlitBitmapToHdc(SKBitmap source, nint targetDc, Rectangle destRect)
    {
        if (targetDc == 0 || source.Width <= 0 || source.Height <= 0 || destRect.Width <= 0 || destRect.Height <= 0)
        {
            return;
        }

        if (s_leasedHdcs.TryGetValue(targetDc, out LeasedHdcSession? session))
        {
#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
            if (OperatingSystem.IsWindows() && session.DibBits != 0)
            {
                WindowsGdiHandleInterop.FlushAndSyncLeasedDib(session.BackingBitmap, session.DibBits, repopulateSentinels: false);
            }
#endif

            using (var bc = new SKCanvas(session.BackingBitmap))
            {
                bc.DrawBitmap(source, new SKRect(destRect.Left, destRect.Top, destRect.Right, destRect.Bottom));
            }

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
            if (OperatingSystem.IsWindows() && session.DibBits != 0)
            {
                WindowsGdiHandleInterop.RepopulateLeasedDib(session.BackingBitmap, session.DibBits);
            }
#endif

            return;
        }

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows())
        {
            WindowsGdiHandleInterop.BlitBitmapToNativeHdc(source, targetDc, destRect);
        }
#endif
    }

    public static nint CreateHrgn(Region region, Graphics graphics)
    {
        ArgumentNullException.ThrowIfNull(region);
        ArgumentNullException.ThrowIfNull(graphics);

        using Region transformed = region.Clone();
        using Matrix matrix = graphics.Transform;
        if (!matrix.IsIdentity)
        {
            transformed.Transform(matrix);
        }

        byte[] regionBytes = transformed.GetRegionData().Data ?? [];

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows())
        {
            nint winHrgn = WindowsGdiHandleInterop.CreateHrgn(transformed);
            if (winHrgn != 0)
            {
                s_managedRegions[winHrgn] = regionBytes;
                return winHrgn;
            }
        }
#endif

        nint handle = AllocateSyntheticHandle();
        s_managedRegions[handle] = regionBytes;
        return handle;
    }

    public static Region RegionFromHrgn(nint hrgn)
    {
        if (hrgn == 0)
        {
            throw new ArgumentException("Invalid region handle.", nameof(hrgn));
        }

        if (s_managedRegions.TryGetValue(hrgn, out byte[]? data))
        {
            return new Region(new RegionData((byte[])data.Clone()));
        }

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows())
        {
            return WindowsGdiHandleInterop.ReadHrgn(hrgn);
        }
#endif

        throw new ArgumentException("Unrecognized region handle.", nameof(hrgn));
    }

    public static void ReleaseHrgn(nint hrgn)
    {
        if (hrgn == 0)
        {
            throw new ArgumentNullException(nameof(hrgn));
        }

        s_managedRegions.TryRemove(hrgn, out _);

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows())
        {
            WindowsGdiHandleInterop.DeleteWin32Object(hrgn);
        }
#endif
    }

    public static (int Width, int Height, float DpiX, float DpiY) GetHdcMetrics(nint hdc)
    {
        if (hdc != 0 && s_leasedHdcs.TryGetValue(hdc, out LeasedHdcSession? leased))
        {
            float dcDpiX = SystemDisplayDpi.DpiX;
            float dcDpiY = SystemDisplayDpi.DpiY;
#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
            if (OperatingSystem.IsWindows() && leased.MemDc != 0)
            {
                WindowsGdiHandleInterop.QueryHdcDpi(leased.MemDc, ref dcDpiX, ref dcDpiY);
            }
#endif
            return (leased.BackingBitmap.Width, leased.BackingBitmap.Height, dcDpiX, dcDpiY);
        }

        float dpiX = SystemDisplayDpi.DpiX;
        float dpiY = SystemDisplayDpi.DpiY;
        int width = 1;
        int height = 1;

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows() && hdc != 0)
        {
            WindowsGdiHandleInterop.QueryHdcMetrics(hdc, ref width, ref height, ref dpiX, ref dpiY);
        }
#endif

        return (width, height, dpiX, dpiY);
    }

    public static (int Width, int Height, float DpiX, float DpiY) GetHwndMetrics(nint hwnd)
    {
        float dpiX = SystemDisplayDpi.DpiX;
        float dpiY = SystemDisplayDpi.DpiY;
        int width = 1;
        int height = 1;

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows() && hwnd != 0)
        {
            WindowsGdiHandleInterop.QueryHwndMetrics(hwnd, ref width, ref height, ref dpiX, ref dpiY);
        }
#endif

        return (width, height, dpiX, dpiY);
    }

    private static SKBitmap CompositeOnBackground(SKBitmap source, Color background)
    {
        var result = new SKBitmap(source.Width, source.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(result);
        canvas.Clear(background.ToSKColor());
        canvas.DrawBitmap(source, 0f, 0f);
        return result;
    }
}
