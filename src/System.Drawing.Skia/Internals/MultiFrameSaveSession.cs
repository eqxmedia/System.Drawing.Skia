using SkiaSharp;

namespace System.Drawing.Internals;

internal sealed class MultiFrameSaveSession : IDisposable
{
    private readonly Stream _stream;
    private readonly bool _ownsStream;
    private readonly bool _compress;
    private readonly float _dpiX;
    private readonly float _dpiY;
    private readonly List<SKBitmap> _pages = [];
    private bool _flushed;
    private bool _disposed;

    public MultiFrameSaveSession(Stream stream, bool ownsStream, bool compress, float dpiX, float dpiY, SKBitmap firstPage)
    {
        _stream = stream;
        _ownsStream = ownsStream;
        _compress = compress;
        _dpiX = dpiX;
        _dpiY = dpiY;
        _pages.Add(SkiaBitmapCopy.Copy(firstPage));
    }

    public void AddPage(SKBitmap page)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_flushed)
        {
            throw new InvalidOperationException("Cannot add frames after the multi-frame image session has been flushed.");
        }

        _pages.Add(SkiaBitmapCopy.Copy(page));
    }

    public void FlushAndClose()
    {
        if (_disposed || _flushed)
        {
            return;
        }

        _flushed = true;
        if (_pages.Count > 0)
        {
            MultiFrameImageCodec.WriteTiff(_stream, _pages, _compress, _dpiX, _dpiY);
            _stream.Flush();
        }

        DisposePages();
        if (_ownsStream)
        {
            _stream.Dispose();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        if (!_flushed)
        {
            try
            {
                FlushAndClose();
            }
            catch
            {
                DisposePages();
                if (_ownsStream)
                {
                    _stream.Dispose();
                }
            }
        }

        _disposed = true;
    }

    private void DisposePages()
    {
        foreach (SKBitmap page in _pages)
        {
            page.Dispose();
        }

        _pages.Clear();
    }
}
