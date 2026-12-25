#if !BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !WINDOWS && !MACOS
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing.Internals;

internal static class X11ScreenCapture
{
    private const string X11Lib = "libX11";

    // Frozen X11R6 XImage C ABI header prefix (valid on both 32-bit ILP32 and 64-bit LP64 Linux/FreeBSD).
    [StructLayout(LayoutKind.Sequential)]
    private struct XImageHeader
    {
        public int Width;
        public int Height;
        public int XOffset;
        public int Format;
        public nint Data;
        public int ByteOrder;
        public int BitmapUnit;
        public int BitmapBitOrder;
        public int BitmapPad;
        public int Depth;
        public int BytesPerLine;
        public int BitsPerPixel;
        public nuint RedMask;
        public nuint GreenMask;
        public nuint BlueMask;
    }

    public static SKBitmap Capture(int sourceX, int sourceY, int width, int height)
    {
        ReadOnlySpan<string> x11Candidates =
        [
            "libX11.so.6",
            "libX11.so.6.4",
            "libX11.so",
        ];

        if (!UnixNativeLibraryResolver.TryLoadFirst(x11Candidates, out nint x11))
        {
            if (XcbScreenCapture.TryCapture(sourceX, sourceY, width, height, out SKBitmap? xcbCaptured) && xcbCaptured is not null)
            {
                return xcbCaptured;
            }

            throw new PlatformNotSupportedException("Neither libX11 nor libxcb is available for Graphics.CopyFromScreen.");
        }

        if (!NativeLibrary.TryGetExport(x11, "XOpenDisplay", out _)
            || !NativeLibrary.TryGetExport(x11, "XDefaultRootWindow", out _)
            || !NativeLibrary.TryGetExport(x11, "XGetImage", out _)
            || !NativeLibrary.TryGetExport(x11, "XGetPixel", out _)
            || !NativeLibrary.TryGetExport(x11, "XDestroyImage", out _)
            || !NativeLibrary.TryGetExport(x11, "XCloseDisplay", out _))
        {
            if (XcbScreenCapture.TryCapture(sourceX, sourceY, width, height, out SKBitmap? xcbFallback) && xcbFallback is not null)
            {
                return xcbFallback;
            }

            throw new PlatformNotSupportedException("Required X11 exports are unavailable for Graphics.CopyFromScreen.");
        }

        UnixDllImportResolver.Register(X11Lib, x11);

        nint display = XOpenDisplay(0);
        if (display == 0)
        {
            throw new PlatformNotSupportedException("Cannot open X11 display for Graphics.CopyFromScreen (Wayland or headless session).");
        }

        nuint allPlanes = ~((nuint)0);
        const int ZPixmap = 2;

        nint xImage = 0;
        try
        {
            nint root = XDefaultRootWindow(display);
            xImage = XGetImage(display, root, sourceX, sourceY, (uint)width, (uint)height, allPlanes, ZPixmap);
            if (xImage == 0)
            {
                throw new InvalidOperationException("XGetImage failed during screen capture.");
            }

            XImageHeader hdr = Marshal.PtrToStructure<XImageHeader>(xImage);
            nuint rMask = hdr.RedMask;
            nuint gMask = hdr.GreenMask;
            nuint bMask = hdr.BlueMask;

            var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque);
            Span<uint> dst = MemoryMarshal.Cast<byte, uint>(bitmap.GetPixelSpan());
            for (int y = 0; y < height; y++)
            {
                int rowOffset = y * width;
                for (int x = 0; x < width; x++)
                {
                    nuint pixel = XGetPixel(xImage, x, y);
                    dst[rowOffset + x] = XcbScreenCapture.PackTrueColorPixel(pixel, rMask, gMask, bMask);
                }
            }

            return bitmap;
        }
        finally
        {
            if (xImage != 0)
            {
                _ = XDestroyImage(xImage);
            }

            _ = XCloseDisplay(display);
        }
    }

    [DllImport(X11Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern nint XOpenDisplay(nint displayName);

    [DllImport(X11Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern nint XDefaultRootWindow(nint display);

    [DllImport(X11Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern nint XGetImage(nint display, nint drawable, int x, int y, uint width, uint height, nuint planeMask, int format);

    [DllImport(X11Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern nuint XGetPixel(nint ximage, int x, int y);

    [DllImport(X11Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern int XDestroyImage(nint ximage);

    [DllImport(X11Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern int XCloseDisplay(nint display);
}
#endif
