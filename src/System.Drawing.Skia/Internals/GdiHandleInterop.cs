using System.Collections.Concurrent;
#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
using System.Runtime.InteropServices;
#endif
using SkiaSharp;

namespace System.Drawing.Internals;

internal static unsafe class GdiHandleInterop
{
    private sealed record ManagedFontHandle(
        string FamilyName,
        float SizeInPoints,
        FontStyle Style,
        byte GdiCharSet,
        bool GdiVerticalFont,
        FontFamily? PrivateFamily);

    private static readonly ConcurrentDictionary<nint, SKBitmap> s_managedBitmaps = new();
    private static readonly ConcurrentDictionary<nint, SKBitmap> s_managedIcons = new();
    private static readonly ConcurrentDictionary<nint, ManagedFontHandle> s_managedFonts = new();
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
            return CreateWindowsHbitmap(composited);
        }
#endif

        nint handle = AllocateSyntheticHandle();
        s_managedBitmaps[handle] = composited.Copy();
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
            return new Bitmap(managed.Copy());
        }

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows())
        {
            return new Bitmap(ReadWindowsHbitmap(hbitmap, hpalette));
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
            return CreateWindowsHicon(source);
        }
#endif

        nint handle = AllocateSyntheticHandle();
        s_managedIcons[handle] = source.Copy();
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
            return new Bitmap(managed.Copy());
        }

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows())
        {
            return new Bitmap(ReadWindowsHicon(hicon));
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
            nint hbitmap = LoadBitmapW(hinstance, bitmapName);
            if (hbitmap == 0)
            {
                throw new ArgumentException($"Bitmap resource '{bitmapName}' could not be loaded.", nameof(bitmapName));
            }

            try
            {
                return new Bitmap(ReadWindowsHbitmap(hbitmap, 0));
            }
            finally
            {
                DeleteObject(hbitmap);
            }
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
            nint winHandle = CreateWindowsHfont(font);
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
            return ReadWindowsHfont(hfont);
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
        if (OperatingSystem.IsWindows())
        {
            const uint ObjFont = 6;
            nint hfont = GetCurrentObject(hdc, ObjFont);
            if (hfont != 0)
            {
                return ReadWindowsHfont(hfont);
            }
        }
#endif

        return new Font(FontFamily.GenericSansSerif, 9f, FontStyle.Regular, GraphicsUnit.Point);
    }

    public static nint GetHalftonePalette()
    {
#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows())
        {
            nint dc = GetDC(0);
            if (dc != 0)
            {
                try
                {
                    nint palette = CreateHalftonePalette(dc);
                    if (palette != 0)
                    {
                        return palette;
                    }
                }
                finally
                {
                    ReleaseDC(0, dc);
                }
            }
        }
#endif

        return s_syntheticHalftonePalette;
    }

    public static (int Width, int Height, float DpiX, float DpiY) GetHdcMetrics(nint hdc)
    {
        float dpiX = SystemDisplayDpi.DpiX;
        float dpiY = SystemDisplayDpi.DpiY;
        int width = 1;
        int height = 1;

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows() && hdc != 0)
        {
            const int HorzRes = 8;
            const int VertRes = 10;
            const int LogPixelsX = 88;
            const int LogPixelsY = 90;

            int capX = GetDeviceCaps(hdc, LogPixelsX);
            int capY = GetDeviceCaps(hdc, LogPixelsY);
            if (capX > 0)
            {
                dpiX = capX;
            }

            if (capY > 0)
            {
                dpiY = capY;
            }

            int w = GetDeviceCaps(hdc, HorzRes);
            int h = GetDeviceCaps(hdc, VertRes);
            if (w > 0 && h > 0)
            {
                width = Math.Min(w, 4096);
                height = Math.Min(h, 4096);
            }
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
            if (GetClientRect(hwnd, out Rect rect))
            {
                int w = rect.Right - rect.Left;
                int h = rect.Bottom - rect.Top;
                if (w > 0 && h > 0)
                {
                    width = Math.Min(w, 4096);
                    height = Math.Min(h, 4096);
                }
            }

            nint dc = GetDC(hwnd);
            if (dc != 0)
            {
                try
                {
                    const int LogPixelsX = 88;
                    const int LogPixelsY = 90;
                    int capX = GetDeviceCaps(dc, LogPixelsX);
                    int capY = GetDeviceCaps(dc, LogPixelsY);
                    if (capX > 0)
                    {
                        dpiX = capX;
                    }

                    if (capY > 0)
                    {
                        dpiY = capY;
                    }
                }
                finally
                {
                    ReleaseDC(hwnd, dc);
                }
            }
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

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
    private static nint CreateWindowsHbitmap(SKBitmap source)
    {
        int width = source.Width;
        int height = source.Height;

        var bmi = new BitmapInfoHeader
        {
            Size = (uint)sizeof(BitmapInfoHeader),
            Width = width,
            Height = -height,
            Planes = 1,
            BitCount = 32,
            Compression = 0
        };

        nint dc = GetDC(0);
        try
        {
            nint hbitmap = CreateDIBSection(dc, ref bmi, 0, out nint bits, 0, 0);
            if (hbitmap == 0 || bits == 0)
            {
                throw new InvalidOperationException("CreateDIBSection failed.");
            }

            int byteCount = width * height * 4;
            Buffer.MemoryCopy((void*)source.GetPixels(), (void*)bits, byteCount, byteCount);
            return hbitmap;
        }
        finally
        {
            if (dc != 0)
            {
                ReleaseDC(0, dc);
            }
        }
    }

    private static SKBitmap ReadWindowsHbitmap(nint hbitmap, nint hpalette)
    {
        if (GetObjectBitmap(hbitmap, sizeof(GdiBitmap), out GdiBitmap bmpInfo) == 0
            || bmpInfo.Width <= 0
            || bmpInfo.Height <= 0)
        {
            throw new ArgumentException("Invalid Win32 HBITMAP handle.", nameof(hbitmap));
        }

        int width = bmpInfo.Width;
        int height = bmpInfo.Height;
        var result = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);

        var bmi = new BitmapInfoHeader
        {
            Size = (uint)sizeof(BitmapInfoHeader),
            Width = width,
            Height = -height,
            Planes = 1,
            BitCount = 32,
            Compression = 0
        };

        nint dc = GetDC(0);
        nint oldPalette = 0;
        try
        {
            if (hpalette != 0 && dc != 0)
            {
                oldPalette = SelectPalette(dc, hpalette, false);
                RealizePalette(dc);
            }

            int scanLines = GetDIBits(dc, hbitmap, 0, (uint)height, result.GetPixels(), ref bmi, 0);
            if (scanLines == 0)
            {
                result.Dispose();
                throw new InvalidOperationException("GetDIBits failed for HBITMAP.");
            }

            return result;
        }
        finally
        {
            if (oldPalette != 0 && dc != 0)
            {
                SelectPalette(dc, oldPalette, false);
            }

            if (dc != 0)
            {
                ReleaseDC(0, dc);
            }
        }
    }

    private static nint CreateWindowsHicon(SKBitmap source)
    {
        nint colorBmp = CreateWindowsHbitmap(source);
        nint maskBmp = CreateBitmap(source.Width, source.Height, 1, 1, 0);
        try
        {
            var iconInfo = new IconInfo
            {
                IsIcon = 1,
                XHotspot = 0,
                YHotspot = 0,
                MaskBitmap = maskBmp,
                ColorBitmap = colorBmp
            };

            nint hicon = CreateIconIndirect(ref iconInfo);
            if (hicon == 0)
            {
                throw new InvalidOperationException("CreateIconIndirect failed.");
            }

            return hicon;
        }
        finally
        {
            if (colorBmp != 0)
            {
                DeleteObject(colorBmp);
            }

            if (maskBmp != 0)
            {
                DeleteObject(maskBmp);
            }
        }
    }

    private static SKBitmap ReadWindowsHicon(nint hicon)
    {
        if (!GetIconInfo(hicon, out IconInfo info))
        {
            throw new ArgumentException("Invalid Win32 HICON handle.", nameof(hicon));
        }

        try
        {
            if (info.ColorBitmap != 0)
            {
                return ReadWindowsHbitmap(info.ColorBitmap, 0);
            }

            if (info.MaskBitmap != 0)
            {
                return ReadWindowsHbitmap(info.MaskBitmap, 0);
            }

            throw new InvalidOperationException("Icon contained no bitmap data.");
        }
        finally
        {
            if (info.ColorBitmap != 0)
            {
                DeleteObject(info.ColorBitmap);
            }

            if (info.MaskBitmap != 0)
            {
                DeleteObject(info.MaskBitmap);
            }
        }
    }

    private static nint CreateWindowsHfont(Font font)
    {
        int height = -(int)MathF.Round(font.SizeInPoints * SystemDisplayDpi.DpiY / SkiaExtensions.PointsPerInch);
        int weight = font.Bold ? 700 : 400;
        uint italic = font.Italic ? 1u : 0u;
        uint underline = font.Underline ? 1u : 0u;
        uint strikeOut = font.Strikeout ? 1u : 0u;
        string faceName = font.GdiVerticalFont ? "@" + font.Name : font.Name;

        nint hfont = CreateFontW(
            height,
            0,
            0,
            0,
            weight,
            italic,
            underline,
            strikeOut,
            font.GdiCharSet,
            0,
            0,
            0,
            0,
            faceName);

        if (hfont == 0)
        {
            throw new InvalidOperationException("CreateFontW failed.");
        }

        return hfont;
    }

    private static Font ReadWindowsHfont(nint hfont)
    {
        if (GetObjectLogFont(hfont, sizeof(LogFontW), out LogFontW lf) == 0)
        {
            throw new ArgumentException("Invalid Win32 HFONT handle.", nameof(hfont));
        }

        string faceName = new string(lf.FaceName).TrimEnd('\0');
        if (string.IsNullOrEmpty(faceName))
        {
            faceName = "Arial";
        }

        bool vertical = faceName.StartsWith('@');
        if (vertical)
        {
            faceName = faceName[1..];
        }

        FontStyle style = FontStyle.Regular;
        if (lf.Weight >= 600)
        {
            style |= FontStyle.Bold;
        }

        if (lf.Italic != 0)
        {
            style |= FontStyle.Italic;
        }

        if (lf.Underline != 0)
        {
            style |= FontStyle.Underline;
        }

        if (lf.StrikeOut != 0)
        {
            style |= FontStyle.Strikeout;
        }

        float pixelHeight = lf.Height != 0 ? MathF.Abs(lf.Height) : 12f;
        float emSizePoints = pixelHeight * SkiaExtensions.PointsPerInch / SystemDisplayDpi.DpiY;
        return new Font(faceName, emSizePoints, style, GraphicsUnit.Point, lf.CharSet, vertical);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public uint ClrUsed;
        public uint ClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GdiBitmap
    {
        public int Type;
        public int Width;
        public int Height;
        public int WidthBytes;
        public ushort Planes;
        public ushort BitsPixel;
        public nint Bits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IconInfo
    {
        public int IsIcon;
        public int XHotspot;
        public int YHotspot;
        public nint MaskBitmap;
        public nint ColorBitmap;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private struct LogFontW
    {
        public int Height;
        public int Width;
        public int Escapement;
        public int Orientation;
        public int Weight;
        public byte Italic;
        public byte Underline;
        public byte StrikeOut;
        public byte CharSet;
        public byte OutPrecision;
        public byte ClipPrecision;
        public byte Quality;
        public byte PitchAndFamily;
        public fixed char FaceName[32];
    }

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint hWnd, nint hDC);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(nint hWnd, out Rect lpRect);

    [DllImport("user32.dll")]
    private static extern bool GetIconInfo(nint hIcon, out IconInfo piconinfo);

    [DllImport("user32.dll")]
    private static extern nint CreateIconIndirect(ref IconInfo piconinfo);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint LoadBitmapW(nint hInstance, string lpBitmapName);

    [DllImport("gdi32.dll")]
    private static extern nint CreateDIBSection(nint hdc, ref BitmapInfoHeader pbmi, uint usage, out nint ppvBits, nint hSection, uint offset);

    [DllImport("gdi32.dll")]
    private static extern nint CreateBitmap(int nWidth, int nHeight, uint nPlanes, uint nBitCount, nint lpBits);

    [DllImport("gdi32.dll")]
    private static extern int GetDIBits(nint hdc, nint hbm, uint start, uint cLines, nint lpvBits, ref BitmapInfoHeader lpbmi, uint usage);

    [DllImport("gdi32.dll", EntryPoint = "GetObjectW")]
    private static extern int GetObjectBitmap(nint h, int c, out GdiBitmap pv);

    [DllImport("gdi32.dll", EntryPoint = "GetObjectW")]
    private static extern int GetObjectLogFont(nint h, int c, out LogFontW pv);

    [DllImport("gdi32.dll")]
    private static extern nint GetCurrentObject(nint hdc, uint type);

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateFontW(
        int cHeight,
        int cWidth,
        int cEscapement,
        int cOrientation,
        int cWeight,
        uint bItalic,
        uint bUnderline,
        uint bStrikeOut,
        uint iCharSet,
        uint iOutPrecision,
        uint iClipPrecision,
        uint iQuality,
        uint iPitchAndFamily,
        string pszFaceName);

    [DllImport("gdi32.dll")]
    private static extern nint CreateHalftonePalette(nint hdc);

    [DllImport("gdi32.dll")]
    private static extern nint SelectPalette(nint hdc, nint hPal, bool bForceBkgd);

    [DllImport("gdi32.dll")]
    private static extern uint RealizePalette(nint hdc);

    [DllImport("gdi32.dll")]
    private static extern int GetDeviceCaps(nint hdc, int index);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint ho);
#endif
}
