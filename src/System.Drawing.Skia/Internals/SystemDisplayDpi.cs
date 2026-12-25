#if !WINDOWS && !BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS
using System.Diagnostics;
#endif
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;

namespace System.Drawing.Internals;

/// <summary>
/// Detects the active display DPI across Windows, macOS, Linux, FreeBSD, and Browser (WebAssembly),
/// falling back safely to 96 DPI in headless or restricted environments.
/// </summary>
internal static class SystemDisplayDpi
{
    private const float FallbackDpi = SkiaExtensions.DefaultDpi;
    private const float MinValidDpi = 48f;
    private const float MaxValidDpi = 480f;

    private static float s_cachedNonWindowsDpiX;
    private static float s_cachedNonWindowsDpiY;
    private static volatile bool s_hasCachedNonWindowsDpi;

    public static float DpiX => GetDisplayDpi().DpiX;

    public static float DpiY => GetDisplayDpi().DpiY;

    public static (float DpiX, float DpiY) GetDisplayDpi()
    {
        if (OperatingSystem.IsWindows())
        {
            return QueryWindowsDpi();
        }

        if (s_hasCachedNonWindowsDpi)
        {
            return (s_cachedNonWindowsDpiX, s_cachedNonWindowsDpiY);
        }

        (float DpiX, float DpiY) detected;
        if (OperatingSystem.IsMacOS())
        {
            detected = QueryMacOsDpi();
        }
        else if (OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD())
        {
            detected = QueryUnixDpi();
        }
        else if (OperatingSystem.IsBrowser())
        {
            detected = QueryBrowserDpi();
        }
        else
        {
            detected = (FallbackDpi, FallbackDpi);
        }

        s_cachedNonWindowsDpiX = ClampDpi(detected.DpiX);
        s_cachedNonWindowsDpiY = ClampDpi(detected.DpiY);
        s_hasCachedNonWindowsDpi = true;
        return (s_cachedNonWindowsDpiX, s_cachedNonWindowsDpiY);
    }

    private static float ClampDpi(float dpi)
        => float.IsFinite(dpi) && dpi >= MinValidDpi && dpi <= MaxValidDpi ? dpi : FallbackDpi;

    private static (float DpiX, float DpiY) QueryWindowsDpi()
    {
        try
        {
            uint dpi = GetDpiForSystem();
            if (dpi >= MinValidDpi && dpi <= MaxValidDpi)
            {
                return (dpi, dpi);
            }
        }
        catch
        {
            // Fall through to GetDeviceCaps on older Windows releases.
        }

        try
        {
            nint hdc = GetDC(0);
            if (hdc != 0)
            {
                try
                {
                    int dx = GetDeviceCaps(hdc, LogPixelsX);
                    int dy = GetDeviceCaps(hdc, LogPixelsY);
                    return (ClampDpi(dx), ClampDpi(dy));
                }
                finally
                {
                    _ = ReleaseDC(0, hdc);
                }
            }
        }
        catch
        {
            // Headless or restricted environment.
        }

        return (FallbackDpi, FallbackDpi);
    }

    private static (float DpiX, float DpiY) QueryMacOsDpi()
    {
        try
        {
            uint displayId = CGMainDisplayID();
            nint mode = CGDisplayCopyDisplayMode(displayId);
            if (mode != 0)
            {
                try
                {
                    nuint pixelW = CGDisplayModeGetPixelWidth(mode);
                    nuint logicalW = CGDisplayModeGetWidth(mode);
                    nuint pixelH = CGDisplayModeGetPixelHeight(mode);
                    nuint logicalH = CGDisplayModeGetHeight(mode);
                    if (logicalW > 0 && logicalH > 0)
                    {
                        float scaleX = (float)pixelW / logicalW;
                        float scaleY = (float)pixelH / logicalH;
                        if (scaleX > 0f && scaleY > 0f)
                        {
                            return (ClampDpi(FallbackDpi * scaleX), ClampDpi(FallbackDpi * scaleY));
                        }
                    }
                }
                finally
                {
                    CGDisplayModeRelease(mode);
                }
            }
        }
        catch
        {
            // Headless CI or sandbox without CoreGraphics display access.
        }

        return (FallbackDpi, FallbackDpi);
    }

    private static (float DpiX, float DpiY) QueryUnixDpi()
    {
        if (TryQueryX11ResourceDpi(out float xftDpi))
        {
            return (xftDpi, xftDpi);
        }

        if (TryQueryUserXResourcesFileDpi(out float fileXftDpi))
        {
            return (fileXftDpi, fileXftDpi);
        }

        if (TryParsePositiveEnv("AVALONIA_GLOBAL_SCALE_FACTOR", out float avaloniaScale))
        {
            float dpi = ClampDpi(FallbackDpi * avaloniaScale);
            return (dpi, dpi);
        }

        if (TryParsePositiveEnv("QT_SCALE_FACTOR", out float qtScale))
        {
            float dpi = ClampDpi(FallbackDpi * qtScale);
            return (dpi, dpi);
        }

        bool hasGdkScale = TryParsePositiveEnv("GDK_SCALE", out float gdkScale);
        bool hasGdkDpi = TryParsePositiveEnv("GDK_DPI_SCALE", out float gdkDpiScale);
        if (hasGdkScale || hasGdkDpi)
        {
            float combined = (hasGdkScale ? gdkScale : 1f) * (hasGdkDpi ? gdkDpiScale : 1f);
            float dpi = ClampDpi(FallbackDpi * combined);
            return (dpi, dpi);
        }

        if (TryParsePositiveEnv("ELM_SCALE", out float elmScale))
        {
            float dpi = ClampDpi(FallbackDpi * elmScale);
            return (dpi, dpi);
        }

        return (FallbackDpi, FallbackDpi);
    }

