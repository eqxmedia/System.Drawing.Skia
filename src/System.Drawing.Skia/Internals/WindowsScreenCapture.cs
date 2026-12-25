#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing.Internals;

internal static class WindowsScreenCapture
{
    public static SKBitmap Capture(int sourceX, int sourceY, int width, int height, uint rop)
    {
        nint desktopHwnd = GetDesktopWindow();
        nint screenDc = GetWindowDC(desktopHwnd);
        if (screenDc == 0)
        {
            throw new InvalidOperationException("Failed to acquire desktop device context.");
        }

        nint memDc = 0;
        nint hBitmap = 0;
        nint oldObj = 0;
        try
        {
            memDc = CreateCompatibleDC(screenDc);
            if (memDc == 0)
            {
                throw new InvalidOperationException("Failed to create compatible device context.");
            }

            hBitmap = CreateCompatibleBitmap(screenDc, width, height);
            if (hBitmap == 0)
            {
                throw new InvalidOperationException("Failed to create compatible bitmap.");
            }

            oldObj = SelectObject(memDc, hBitmap);
            if (!BitBlt(memDc, 0, 0, width, height, screenDc, sourceX, sourceY, rop))
            {
                throw new InvalidOperationException("BitBlt failed during screen capture.");
            }

            var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque);
            var bmi = new BitmapInfoHeader
            {
                BiSize = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
                BiWidth = width,
                BiHeight = -height, // Top-down DIB
                BiPlanes = 1,
                BiBitCount = 32,
                BiCompression = 0, // BI_RGB
            };

            int scanLines = GetDIBits(memDc, hBitmap, 0, (uint)height, bitmap.GetPixels(), ref bmi, 0);
            if (scanLines == 0)
            {
                bitmap.Dispose();
                throw new InvalidOperationException("GetDIBits failed during screen capture.");
            }

            return bitmap;
        }
        finally
        {
            if (oldObj != 0 && memDc != 0)
            {
                _ = SelectObject(memDc, oldObj);
            }

            if (hBitmap != 0)
            {
                _ = DeleteObject(hBitmap);
            }

            if (memDc != 0)
            {
                _ = DeleteDC(memDc);
            }

            _ = ReleaseDC(desktopHwnd, screenDc);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint BiSize;
        public int BiWidth;
        public int BiHeight;
        public ushort BiPlanes;
        public ushort BiBitCount;
        public uint BiCompression;
        public uint BiSizeImage;
        public int BiXPelsPerMeter;
        public int BiYPelsPerMeter;
        public uint BiClrUsed;
        public uint BiClrImportant;
    }

    [DllImport("user32.dll")]
    private static extern nint GetDesktopWindow();

    [DllImport("user32.dll")]
    private static extern nint GetWindowDC(nint hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint hWnd, nint hDC);

    [DllImport("gdi32.dll")]
    private static extern nint CreateCompatibleDC(nint hdc);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(nint hdc);

    [DllImport("gdi32.dll")]
    private static extern nint CreateCompatibleBitmap(nint hdc, int nWidth, int nHeight);

    [DllImport("gdi32.dll")]
    private static extern nint SelectObject(nint hdc, nint hgdiobj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint hObject);

    [DllImport("gdi32.dll")]
    private static extern bool BitBlt(nint hdcDest, int nXDest, int nYDest, int nWidth, int nHeight, nint hdcSrc, int nXSrc, int nYSrc, uint dwRop);

    [DllImport("gdi32.dll")]
    private static extern int GetDIBits(nint hdc, nint hbmp, uint uStartScan, uint cScanLines, nint lpvBits, ref BitmapInfoHeader lpbi, uint uUsage);
}
#endif
