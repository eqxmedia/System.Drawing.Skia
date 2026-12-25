using System.Drawing.Internals;
using SkiaSharp;

namespace System.Drawing;

/// <summary>
/// Provides methods for creating graphics buffers that can be used for double buffering.
/// </summary>
public sealed class BufferedGraphicsContext : IDisposable
{
    private const int DefaultMaxBufferWidth = 225;
    private const int DefaultMaxBufferHeight = 96;

#if NET9_0_OR_GREATER
    private readonly Lock _sync = new();
#else
    private readonly object _sync = new();
#endif
    private Size _maximumBuffer = new(DefaultMaxBufferWidth, DefaultMaxBufferHeight);
    private Bitmap? _pooledBitmap;
    private bool _pooledLeased;
    private bool _invalidatePending;

    /// <summary>Initializes a new instance of the <see cref="BufferedGraphicsContext"/> class.</summary>
    public BufferedGraphicsContext()
    {
    }

    /// <summary>Gets or sets the maximum size of the buffer to use.</summary>
    public Size MaximumBuffer
    {
        get => _maximumBuffer;
        set
        {
            if (value.Width <= 0 || value.Height <= 0)
            {
                throw new ArgumentException("MaximumBuffer width and height must be positive.", nameof(value));
            }

            lock (_sync)
            {
                _maximumBuffer = value;
                if (_pooledBitmap is not null
                    && (_pooledBitmap.Width > value.Width || _pooledBitmap.Height > value.Height))
                {
                    if (_pooledLeased)
                    {
                        _invalidatePending = true;
                    }
                    else
                    {
                        _pooledBitmap.Dispose();
                        _pooledBitmap = null;
                    }
                }
            }
        }
    }

    /// <summary>Creates a graphics buffer of the specified size using the pixel format of the specified <see cref="Graphics"/>.</summary>
    public BufferedGraphics Allocate(Graphics? targetGraphics, Rectangle targetRectangle)
    {
        float dpiX = targetGraphics?.DpiX ?? SystemDisplayDpi.DpiX;
        float dpiY = targetGraphics?.DpiY ?? SystemDisplayDpi.DpiY;
        Bitmap bitmap = AcquireBufferBitmap(targetRectangle, dpiX, dpiY, out bool isPooled);
        return new BufferedGraphics(this, targetGraphics, IntPtr.Zero, targetRectangle, bitmap, isPooled);
    }

    /// <summary>Creates a graphics buffer of the specified size using the pixel format of the specified <see cref="Graphics"/>.</summary>
    public BufferedGraphics Allocate(IntPtr targetDC, Rectangle targetRectangle)
    {
        float dpiX = SystemDisplayDpi.DpiX;
        float dpiY = SystemDisplayDpi.DpiY;
        if (targetDC != IntPtr.Zero)
        {
            (_, _, dpiX, dpiY) = GdiHandleInterop.GetHdcMetrics(targetDC);
        }

        Bitmap bitmap = AcquireBufferBitmap(targetRectangle, dpiX, dpiY, out bool isPooled);
        return new BufferedGraphics(this, null, targetDC, targetRectangle, bitmap, isPooled);
    }

    /// <summary>Disposes of the current graphics buffer, if a buffer has been allocated and has not yet been disposed.</summary>
    public void Invalidate()
    {
        lock (_sync)
        {
            if (_pooledLeased)
            {
                _invalidatePending = true;
            }
            else if (_pooledBitmap is not null)
            {
                _pooledBitmap.Dispose();
                _pooledBitmap = null;
            }
        }
    }

    /// <summary>Releases all resources used by the <see cref="BufferedGraphicsContext"/>.</summary>
    public void Dispose()
    {
        Invalidate();
        GC.SuppressFinalize(this);
    }

    /// <summary>Allows an object to try to free resources before it is reclaimed by garbage collection.</summary>
    ~BufferedGraphicsContext() => Dispose();

    internal void ReleaseBuffer(Bitmap bitmap, bool isPooled)
    {
        if (!isPooled)
        {
            bitmap.Dispose();
            return;
        }

        lock (_sync)
        {
            if (ReferenceEquals(_pooledBitmap, bitmap))
            {
                _pooledLeased = false;
                if (_invalidatePending)
                {
                    _invalidatePending = false;
                    _pooledBitmap.Dispose();
                    _pooledBitmap = null;
                }
            }
            else
            {
                bitmap.Dispose();
            }
        }
    }

    private Bitmap AcquireBufferBitmap(Rectangle targetRectangle, float dpiX, float dpiY, out bool isPooled)
    {
        int width = Math.Max(1, targetRectangle.Width);
        int height = Math.Max(1, targetRectangle.Height);

        lock (_sync)
        {
            if (!_pooledLeased && width <= _maximumBuffer.Width && height <= _maximumBuffer.Height)
            {
                if (_pooledBitmap is not null && (_pooledBitmap.Width != width || _pooledBitmap.Height != height))
                {
                    _pooledBitmap.Dispose();
                    _pooledBitmap = null;
                }

                _pooledBitmap ??= new Bitmap(width, height);
                _pooledBitmap.NativeBitmap?.Erase(SKColors.Empty);
                _pooledBitmap.InvalidateCachedImage();
                _pooledBitmap.SetResolution(dpiX, dpiY);
                _pooledLeased = true;
                _invalidatePending = false;
                isPooled = true;
                return _pooledBitmap;
            }
        }

        var unpooled = new Bitmap(width, height);
        unpooled.SetResolution(dpiX, dpiY);
        isPooled = false;
        return unpooled;
    }
}
