using SkiaSharp;

namespace System.Drawing.Imaging;

/// <summary>
/// Stores a <see cref="Bitmap"/> in a format that is optimized for display on a particular device.
/// </summary>
public sealed class CachedBitmap : IDisposable
{
    private SKImage? _cachedImage;
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="CachedBitmap"/> class.</summary>
    public CachedBitmap(Bitmap bitmap, Graphics graphics)
    {
        ArgumentNullException.ThrowIfNull(bitmap);
        ArgumentNullException.ThrowIfNull(graphics);
        if (bitmap.NativeBitmap is not null)
        {
            _cachedImage = SKImage.FromBitmap(bitmap.NativeBitmap);
        }
    }

    internal SKImage? NativeImage
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _cachedImage;
        }
    }

    /// <summary>Releases all resources used by this <see cref="CachedBitmap"/>.</summary>
    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            _cachedImage?.Dispose();
            _cachedImage = null;
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>Allows an object to try to free resources before it is reclaimed by garbage collection.</summary>
    ~CachedBitmap() => Dispose();
}
