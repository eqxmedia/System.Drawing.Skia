#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
using System.Buffers.Binary;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text;
using SkiaSharp;

namespace System.Drawing.Internals;

internal static class WindowsGdiHandleInterop
{
    private const int LogFontWByteSize = 92;

    public static nint CreateHbitmap(SKBitmap source)
    {
        int width = source.Width;
        int height = source.Height;

        var bmi = new BitmapInfoHeader
        {
            Size = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
            Width = width,
            Height = -height,
            Planes = 1,
            BitCount = 32,
            Compression = 0,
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
            byte[] pixels = new byte[byteCount];
            source.GetPixelSpan().Slice(0, byteCount).CopyTo(pixels);
            Marshal.Copy(pixels, 0, bits, byteCount);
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

    public static SKBitmap ReadHbitmap(nint hbitmap, nint hpalette)
    {
        if (GetObjectBitmap(hbitmap, Marshal.SizeOf<GdiBitmap>(), out GdiBitmap bmpInfo) == 0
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
            Size = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
            Width = width,
            Height = -height,
            Planes = 1,
            BitCount = 32,
            Compression = 0,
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

    public static SKBitmap LoadBitmapResource(nint hinstance, string bitmapName)
    {
        nint hbitmap = LoadBitmapW(hinstance, bitmapName);
        if (hbitmap == 0)
        {
            throw new ArgumentException($"Bitmap resource '{bitmapName}' could not be loaded.", nameof(bitmapName));
        }

        try
        {
            return ReadHbitmap(hbitmap, 0);
        }
        finally
        {
            DeleteObject(hbitmap);
        }
    }

    public static nint CreateHicon(SKBitmap source)
    {
        nint colorBmp = CreateHbitmap(source);
        nint maskBmp = CreateBitmap(source.Width, source.Height, 1, 1, 0);
        try
        {
            var iconInfo = new IconInfo
            {
                IsIcon = 1,
                XHotspot = 0,
                YHotspot = 0,
                MaskBitmap = maskBmp,
                ColorBitmap = colorBmp,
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

    public static SKBitmap ReadHicon(nint hicon)
    {
        if (!GetIconInfo(hicon, out IconInfo info))
        {
            throw new ArgumentException("Invalid Win32 HICON handle.", nameof(hicon));
        }

        try
        {
            if (info.ColorBitmap != 0)
            {
                return ReadHbitmap(info.ColorBitmap, 0);
            }

            if (info.MaskBitmap != 0)
            {
                return ReadHbitmap(info.MaskBitmap, 0);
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

    public static nint CreateHfont(Font font)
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

    public static Font ReadHfont(nint hfont)
    {
        byte[] lfBytes = new byte[LogFontWByteSize];
        if (GetObjectLogFont(hfont, lfBytes.Length, lfBytes) == 0)
        {
            throw new ArgumentException("Invalid Win32 HFONT handle.", nameof(hfont));
        }

        int lfHeight = BinaryPrimitives.ReadInt32LittleEndian(lfBytes.AsSpan(0, 4));
        int lfWeight = BinaryPrimitives.ReadInt32LittleEndian(lfBytes.AsSpan(16, 4));
        byte lfItalic = lfBytes[20];
        byte lfUnderline = lfBytes[21];
        byte lfStrikeOut = lfBytes[22];
        byte lfCharSet = lfBytes[23];

        string rawFaceName = Encoding.Unicode.GetString(lfBytes, 28, 64);
        int nulIdx = rawFaceName.IndexOf('\0');
        string faceName = nulIdx >= 0 ? rawFaceName[..nulIdx] : rawFaceName;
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
        if (lfWeight >= 600)
        {
            style |= FontStyle.Bold;
        }

        if (lfItalic != 0)
        {
            style |= FontStyle.Italic;
        }

        if (lfUnderline != 0)
        {
            style |= FontStyle.Underline;
        }

        if (lfStrikeOut != 0)
        {
            style |= FontStyle.Strikeout;
        }

        float pixelHeight = lfHeight != 0 ? MathF.Abs(lfHeight) : 12f;
        float emSizePoints = pixelHeight * SkiaExtensions.PointsPerInch / SystemDisplayDpi.DpiY;
        return new Font(faceName, emSizePoints, style, GraphicsUnit.Point, lfCharSet, vertical);
    }

    public static Font? TryReadFontFromHdc(nint hdc)
    {
        const uint ObjFont = 6;
        nint hfont = GetCurrentObject(hdc, ObjFont);
        return hfont != 0 ? ReadHfont(hfont) : null;
    }

    public static nint TryCreateHalftonePalette()
    {
        nint dc = GetDC(0);
        if (dc == 0)
        {
            return 0;
        }

        try
        {
            return CreateHalftonePalette(dc);
        }
        finally
        {
            ReleaseDC(0, dc);
        }
    }

    public static bool TryLeaseMemoryDc(
        SKBitmap backing,
        int width,
        int height,
        out nint memDc,
        out nint hDib,
        out nint oldBmp,
        out nint dibBits)
    {
        memDc = CreateCompatibleDC(0);
        hDib = 0;
        oldBmp = 0;
        dibBits = 0;
        if (memDc == 0)
        {
            return false;
        }

        var bmi = new BitmapInfoHeader
        {
            Size = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
            Width = width,
            Height = -height,
            Planes = 1,
            BitCount = 32,
            Compression = 0,
        };

        hDib = CreateDIBSection(memDc, ref bmi, 0, out dibBits, 0, 0);
        if (hDib != 0 && dibBits != 0)
        {
            oldBmp = SelectObject(memDc, hDib);
            PopulateDibSentinelPixels(backing, dibBits, width * height);
            return true;
        }

        if (hDib != 0)
        {
            DeleteObject(hDib);
        }

        DeleteDC(memDc);
        memDc = 0;
        hDib = 0;
        dibBits = 0;
        return false;
    }

    public static void ReleaseMemoryDc(SKBitmap backing, nint memDc, nint dibBitmap, nint oldBitmap, nint dibBits)
    {
        GdiFlush();
        MergeDibPixelsBack(backing, dibBits, backing.Width * backing.Height);
        if (oldBitmap != 0)
        {
            SelectObject(memDc, oldBitmap);
        }

        DeleteDC(memDc);
        if (dibBitmap != 0)
        {
            DeleteObject(dibBitmap);
        }
    }

    public static void FlushAndSyncLeasedDib(SKBitmap backing, nint dibBits, bool repopulateSentinels)
    {
        GdiFlush();
        int pixelCount = backing.Width * backing.Height;
        MergeDibPixelsBack(backing, dibBits, pixelCount);
        if (repopulateSentinels)
        {
            PopulateDibSentinelPixels(backing, dibBits, pixelCount);
        }
    }

    public static void RepopulateLeasedDib(SKBitmap backing, nint dibBits)
    {
        PopulateDibSentinelPixels(backing, dibBits, backing.Width * backing.Height);
    }

    public static void BlitBitmapToNativeHdc(SKBitmap source, nint targetDc, Rectangle destRect)
    {
        if (GetObjectType(targetDc) == 0)
        {
            return;
        }

        SKBitmap? converted = null;
        SKBitmap bgra = source;
        if (source.ColorType != SKColorType.Bgra8888)
        {
            converted = new SKBitmap(source.Width, source.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var cc = new SKCanvas(converted);
            cc.DrawBitmap(source, 0f, 0f);
            bgra = converted;
        }

        try
        {
            var bmi = new BitmapInfoHeader
            {
                Size = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
                Width = bgra.Width,
                Height = -bgra.Height,
                Planes = 1,
                BitCount = 32,
                Compression = 0,
            };

            const uint SrcCopy = 0x00CC_0020;
            StretchDIBits(
                targetDc,
                destRect.X,
                destRect.Y,
                destRect.Width,
                destRect.Height,
                0,
                0,
                bgra.Width,
                bgra.Height,
                bgra.GetPixels(),
                ref bmi,
                0,
                SrcCopy);
        }
        finally
        {
            converted?.Dispose();
        }
    }

    public static void QueryHdcDpi(nint hdc, ref float dpiX, ref float dpiY)
    {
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
    }

    public static void QueryHdcMetrics(nint hdc, ref int width, ref int height, ref float dpiX, ref float dpiY)
    {
        const int HorzRes = 8;
        const int VertRes = 10;
        QueryHdcDpi(hdc, ref dpiX, ref dpiY);
        int w = GetDeviceCaps(hdc, HorzRes);
        int h = GetDeviceCaps(hdc, VertRes);
        if (w > 0 && h > 0)
        {
            width = Math.Min(w, 4096);
            height = Math.Min(h, 4096);
        }
    }

    public static void QueryHwndMetrics(nint hwnd, ref int width, ref int height, ref float dpiX, ref float dpiY)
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
                QueryHdcDpi(dc, ref dpiX, ref dpiY);
            }
            finally
            {
                ReleaseDC(hwnd, dc);
            }
        }
    }

    public static nint CreateHrgn(Region region)
    {
        const int WinInfiniteBound = 4_194_304;
        if (region.IsInfiniteRegion)
        {
            return CreateRectRgn(-WinInfiniteBound, -WinInfiniteBound, WinInfiniteBound, WinInfiniteBound);
        }

        if (region.IsEmptyRegion)
        {
            return CreateRectRgn(0, 0, 0, 0);
        }

        using var identity = new Matrix();
        RectangleF[] scans = region.GetRegionScans(identity);
        if (scans.Length == 0)
        {
            return CreateRectRgn(0, 0, 0, 0);
        }

        if (scans.Length == 1)
        {
            RectangleF s = scans[0];
            return CreateRectRgn(
                (int)MathF.Floor(s.Left),
                (int)MathF.Floor(s.Top),
                (int)MathF.Ceiling(s.Right),
                (int)MathF.Ceiling(s.Bottom));
        }

        int rectBytes = scans.Length * 16;
        int totalBytes = 32 + rectBytes;
        byte[] rgnData = new byte[totalBytes];
        Span<byte> span = rgnData;

        int minL = int.MaxValue;
        int minT = int.MaxValue;
        int maxR = int.MinValue;
        int maxB = int.MinValue;
        int validCount = 0;

        for (int i = 0; i < scans.Length; i++)
        {
            RectangleF s = scans[i];
            int l = (int)MathF.Floor(s.Left);
            int t = (int)MathF.Floor(s.Top);
            int r = (int)MathF.Ceiling(s.Right);
            int b = (int)MathF.Ceiling(s.Bottom);
            if (r <= l || b <= t)
            {
                continue;
            }

            minL = Math.Min(minL, l);
            minT = Math.Min(minT, t);
            maxR = Math.Max(maxR, r);
            maxB = Math.Max(maxB, b);

            int offset = 32 + (validCount * 16);
            BinaryPrimitives.WriteInt32LittleEndian(span.Slice(offset, 4), l);
            BinaryPrimitives.WriteInt32LittleEndian(span.Slice(offset + 4, 4), t);
            BinaryPrimitives.WriteInt32LittleEndian(span.Slice(offset + 8, 4), r);
            BinaryPrimitives.WriteInt32LittleEndian(span.Slice(offset + 12, 4), b);
            validCount++;
        }

        if (validCount == 0)
        {
            return CreateRectRgn(0, 0, 0, 0);
        }

        int finalBytes = 32 + (validCount * 16);
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(0, 4), 32u);
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(4, 4), 1u);
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(8, 4), (uint)validCount);
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(12, 4), (uint)(validCount * 16));
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(16, 4), minL);
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(20, 4), minT);
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(24, 4), maxR);
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(28, 4), maxB);

        nint hrgn = ExtCreateRegion(0, (uint)finalBytes, rgnData);
        return hrgn != 0 ? hrgn : CreateRectRgn(minL, minT, maxR, maxB);
    }

