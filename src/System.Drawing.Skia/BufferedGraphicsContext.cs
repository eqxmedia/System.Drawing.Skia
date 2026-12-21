namespace System.Drawing;

/// <summary>
/// Provides methods for creating graphics buffers that can be used for double buffering.
/// </summary>
public sealed class BufferedGraphicsContext : IDisposable
{
    private const int DefaultMaxBufferWidth = 225;
    private const int DefaultMaxBufferHeight = 96;

    private Size _maximumBuffer = new(DefaultMaxBufferWidth, DefaultMaxBufferHeight);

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

            _maximumBuffer = value;
        }
    }

    /// <summary>Creates a graphics buffer of the specified size using the pixel format of the specified <see cref="Graphics"/>.</summary>
    public BufferedGraphics Allocate(Graphics? targetGraphics, Rectangle targetRectangle)
        => new(targetGraphics, targetRectangle);

    /// <summary>Creates a graphics buffer of the specified size using the pixel format of the specified <see cref="Graphics"/>.</summary>
    public BufferedGraphics Allocate(IntPtr targetDC, Rectangle targetRectangle)
        => new(null, targetRectangle);

    /// <summary>Disposes of the current graphics buffer, if a buffer has been allocated and has not yet been disposed.</summary>
    public void Invalidate()
    {
    }

    /// <summary>Releases all resources used by the <see cref="BufferedGraphicsContext"/>.</summary>
    public void Dispose()
    {
        Invalidate();
        GC.SuppressFinalize(this);
    }

    /// <summary>Allows an object to try to free resources before it is reclaimed by garbage collection.</summary>
    ~BufferedGraphicsContext() => Dispose();
}
