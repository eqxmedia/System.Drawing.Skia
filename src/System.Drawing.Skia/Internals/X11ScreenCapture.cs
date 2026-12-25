#if !BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !WINDOWS && !MACOS
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing.Internals;

internal static unsafe class X11ScreenCapture
{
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

        if (!NativeLibrary.TryGetExport(x11, "XOpenDisplay", out nint openDisplayPtr)
            || !NativeLibrary.TryGetExport(x11, "XDefaultRootWindow", out nint rootWindowPtr)
            || !NativeLibrary.TryGetExport(x11, "XGetImage", out nint getImagePtr)
            || !NativeLibrary.TryGetExport(x11, "XGetPixel", out nint getPixelPtr)
            || !NativeLibrary.TryGetExport(x11, "XDestroyImage", out nint destroyImagePtr)
            || !NativeLibrary.TryGetExport(x11, "XCloseDisplay", out nint closeDisplayPtr))
        {
            if (XcbScreenCapture.TryCapture(sourceX, sourceY, width, height, out SKBitmap? xcbFallback) && xcbFallback is not null)
            {
                return xcbFallback;
            }

            throw new PlatformNotSupportedException("Required X11 exports are unavailable for Graphics.CopyFromScreen.");
        }

        var xOpenDisplay = (delegate* unmanaged[Cdecl]<nint, nint>)openDisplayPtr;
        var xDefaultRootWindow = (delegate* unmanaged[Cdecl]<nint, nint>)rootWindowPtr;
        var xGetImage = (delegate* unmanaged[Cdecl]<nint, nint, int, int, uint, uint, nuint, int, nint>)getImagePtr;
        var xGetPixel = (delegate* unmanaged[Cdecl]<nint, int, int, nuint>)getPixelPtr;
        var xDestroyImage = (delegate* unmanaged[Cdecl]<nint, int>)destroyImagePtr;
        var xCloseDisplay = (delegate* unmanaged[Cdecl]<nint, int>)closeDisplayPtr;

        nint display = xOpenDisplay(0);
        if (display == 0)
        {
            throw new PlatformNotSupportedException("Cannot open X11 display for Graphics.CopyFromScreen (Wayland or headless session).");
        }

        nuint allPlanes = ~((nuint)0);
        const int ZPixmap = 2;

        nint xImage = 0;
        try
        {
            nint root = xDefaultRootWindow(display);
            xImage = xGetImage(display, root, sourceX, sourceY, (uint)width, (uint)height, allPlanes, ZPixmap);
            if (xImage == 0)
            {
                throw new InvalidOperationException("XGetImage failed during screen capture.");
            }

            var hdr = (XImageHeader*)xImage;
            nuint rMask = hdr->RedMask;
            nuint gMask = hdr->GreenMask;
            nuint bMask = hdr->BlueMask;

            var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque);
            uint* dst = (uint*)bitmap.GetPixels();
            for (int y = 0; y < height; y++)
            {
                int rowOffset = y * width;
                for (int x = 0; x < width; x++)
                {
                    nuint pixel = xGetPixel(xImage, x, y);
                    dst[rowOffset + x] = XcbScreenCapture.PackTrueColorPixel(pixel, rMask, gMask, bMask);
                }
            }

            return bitmap;
        }
        finally
        {
            if (xImage != 0)
            {
                _ = xDestroyImage(xImage);
            }

            _ = xCloseDisplay(display);
        }
    }
}
#endif
