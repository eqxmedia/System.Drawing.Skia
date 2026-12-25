#if IOS || MACCATALYST || TVOS
using CoreGraphics;
using Foundation;
using SkiaSharp;
using UIKit;

namespace System.Drawing.Internals;

internal static class IosScreenCapture
{
    internal const string ScreenFrameProviderDataKey = "System.Drawing.Skia.iOS.ScreenFrameProvider";
    internal const string UseReplayKitDataKey = "System.Drawing.Skia.iOS.UseReplayKit";

#if IOS || MACCATALYST
    private static readonly object s_replayKitLock = new();
    private static IosReplayKitSession? s_replayKitSession;
#endif

    public static SKBitmap Capture(int sourceX, int sourceY, int width, int height)
    {
        // Tier 1: Host-registered frame provider (e.g. ReplayKit Broadcast Upload Extension via App Group).
        if (ScreenCaptureBufferHelper.TryCaptureFromFrameProvider(
            ScreenFrameProviderDataKey,
            SKColorType.Bgra8888,
            sourceX,
            sourceY,
            width,
            height,
            out SKBitmap? providedBitmap))
        {
            return providedBitmap!;
        }

#if IOS || MACCATALYST
        // Tier 2: ReplayKit RPScreenRecorder capture when explicitly opted in by the host app.
        if (TryCaptureWithReplayKit(sourceX, sourceY, width, height, out SKBitmap? replayKitBitmap))
        {
            return replayKitBitmap!;
        }
#endif

        // Tier 3: Existing UIWindow.Layer.RenderInContext fallback (no extra permissions required).
        return CaptureWindowLayer(sourceX, sourceY, width, height);
    }

#if IOS || MACCATALYST
    private static bool TryCaptureWithReplayKit(
        int sourceX,
        int sourceY,
        int width,
        int height,
        out SKBitmap? bitmap)
    {
        bitmap = null;

        if (!IsReplayKitEnabled())
        {
            ReleaseReplayKitSession();
            return false;
        }

        try
        {
            IosReplayKitSession session = GetOrCreateReplayKitSession();
            if (session.TryCapture(sourceX, sourceY, width, height, out bitmap))
            {
                return true;
            }

            if (!session.IsActive)
            {
                ReleaseReplayKitSession();
            }

            return false;
        }
        catch
        {
            ReleaseReplayKitSession();
            return false;
        }
    }

    private static bool IsReplayKitEnabled()
    {
        object? value = AppContext.GetData(UseReplayKitDataKey);
        return value is true
            || (value is string s && bool.TryParse(s, out bool parsed) && parsed);
    }

    private static IosReplayKitSession GetOrCreateReplayKitSession()
    {
        lock (s_replayKitLock)
        {
            if (s_replayKitSession is not null && s_replayKitSession.IsActive)
            {
                return s_replayKitSession;
            }

            s_replayKitSession?.Dispose();
            s_replayKitSession = new IosReplayKitSession();
            return s_replayKitSession;
        }
    }

    private static void ReleaseReplayKitSession()
    {
        lock (s_replayKitLock)
        {
            s_replayKitSession?.Dispose();
            s_replayKitSession = null;
        }
    }
#endif

    private static SKBitmap CaptureWindowLayer(int sourceX, int sourceY, int width, int height)
    {
        SKBitmap? result = null;
        Exception? error = null;

        void CaptureOnMain()
        {
            try
            {
                UIWindow? window = FindKeyWindow();
                if (window is null)
                {
                    throw new InvalidOperationException("No active iOS UIWindow is available for Graphics.CopyFromScreen.");
                }

                var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
                try
                {
                    using var colorSpace = CGColorSpace.CreateDeviceRGB();
                    const CGBitmapFlags Flags = (CGBitmapFlags)CGImageAlphaInfo.PremultipliedFirst | CGBitmapFlags.ByteOrder32Little;
                    using var context = new CGBitmapContext(
                        bitmap.GetPixels(),
                        width,
                        height,
                        bitsPerComponent: 8,
                        bytesPerRow: bitmap.RowBytes,
                        colorSpace,
                        Flags);

                    // Flip CoreGraphics bottom-left origin to UIKit top-left coordinates and offset by (sourceX, sourceY).
                    context.TranslateCTM(0, height);
                    context.ScaleCTM(1, -1);
                    context.TranslateCTM(-sourceX, -sourceY);

                    window.Layer.RenderInContext(context);
                    result = bitmap;
                }
                catch
                {
                    bitmap.Dispose();
                    throw;
                }
            }
            catch (Exception ex)
            {
                error = ex;
            }
        }

        if (NSThread.IsMain)
        {
            CaptureOnMain();
        }
        else
        {
            UIApplication.SharedApplication.InvokeOnMainThread(CaptureOnMain);
        }

        if (error is not null)
        {
            throw error;
        }

        return result ?? throw new InvalidOperationException("iOS screen capture produced no bitmap.");
    }

    internal static UIWindow? FindKeyWindow()
    {
        UIWindow? fallback = null;
        foreach (UIScene scene in UIApplication.SharedApplication.ConnectedScenes)
        {
            if (scene is UIWindowScene windowScene)
            {
                foreach (UIWindow window in windowScene.Windows)
                {
                    if (window.IsKeyWindow)
                    {
                        return window;
                    }

                    fallback ??= window;
                }
            }
        }

        return fallback;
    }
}
#endif
