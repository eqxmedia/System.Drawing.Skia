#if IOS || MACCATALYST
using CoreMedia;
using CoreVideo;
using Foundation;
using ReplayKit;
using SkiaSharp;

namespace System.Drawing.Internals;

internal sealed class IosReplayKitSession : IDisposable
{
    private readonly object _stateLock = new();
    private readonly ManualResetEventSlim _frameReady = new(false);
    private readonly ManualResetEventSlim _startCompleted = new(false);
    private byte[]? _latestPixels;
    private int _latestWidth;
    private int _latestHeight;
    private int _latestRowBytes;
    private bool _started;
    private bool _startFailed;
    private bool _disposed;

    public bool IsActive
    {
        get
        {
            lock (_stateLock)
            {
                return !_disposed && !_startFailed;
            }
        }
    }

    public bool TryCapture(int sourceX, int sourceY, int width, int height, out SKBitmap? bitmap)
    {
        bitmap = null;

        if (!EnsureStarted())
        {
            return false;
        }

        if (!_frameReady.IsSet)
        {
            _frameReady.Wait(TimeSpan.FromSeconds(2));
        }

        byte[]? pixels;
        int frameWidth;
        int frameHeight;
        int rowBytes;

        lock (_stateLock)
        {
            if (_disposed || _startFailed || _latestPixels is null || _latestWidth <= 0 || _latestHeight <= 0)
            {
                return false;
            }

            pixels = _latestPixels;
            frameWidth = _latestWidth;
            frameHeight = _latestHeight;
            rowBytes = _latestRowBytes;
        }

        bitmap = ScreenCaptureBufferHelper.CropPixels(
            pixels,
            frameWidth,
            frameHeight,
            rowBytes,
            pixelStride: 4,
            SKColorType.Bgra8888,
            sourceX,
            sourceY,
            width,
            height);
        return true;
    }

    private bool EnsureStarted()
    {
        bool shouldStart = false;
        lock (_stateLock)
        {
            if (_disposed || _startFailed)
            {
                return false;
            }

            if (!_started)
            {
                _started = true;
                shouldStart = true;
            }
        }

        if (shouldStart)
        {
#pragma warning disable CA1422 // ReplayKit is intentionally used for iOS 15-26 / Mac Catalyst compatibility.
            RPScreenRecorder recorder = RPScreenRecorder.SharedRecorder;
            if (!recorder.Available)
            {
                MarkFailed();
                return false;
            }

            recorder.StartCapture(OnSampleBuffer, OnStartCompleted);
#pragma warning restore CA1422
        }

        if (!_startCompleted.IsSet)
        {
            // Allow enough time for the user to respond to the system ReplayKit consent prompt on first start.
            if (!_startCompleted.Wait(TimeSpan.FromSeconds(30)))
            {
                return false;
            }
        }

        lock (_stateLock)
        {
            return !_disposed && !_startFailed;
        }
    }

    private void OnStartCompleted(NSError? error)
    {
        if (error is not null)
        {
            MarkFailed();
        }

        _startCompleted.Set();
    }

    private unsafe void OnSampleBuffer(CMSampleBuffer sampleBuffer, RPSampleBufferType bufferType, NSError? error)
    {
        if (error is not null || bufferType != RPSampleBufferType.Video)
        {
            return;
        }

        using CVPixelBuffer? pixelBuffer = sampleBuffer.GetImageBuffer() as CVPixelBuffer;
        if (pixelBuffer is null)
        {
            return;
        }

        if (pixelBuffer.Lock(CVPixelBufferLock.ReadOnly) != CVReturn.Success)
        {
            return;
        }

        try
        {
            int width = (int)pixelBuffer.Width;
            int height = (int)pixelBuffer.Height;
            int rowBytes = (int)pixelBuffer.BytesPerRow;
            nint baseAddress = pixelBuffer.BaseAddress;
            if (width <= 0 || height <= 0 || rowBytes <= 0 || baseAddress == 0)
            {
                return;
            }

            int totalBytes = rowBytes * height;
            byte[] copy = new byte[totalBytes];
            fixed (byte* dst = copy)
            {
                Buffer.MemoryCopy((void*)baseAddress, dst, totalBytes, totalBytes);
            }

            lock (_stateLock)
            {
                if (_disposed)
                {
                    return;
                }

                _latestPixels = copy;
                _latestWidth = width;
                _latestHeight = height;
                _latestRowBytes = rowBytes;
            }

            _frameReady.Set();
        }
        finally
        {
            pixelBuffer.Unlock(CVPixelBufferLock.ReadOnly);
        }
    }

    private void MarkFailed()
    {
        lock (_stateLock)
        {
            _startFailed = true;
        }

        _startCompleted.Set();
        _frameReady.Set();
    }

    public void Dispose()
    {
        bool shouldStop;
        lock (_stateLock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            shouldStop = _started && !_startFailed;
            _latestPixels = null;
        }

        _startCompleted.Set();
        _frameReady.Set();

        if (shouldStop)
        {
            try
            {
#pragma warning disable CA1422 // ReplayKit is intentionally used for iOS 15-26 / Mac Catalyst compatibility.
                RPScreenRecorder.SharedRecorder.StopCapture(_ => { });
#pragma warning restore CA1422
            }
            catch
            {
                // Ignore stop errors if ReplayKit already ended the session.
            }
        }

        _frameReady.Dispose();
        _startCompleted.Dispose();
    }
}
#endif
