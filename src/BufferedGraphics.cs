namespace System.Drawing;

/// <summary>
/// Provides a graphics buffer for double buffering.
/// </summary>
public sealed class BufferedGraphics : IDisposable
{
    private readonly Graphics? _targetGraphics;
    private readonly Rectangle _targetRectangle;
    private Bitmap? _bufferBitmap;
    private Graphics? _bufferGraphics;
    private bool _disposed;

    internal BufferedGraphics(Graphics? targetGraphics, Rectangle targetRectangle)
    {
        _targetGraphics = targetGraphics;
        _targetRectangle = targetRectangle;
        int w = Math.Max(1, targetRectangle.Width);
        int h = Math.Max(1, targetRectangle.Height);
        _bufferBitmap = new Bitmap(w, h);
        if (targetGraphics is not null)
        {
            _bufferBitmap.SetResolution(targetGraphics.DpiX, targetGraphics.DpiY);
        }

        _bufferGraphics = Graphics.FromImage(_bufferBitmap, -targetRectangle.X, -targetRectangle.Y);
    }

    /// <summary>Gets a <see cref="Drawing.Graphics"/> object that outputs to the graphics buffer.</summary>
    public Graphics Graphics
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _bufferGraphics!;
        }
    }

    /// <summary>Writes the contents of the graphics buffer to the default device.</summary>
    public void Render()
    {
        if (_targetGraphics is not null)
        {
            Render(_targetGraphics);
        }
    }

    /// <summary>Writes the contents of the graphics buffer to the specified <see cref="Drawing.Graphics"/> object.</summary>
    public void Render(Graphics? target)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (target is not null && _bufferBitmap is not null)
        {
            target.DrawImage(_bufferBitmap, _targetRectangle.X, _targetRectangle.Y);
        }
    }

    /// <summary>Writes the contents of the graphics buffer to the device context associated with the specified <see cref="IntPtr"/> handle.</summary>
    public void Render(IntPtr targetDC)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    /// <summary>Releases all resources used by the <see cref="BufferedGraphics"/> object.</summary>
    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            _bufferGraphics?.Dispose();
            _bufferBitmap?.Dispose();
            _bufferGraphics = null;
            _bufferBitmap = null;
        }

        GC.SuppressFinalize(this);
    }
}
