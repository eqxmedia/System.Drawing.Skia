using System.Diagnostics;
using System.Drawing.Imaging;

namespace System.Drawing;

/// <summary>
/// Animates an image that has time-based frames.
/// </summary>
public sealed class ImageAnimator
{
    private const int TimerIntervalMs = 15;

    private sealed class AnimatedImageInfo
    {
        public required Image Image { get; init; }
        public EventHandler? FrameChangedHandler { get; set; }
        public int CurrentFrame { get; set; }
        public int FrameCount { get; init; }
        public long NextSwitchTimestampTicks { get; set; }
        public bool FrameDirty { get; set; }
    }

    private static readonly Dictionary<Image, AnimatedImageInfo> s_animatedImages = [];
#if NET9_0_OR_GREATER
    private static readonly Lock s_syncRoot = new();
#else
    private static readonly object s_syncRoot = new();
#endif
    private static Timer? s_animationTimer;
    private static bool s_anyFrameDirty;

    private ImageAnimator()
    {
    }

    /// <summary>Returns a Boolean value indicating whether the specified image contains time-based frames.</summary>
    public static bool CanAnimate(Image? image) => image is { CanAnimateInternal: true };

    /// <summary>Displays a multiple-frame image as an animation.</summary>
    public static void Animate(Image image, EventHandler onFrameChangedHandler)
    {
        if (!CanAnimate(image))
        {
            return;
        }

        lock (s_syncRoot)
        {
            if (s_animatedImages.TryGetValue(image, out AnimatedImageInfo? existing))
            {
                existing.FrameChangedHandler += onFrameChangedHandler;
            }
            else
            {
                int startFrame = image.ActiveFrameIndexInternal;
                int delayMs = image.GetFrameDurationMs(startFrame);
                s_animatedImages[image] = new AnimatedImageInfo
                {
                    Image = image,
                    FrameChangedHandler = onFrameChangedHandler,
                    CurrentFrame = startFrame,
                    FrameCount = image.FrameCountInternal,
                    NextSwitchTimestampTicks = Stopwatch.GetTimestamp() + MillisecondsToStopwatchTicks(delayMs),
                    FrameDirty = false,
                };
            }

            s_animationTimer ??= new Timer(OnTimerTick, state: null, dueTime: TimerIntervalMs, period: TimerIntervalMs);
        }
    }

    /// <summary>Terminates a running animation.</summary>
    public static void StopAnimate(Image image, EventHandler onFrameChangedHandler)
    {
        if (image is null)
        {
            return;
        }

        lock (s_syncRoot)
        {
            if (s_animatedImages.TryGetValue(image, out AnimatedImageInfo? info))
            {
                info.FrameChangedHandler -= onFrameChangedHandler;
                if (info.FrameChangedHandler is null)
                {
                    s_animatedImages.Remove(image);
                }
            }

            if (s_animatedImages.Count == 0 && s_animationTimer is not null)
            {
                s_animationTimer.Dispose();
                s_animationTimer = null;
                s_anyFrameDirty = false;
            }
        }
    }

    /// <summary>Advances the frame in the specified image.</summary>
    public static void UpdateFrames(Image? image)
    {
        if (image is null || !s_anyFrameDirty)
        {
            return;
        }

        lock (s_syncRoot)
        {
            if (s_animatedImages.TryGetValue(image, out AnimatedImageInfo? info) && info.FrameDirty)
            {
                info.FrameDirty = false;
                try
                {
                    info.Image.SelectActiveFrame(FrameDimension.Time, info.CurrentFrame);
                }
                catch (ObjectDisposedException)
                {
                    s_animatedImages.Remove(image);
                }

                RefreshDirtyFlagUnsafe();
            }
        }
    }

    /// <summary>Advances the frame in all images currently being animated.</summary>
    public static void UpdateFrames()
    {
        if (!s_anyFrameDirty)
        {
            return;
        }

        lock (s_syncRoot)
        {
            List<Image>? disposed = null;
            foreach (AnimatedImageInfo info in s_animatedImages.Values)
            {
                if (!info.FrameDirty)
                {
                    continue;
                }

                info.FrameDirty = false;
                try
                {
                    info.Image.SelectActiveFrame(FrameDimension.Time, info.CurrentFrame);
                }
                catch (ObjectDisposedException)
                {
                    (disposed ??= []).Add(info.Image);
                }
            }

            if (disposed is not null)
            {
                foreach (Image img in disposed)
                {
                    s_animatedImages.Remove(img);
                }
            }

            s_anyFrameDirty = false;
        }
    }

    private static void OnTimerTick(object? state)
    {
        long now = Stopwatch.GetTimestamp();
        List<(Image Target, EventHandler Handler)>? callbacks;

        lock (s_syncRoot)
        {
            callbacks = AdvanceAnimatedImagesLocked(now);
        }

        if (callbacks is not null)
        {
            InvokeFrameChangedCallbacks(callbacks);
        }
    }

    private static List<(Image Target, EventHandler Handler)>? AdvanceAnimatedImagesLocked(long now)
    {
        List<(Image Target, EventHandler Handler)>? callbacks = null;
        List<Image>? disposed = null;

        foreach (AnimatedImageInfo info in s_animatedImages.Values)
        {
            if (info.Image.NativeBitmap is null)
            {
                (disposed ??= []).Add(info.Image);
                continue;
            }

            if (now < info.NextSwitchTimestampTicks)
            {
                continue;
            }

            info.CurrentFrame = (info.CurrentFrame + 1) % info.FrameCount;
            int delayMs = info.Image.GetFrameDurationMs(info.CurrentFrame);
            info.NextSwitchTimestampTicks = now + MillisecondsToStopwatchTicks(delayMs);
            info.FrameDirty = true;
            s_anyFrameDirty = true;

            if (info.FrameChangedHandler is { } handler)
            {
                (callbacks ??= []).Add((info.Image, handler));
            }
        }

        if (disposed is not null)
        {
            RemoveDisposedImagesLocked(disposed);
        }

        return callbacks;
    }

    private static void RemoveDisposedImagesLocked(List<Image> disposed)
    {
        foreach (Image img in disposed)
        {
            s_animatedImages.Remove(img);
        }

        if (s_animatedImages.Count == 0 && s_animationTimer is not null)
        {
            s_animationTimer.Dispose();
            s_animationTimer = null;
            s_anyFrameDirty = false;
        }
    }

    private static void InvokeFrameChangedCallbacks(List<(Image Target, EventHandler Handler)> callbacks)
    {
        foreach ((Image target, EventHandler handler) in callbacks)
        {
            try
            {
                handler(target, EventArgs.Empty);
            }
            catch
            {
                // Match GDI+ ImageAnimator thread resilience.
            }
        }
    }

    private static void RefreshDirtyFlagUnsafe()
    {
        foreach (AnimatedImageInfo info in s_animatedImages.Values)
        {
            if (info.FrameDirty)
            {
                s_anyFrameDirty = true;
                return;
            }
        }

        s_anyFrameDirty = false;
    }

    private static long MillisecondsToStopwatchTicks(int ms)
        => (long)((double)ms * Stopwatch.Frequency / 1000.0);
}
