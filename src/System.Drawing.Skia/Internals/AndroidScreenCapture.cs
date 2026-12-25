#if ANDROID
using System.Runtime.CompilerServices;
using Android.Media.Projection;
using Android.OS;
using Android.Util;
using Android.Views;
using Java.Nio;
using SkiaSharp;
using AndroidBitmap = Android.Graphics.Bitmap;
using AndroidCanvas = Android.Graphics.Canvas;
using AndroidRect = Android.Graphics.Rect;
using AndroidResources = Android.Content.Res.Resources;

namespace System.Drawing.Internals;

internal static class AndroidScreenCapture
{
    internal const string MediaProjectionDataKey = "System.Drawing.Skia.Android.MediaProjection";

    private static readonly object s_activityLock = new();
    private static readonly object s_projectionLock = new();
    private static WeakReference<Activity>? s_currentActivity;
    private static ActivityLifecycleTracker? s_tracker;
    private static AndroidMediaProjectionSession? s_projectionSession;

#pragma warning disable CA2255 // Automatically registers ActivityLifecycleCallbacks when System.Drawing.Skia loads on Android.
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Initialize()
    {
        try
        {
            if (Application.Context is Application app && s_tracker is null)
            {
                s_tracker = new ActivityLifecycleTracker();
                app.RegisterActivityLifecycleCallbacks(s_tracker);
            }
        }
        catch
        {
            // Ignore if Android Application context is not yet initialized.
        }
    }

    internal static void SetCurrentActivity(Activity? activity)
    {
        lock (s_activityLock)
        {
            s_currentActivity = activity is not null ? new WeakReference<Activity>(activity) : null;
        }
    }

    public static SKBitmap Capture(int sourceX, int sourceY, int width, int height)
    {
        // Tier 1: Full device screen capture via MediaProjection when the host app has obtained consent
        // and registered its MediaProjection via AppContext.SetData("System.Drawing.Skia.Android.MediaProjection", projection).
        if (TryCaptureWithMediaProjection(sourceX, sourceY, width, height, out SKBitmap? projectedBitmap))
        {
            return projectedBitmap!;
        }

        // Tier 2: Fallback to capturing the active Activity Window via PixelCopy (API 26+) or DecorView.Draw.
        Activity? activity = GetCurrentActivity();
        Window? window = activity?.Window;
        if (window is null)
        {
            throw new InvalidOperationException(
                "No active Android Activity Window is available for Graphics.CopyFromScreen.");
        }

        using AndroidBitmap androidBitmap = AndroidBitmap.CreateBitmap(width, height, AndroidBitmap.Config.Argb8888!)
            ?? throw new InvalidOperationException("Failed to allocate Android Bitmap for screen capture.");

        if (OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            CaptureWithPixelCopy(window, sourceX, sourceY, width, height, androidBitmap);
        }
        else
        {
            CaptureDecorViewFallback(window, sourceX, sourceY, androidBitmap);
        }

        return ConvertAndroidBitmapToSKBitmap(androidBitmap);
    }

    private static bool TryCaptureWithMediaProjection(
        int sourceX,
        int sourceY,
        int width,
        int height,
        out SKBitmap? bitmap)
    {
        bitmap = null;

        if (AppContext.GetData(MediaProjectionDataKey) is not MediaProjection projection)
        {
            ReleaseProjectionSession();
            return false;
        }

        try
        {
            (int displayWidth, int displayHeight, int densityDpi) = GetDisplayMetrics();
            if (displayWidth <= 0 || displayHeight <= 0)
            {
                return false;
            }

            AndroidMediaProjectionSession session = GetOrCreateProjectionSession(
                projection,
                displayWidth,
                displayHeight,
                densityDpi);

            if (session.TryCapture(sourceX, sourceY, width, height, out bitmap))
            {
                return true;
            }

            if (!session.IsActive)
            {
                ReleaseProjectionSession();
            }

            return false;
        }
        catch
        {
            ReleaseProjectionSession();
            return false;
        }
    }

    private static AndroidMediaProjectionSession GetOrCreateProjectionSession(
        MediaProjection projection,
        int displayWidth,
        int displayHeight,
        int densityDpi)
    {
        lock (s_projectionLock)
        {
            if (s_projectionSession is not null
                && s_projectionSession.IsActive
                && ReferenceEquals(s_projectionSession.Projection, projection)
                && s_projectionSession.DisplayWidth == displayWidth
                && s_projectionSession.DisplayHeight == displayHeight)
            {
                return s_projectionSession;
            }

            s_projectionSession?.Dispose();
            s_projectionSession = new AndroidMediaProjectionSession(projection, displayWidth, displayHeight, densityDpi);
            return s_projectionSession;
        }
    }

