#if !BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !WINDOWS && !MACOS
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing.Internals;

internal static unsafe class X11ScreenCapture
{
    public static SKBitmap Capture(int sourceX, int sourceY, int width, int height)
    {
        if (!NativeLibrary.TryLoad("libX11.so.6", out nint x11) && !NativeLibrary.TryLoad("libX11.so", out x11))
        {
            throw new PlatformNotSupportedException("libX11 is not available for Graphics.CopyFromScreen.");
        }

        if (!NativeLibrary.TryGetExport(x11, "XOpenDisplay", out nint openDisplayPtr)
            || !NativeLibrary.TryGetExport(x11, "XDefaultRootWindow", out nint rootWindowPtr)
            || !NativeLibrary.TryGetExport(x11, "XGetImage", out nint getImagePtr)
            || !NativeLibrary.TryGetExport(x11, "XGetPixel", out nint getPixelPtr)
            || !NativeLibrary.TryGetExport(x11, "XDestroyImage", out nint destroyImagePtr)
            || !NativeLibrary.TryGetExport(x11, "XCloseDisplay", out nint closeDisplayPtr))
        {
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

            var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque);
            uint* dst = (uint*)bitmap.GetPixels();
            for (int y = 0; y < height; y++)
            {
                int rowOffset = y * width;
                for (int x = 0; x < width; x++)
                {
                    nuint pixel = xGetPixel(xImage, x, y);
                    dst[rowOffset + x] = 0xFF000000u | (uint)(pixel & 0x00FFFFFFu);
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
