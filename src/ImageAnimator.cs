namespace System.Drawing;

/// <summary>
/// Animates an image that has time-based frames.
/// </summary>
public sealed class ImageAnimator
{
    private static readonly Dictionary<Image, EventHandler?> s_animatedImages = [];
    private static readonly object s_syncRoot = new();

    private ImageAnimator()
    {
    }

    /// <summary>Returns a Boolean value indicating whether the specified image contains time-based frames.</summary>
    public static bool CanAnimate(Image? image) => false;

    /// <summary>Displays a multiple-frame image as an animation.</summary>
    public static void Animate(Image image, EventHandler onFrameChangedHandler)
    {
        if (image is null)
        {
            return;
        }

        lock (s_syncRoot)
        {
            s_animatedImages[image] = onFrameChangedHandler;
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
            s_animatedImages.Remove(image);
        }
    }

    /// <summary>Advances the frame in the specified image.</summary>
    public static void UpdateFrames(Image? image)
    {
        if (image is null)
        {
            return;
        }

        EventHandler? handler;
        lock (s_syncRoot)
        {
            s_animatedImages.TryGetValue(image, out handler);
        }

        handler?.Invoke(image, EventArgs.Empty);
    }

    /// <summary>Advances the frame in all images currently being animated.</summary>
    public static void UpdateFrames()
    {
        KeyValuePair<Image, EventHandler?>[] snapshot;
        lock (s_syncRoot)
        {
            snapshot = [.. s_animatedImages];
        }

        foreach (KeyValuePair<Image, EventHandler?> kv in snapshot)
        {
            kv.Value?.Invoke(kv.Key, EventArgs.Empty);
        }
    }
}