    public static Region ReadHrgn(nint hrgn)
    {
        uint byteCount = GetRegionData(hrgn, 0, null);
        if (byteCount < 32)
        {
            throw new ArgumentException("Invalid Win32 HRGN handle.", nameof(hrgn));
        }

        byte[] buffer = new byte[byteCount];
        if (GetRegionData(hrgn, byteCount, buffer) == 0)
        {
            throw new ArgumentException("GetRegionData failed for Win32 HRGN handle.", nameof(hrgn));
        }

        ReadOnlySpan<byte> span = buffer;
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(8, 4));
        if (count == 0)
        {
            var empty = new Region();
            empty.MakeEmpty();
            return empty;
        }

        const int WinInfiniteBound = 4_194_304;
        if (count == 1 && span.Length >= 48)
        {
            int l = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(32, 4));
            int t = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(36, 4));
            int r = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(40, 4));
            int b = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(44, 4));
            if (l <= -WinInfiniteBound && t <= -WinInfiniteBound && r >= WinInfiniteBound && b >= WinInfiniteBound)
            {
                return new Region();
            }

            return new Region(new Rectangle(l, t, Math.Max(0, r - l), Math.Max(0, b - t)));
        }

        var path = new SKPath { FillType = SKPathFillType.Winding };
        int maxRects = (int)Math.Min(count, (uint)((span.Length - 32) / 16));
        for (int i = 0; i < maxRects; i++)
        {
            int offset = 32 + (i * 16);
            int l = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(offset, 4));
            int t = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(offset + 4, 4));
            int r = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(offset + 8, 4));
            int b = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(offset + 12, 4));
            if (r > l && b > t)
            {
                path.AddRect(new SKRect(l, t, r, b));
            }
        }

        SKPath? simplified = path.Simplify();
        if (simplified is not null)
        {
            path.Dispose();
            return Region.FromSKPath(simplified, takeOwnership: true);
        }

        return Region.FromSKPath(path, takeOwnership: true);
    }

    public static bool DeleteWin32Object(nint handle)
    {
        if (handle == 0)
        {
            return false;
        }

        return DeleteObject(handle);
    }

    private static void PopulateDibSentinelPixels(SKBitmap backing, nint dibBits, int count)
    {
        int byteCount = count * 4;
        ReadOnlySpan<int> sourcePixels = MemoryMarshal.Cast<byte, int>(backing.GetPixelSpan().Slice(0, byteCount));
        int[] sentinelBuffer = new int[count];
        const int Sentinel = 0x0100_0000;
        for (int i = 0; i < count; i++)
        {
            int p = sourcePixels[i];
            sentinelBuffer[i] = p == 0 ? Sentinel : p;
        }

        Marshal.Copy(sentinelBuffer, 0, dibBits, count);
    }

    private static void MergeDibPixelsBack(SKBitmap backing, nint dibBits, int count)
    {
        int byteCount = count * 4;
        Span<int> backingPixels = MemoryMarshal.Cast<byte, int>(backing.GetPixelSpan().Slice(0, byteCount));
        int[] dibPixels = new int[count];
        Marshal.Copy(dibBits, dibPixels, 0, count);

        const uint Sentinel = 0x0100_0000u;
        for (int i = 0; i < count; i++)
        {
            uint orig = (uint)backingPixels[i];
            uint expected = orig == 0u ? Sentinel : orig;
            uint cur = (uint)dibPixels[i];
            if (cur != expected)
            {
                if ((cur & 0xFF00_0000u) == 0u)
                {
                    cur |= 0xFF00_0000u;
                }

                backingPixels[i] = (int)cur;
            }
        }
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
    private static extern int GetObjectLogFont(nint h, int c, [Out] byte[] pv);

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
    private static extern nint CreateCompatibleDC(nint hdc);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(nint hdc);

    [DllImport("gdi32.dll")]
    private static extern nint SelectObject(nint hdc, nint h);

    [DllImport("gdi32.dll")]
    private static extern bool GdiFlush();

    [DllImport("gdi32.dll")]
    private static extern uint GetObjectType(nint h);

    [DllImport("gdi32.dll")]
    private static extern int StretchDIBits(
        nint hdc,
        int xDest,
        int yDest,
        int destWidth,
        int destHeight,
        int xSrc,
        int ySrc,
        int srcWidth,
        int srcHeight,
        nint lpBits,
        ref BitmapInfoHeader lpbmi,
        uint iUsage,
        uint rop);

    [DllImport("gdi32.dll")]
    private static extern nint CreateRectRgn(int x1, int y1, int x2, int y2);

    [DllImport("gdi32.dll")]
    private static extern nint ExtCreateRegion(nint lpx, uint nCount, byte[] lpData);

    [DllImport("gdi32.dll")]
    private static extern uint GetRegionData(nint hrgn, uint nCount, [Out] byte[]? lpRgnData);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint ho);
}
#endif
