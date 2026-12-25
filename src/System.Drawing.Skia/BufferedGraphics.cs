using System.Drawing.Internals;

namespace System.Drawing;

/// <summary>
/// Provides a graphics buffer for double buffering.
/// </summary>
public sealed class BufferedGraphics : IDisposable
{
    private readonly BufferedGraphicsContext? _context;
    private readonly Graphics? _targetGraphics;
    private readonly IntPtr _targetDC;
    private readonly Rectangle _targetRectangle;
    private readonly bool _isPooled;
    private Bitmap? _bufferBitmap;
    private Graphics? _bufferGraphics;
    private bool _disposed;

    internal BufferedGraphics(
        BufferedGraphicsContext? context,
        Graphics? targetGraphics,
        IntPtr targetDC,
        Rectangle targetRectangle,
        Bitmap bufferBitmap,
        bool isPooled)
    {
        _context = context;
        _targetGraphics = targetGraphics;
        _targetDC = targetDC;
        _targetRectangle = targetRectangle;
        _bufferBitmap = bufferBitmap;
        _isPooled = isPooled;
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
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_targetGraphics is not null)
        {
            Render(_targetGraphics);
        }
        else if (_targetDC != IntPtr.Zero)
        {
            Render(_targetDC);
        }
    }

    /// <summary>Writes the contents of the graphics buffer to the specified <see cref="Drawing.Graphics"/> object.</summary>
    public void Render(Graphics? target)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (target is not null && _bufferBitmap is not null)
        {
            _bufferGraphics?.Flush();
            target.DrawImage(
                _bufferBitmap,
                new Rectangle(_targetRectangle.X, _targetRectangle.Y, _bufferBitmap.Width, _bufferBitmap.Height),
                0,
                0,
                _bufferBitmap.Width,
                _bufferBitmap.Height,
                GraphicsUnit.Pixel);
        }
    }

    /// <summary>Writes the contents of the graphics buffer to the device context associated with the specified <see cref="IntPtr"/> handle.</summary>
    public void Render(IntPtr targetDC)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (targetDC != IntPtr.Zero && _bufferBitmap?.NativeBitmap is { } nativeBmp)
        {
            _bufferGraphics?.Flush();
            var destRect = new Rectangle(
                _targetRectangle.X,
                _targetRectangle.Y,
                Math.Max(1, _targetRectangle.Width),
                Math.Max(1, _targetRectangle.Height));
            GdiHandleInterop.BlitBitmapToHdc(nativeBmp, targetDC, destRect);
        }
    }

    /// <summary>Releases all resources used by the <see cref="BufferedGraphics"/> object.</summary>
    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            _bufferGraphics?.Dispose();
            _bufferGraphics = null;

            Bitmap? bmp = _bufferBitmap;
            _bufferBitmap = null;
            if (bmp is not null)
            {
                if (_context is not null)
                {
                    _context.ReleaseBuffer(bmp, _isPooled);
                }
                else
                {
                    bmp.Dispose();
                }
            }
        }

        GC.SuppressFinalize(this);
    }
}