    private static void ReleaseProjectionSession()
    {
        lock (s_projectionLock)
        {
            s_projectionSession?.Dispose();
            s_projectionSession = null;
        }
    }

    private static (int Width, int Height, int DensityDpi) GetDisplayMetrics()
    {
        DisplayMetrics? metrics = AndroidResources.System?.DisplayMetrics;
        int densityDpi = metrics is not null ? (int)metrics.DensityDpi : 160;

        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            Activity? activity = GetCurrentActivity();
            if (activity?.WindowManager?.CurrentWindowMetrics?.Bounds is { } bounds
                && bounds.Width() > 0
                && bounds.Height() > 0)
            {
                return (bounds.Width(), bounds.Height(), densityDpi);
            }
        }

        if (metrics is not null)
        {
            return (metrics.WidthPixels, metrics.HeightPixels, densityDpi);
        }

        return (0, 0, densityDpi);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("android26.0")]
    private static void CaptureWithPixelCopy(
        Window window,
        int sourceX,
        int sourceY,
        int width,
        int height,
        AndroidBitmap destination)
    {
        using var handlerThread = new HandlerThread("System.Drawing.Skia.PixelCopy");
        handlerThread.Start();
        try
        {
            Looper looper = handlerThread.Looper
                ?? throw new InvalidOperationException("Failed to initialize HandlerThread Looper for PixelCopy.");
            using var handler = new Handler(looper);
            using var listener = new PixelCopyResultListener();
            using var srcRect = new AndroidRect(sourceX, sourceY, sourceX + width, sourceY + height);

            PixelCopy.Request(window, srcRect, destination, listener, handler);

            if (!listener.Wait(TimeSpan.FromSeconds(5)))
            {
                throw new TimeoutException("Timed out waiting for Android PixelCopy screen capture.");
            }

            if (listener.ResultCode != (int)PixelCopyResult.Success)
            {
                throw new InvalidOperationException($"Android PixelCopy failed with result code {listener.ResultCode}.");
            }
        }
        finally
        {
            handlerThread.QuitSafely();
        }
    }

    private static void CaptureDecorViewFallback(Window window, int sourceX, int sourceY, AndroidBitmap destination)
    {
        View decorView = window.DecorView;
        using var canvas = new AndroidCanvas(destination);
        canvas.Translate(-sourceX, -sourceY);
        decorView.Draw(canvas);
    }

    private static unsafe SKBitmap ConvertAndroidBitmapToSKBitmap(AndroidBitmap source)
    {
        int width = source.Width;
        int height = source.Height;
        int byteCount = source.ByteCount;
        byte[] rgbaBytes = new byte[byteCount];

        using ByteBuffer buffer = ByteBuffer.Wrap(rgbaBytes);
        source.CopyPixelsToBuffer(buffer);

        var skBitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        fixed (byte* srcPtr = rgbaBytes)
        {
            Buffer.MemoryCopy(srcPtr, (void*)skBitmap.GetPixels(), byteCount, byteCount);
        }

        return skBitmap;
    }

    internal static Activity? GetCurrentActivity()
    {
        lock (s_activityLock)
        {
            if (s_currentActivity is not null && s_currentActivity.TryGetTarget(out Activity? activity))
            {
                return activity;
            }

            return null;
        }
    }

    private sealed class PixelCopyResultListener : Java.Lang.Object, PixelCopy.IOnPixelCopyFinishedListener
    {
        private readonly ManualResetEventSlim _completed = new(false);

        public int ResultCode { get; private set; } = -1;

        public void OnPixelCopyFinished(int copyResult)
        {
            ResultCode = copyResult;
            _completed.Set();
        }

        public bool Wait(TimeSpan timeout) => _completed.Wait(timeout);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _completed.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    private sealed class ActivityLifecycleTracker : Java.Lang.Object, Application.IActivityLifecycleCallbacks
    {
        public void OnActivityCreated(Activity activity, Bundle? savedInstanceState) => SetCurrentActivity(activity);
        public void OnActivityStarted(Activity activity) => SetCurrentActivity(activity);
        public void OnActivityResumed(Activity activity) => SetCurrentActivity(activity);
        public void OnActivityPaused(Activity activity) { }
        public void OnActivityStopped(Activity activity) { }
        public void OnActivitySaveInstanceState(Activity activity, Bundle outState) { }
        public void OnActivityDestroyed(Activity activity)
        {
            lock (s_activityLock)
            {
                if (s_currentActivity is not null
                    && s_currentActivity.TryGetTarget(out Activity? current)
                    && ReferenceEquals(current, activity))
                {
                    s_currentActivity = null;
                }
            }
        }
    }
}
#endif