    private static bool TryQueryX11ResourceDpi(out float dpi)
    {
        dpi = FallbackDpi;
#if !WINDOWS && !BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS
        try
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
            {
                return false;
            }

            ReadOnlySpan<string> x11Candidates =
            [
                "libX11.so.6",
                "libX11.so.6.4",
                "libX11.so",
            ];

            if (!UnixNativeLibraryResolver.TryLoadFirst(x11Candidates, out nint x11)
                || !NativeLibrary.TryGetExport(x11, "XOpenDisplay", out _)
                || !NativeLibrary.TryGetExport(x11, "XResourceManagerString", out _)
                || !NativeLibrary.TryGetExport(x11, "XCloseDisplay", out _))
            {
                return false;
            }

            UnixDllImportResolver.Register(X11Library, x11);

            nint display = XOpenDisplay(0);
            if (display == 0)
            {
                return false;
            }

            try
            {
                nint resPtr = XResourceManagerString(display);
                if (resPtr == 0)
                {
                    return false;
                }

                string? resources = Marshal.PtrToStringUTF8(resPtr);
                if (string.IsNullOrEmpty(resources))
                {
                    return false;
                }

                return TryParseXftDpi(resources, out dpi);
            }
            finally
            {
                _ = XCloseDisplay(display);
            }
        }
        catch (Exception ex)
        {
            // Headless or restricted X11 environment; fall back to file/env DPI detection.
            Debug.WriteLine($"X11 resource DPI query failed: {ex.Message}");
            return false;
        }
#else
        return false;
#endif
    }

    private static bool TryQueryUserXResourcesFileDpi(out float dpi)
    {
        dpi = FallbackDpi;
        try
        {
            string? home = Environment.GetEnvironmentVariable("HOME");
            if (string.IsNullOrWhiteSpace(home))
            {
                return false;
            }

            ReadOnlySpan<string> fileNames = [".Xresources", ".Xdefaults"];
            for (int i = 0; i < fileNames.Length; i++)
            {
                string path = Path.Combine(home, fileNames[i]);
                if (File.Exists(path) && TryParseXftDpi(File.ReadAllText(path), out dpi))
                {
                    return true;
                }
            }
        }
        catch
        {
            // Restricted home directory or container environment.
        }

        return false;
    }

    internal static bool TryParseXftDpi(string xrdbContent, out float dpi)
    {
        dpi = FallbackDpi;
        ReadOnlySpan<char> span = xrdbContent.AsSpan();
        while (!span.IsEmpty)
        {
            int nl = span.IndexOf('\n');
            ReadOnlySpan<char> line = nl >= 0 ? span[..nl] : span;
            span = nl >= 0 ? span[(nl + 1)..] : ReadOnlySpan<char>.Empty;

            line = line.Trim();
            if (!line.StartsWith("Xft.dpi", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            int colon = line.IndexOf(':');
            if (colon < 0)
            {
                continue;
            }

            ReadOnlySpan<char> valueSpan = line[(colon + 1)..].Trim();
            if (float.TryParse(valueSpan, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed)
                && float.IsFinite(parsed)
                && parsed >= MinValidDpi
                && parsed <= MaxValidDpi)
            {
                dpi = parsed;
                return true;
            }
        }

        return false;
    }

    private static bool TryParsePositiveEnv(string name, out float value)
    {
        value = 0f;
        string? raw = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        // Handle multi-monitor semicolon-separated values (e.g. AVALONIA_GLOBAL_SCALE_FACTOR).
        int sep = raw.IndexOf(';');
        ReadOnlySpan<char> token = (sep >= 0 ? raw.AsSpan(0, sep) : raw.AsSpan()).Trim();
        int eq = token.IndexOf('=');
        if (eq >= 0)
        {
            token = token[(eq + 1)..].Trim();
        }

        return float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            && float.IsFinite(value)
            && value > 0f;
    }

    private static (float DpiX, float DpiY) QueryBrowserDpi()
    {
        if (!OperatingSystem.IsBrowser())
        {
            return (FallbackDpi, FallbackDpi);
        }

        try
        {
            JSObject globalThis = JSHost.GlobalThis;
            if (globalThis.HasProperty("devicePixelRatio"))
            {
                double dpr = globalThis.GetPropertyAsDouble("devicePixelRatio");
                if (double.IsFinite(dpr) && dpr > 0.0)
                {
                    float dpi = ClampDpi(FallbackDpi * (float)dpr);
                    return (dpi, dpi);
                }
            }
        }
        catch
        {
            // Worker or non-window JS host without devicePixelRatio.
        }

        return (FallbackDpi, FallbackDpi);
    }

    private const int LogPixelsX = 88;
    private const int LogPixelsY = 90;

    [DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint hWnd, nint hDC);

    [DllImport("gdi32.dll")]
    private static extern int GetDeviceCaps(nint hdc, int index);

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern uint CGMainDisplayID();

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern nint CGDisplayCopyDisplayMode(uint display);

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern void CGDisplayModeRelease(nint mode);

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern nuint CGDisplayModeGetPixelWidth(nint mode);

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern nuint CGDisplayModeGetPixelHeight(nint mode);

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern nuint CGDisplayModeGetWidth(nint mode);

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern nuint CGDisplayModeGetHeight(nint mode);

#if !WINDOWS && !BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS
    private const string X11Library = "__sdskia_x11";

    [DllImport(X11Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern nint XOpenDisplay(nint displayName);

    [DllImport(X11Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern nint XResourceManagerString(nint display);

    [DllImport(X11Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern int XCloseDisplay(nint display);
#endif
}
