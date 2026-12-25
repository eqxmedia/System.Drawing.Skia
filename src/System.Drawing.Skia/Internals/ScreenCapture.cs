using SkiaSharp;

namespace System.Drawing.Internals;

internal static class ScreenCapture
{
    public static SKBitmap Capture(int sourceX, int sourceY, int width, int height, CopyPixelOperation copyPixelOperation)
    {
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(width <= 0 ? nameof(width) : nameof(height), "Capture dimensions must be positive.");
        }

#if WINDOWS
        return WindowsScreenCapture.Capture(sourceX, sourceY, width, height, (uint)copyPixelOperation);
#elif MACOS
        return MacOsScreenCapture.Capture(sourceX, sourceY, width, height);
#elif ANDROID
        return AndroidScreenCapture.Capture(sourceX, sourceY, width, height);
#elif IOS || MACCATALYST || TVOS
        return IosScreenCapture.Capture(sourceX, sourceY, width, height);
#elif BROWSER
        return BrowserScreenCapture.Capture(sourceX, sourceY, width, height);
#else
        if (OperatingSystem.IsWindows())
        {
            return WindowsScreenCapture.Capture(sourceX, sourceY, width, height, (uint)copyPixelOperation);
        }

        if (OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD())
        {
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")))
            {
                try
                {
                    return WaylandScreenCapture.Capture(sourceX, sourceY, width, height);
                }
                catch (PlatformNotSupportedException) when (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
                {
                    // Fall back to Xwayland (e.g. WSLg, Weston, Cage, or minimal wlroots compositors without xdg-desktop-portal).
                    return X11ScreenCapture.Capture(sourceX, sourceY, width, height);
                }
            }

            return X11ScreenCapture.Capture(sourceX, sourceY, width, height);
        }

        if (OperatingSystem.IsMacOS())
        {
            return MacOsScreenCapture.Capture(sourceX, sourceY, width, height);
        }

        throw new PlatformNotSupportedException("Graphics.CopyFromScreen is only supported on Windows, macOS, Linux, FreeBSD, Android, iOS, and Browser.");
#endif
    }
}
