#if ANDROID
using Android.Graphics;
using Android.Hardware.Display;
using Android.Media;
using Android.Media.Projection;
using Android.OS;
using Android.Views;
using Java.Nio;
using SkiaSharp;

namespace System.Drawing.Internals;

internal sealed class AndroidMediaProjectionSession : IDisposable
{
    private readonly MediaProjection _projection;
    private readonly HandlerThread _handlerThread;
    private readonly Handler _handler;
    private readonly ImageReader _imageReader;
    private readonly VirtualDisplay _virtualDisplay;
    private readonly ProjectionCallback _callback;
    private readonly FrameAvailableListener _frameListener;
    private readonly object _captureLock = new();
    private volatile bool _stopped;
    private bool _disposed;

    public AndroidMediaProjectionSession(MediaProjection projection, int displayWidth, int displayHeight, int densityDpi)
    {
        _projection = projection;
        DisplayWidth = displayWidth;
        DisplayHeight = displayHeight;

        _handlerThread = new HandlerThread("System.Drawing.Skia.MediaProjection");
        _handlerThread.Start();

        try
        {
            Looper looper = _handlerThread.Looper
                ?? throw new InvalidOperationException("Failed to initialize HandlerThread Looper for MediaProjection.");
            _handler = new Handler(looper);

            // Android 14+ (API 34+) requires registering a callback before calling CreateVirtualDisplay.
            _callback = new ProjectionCallback(this);
            _projection.RegisterCallback(_callback, _handler);

            _imageReader = ImageReader.NewInstance(
                displayWidth,
                displayHeight,
                (ImageFormatType)Format.Rgba8888,
                maxImages: 2)
                ?? throw new InvalidOperationException("Failed to create Android ImageReader for MediaProjection.");

            _frameListener = new FrameAvailableListener();
            _imageReader.SetOnImageAvailableListener(_frameListener, _handler);

            _virtualDisplay = _projection.CreateVirtualDisplay(
                "System.Drawing.Skia.ScreenCapture",
                displayWidth,
                displayHeight,
                densityDpi,
                DisplayFlags.None,
                _imageReader.Surface,
                null,
                _handler)
                ?? throw new InvalidOperationException("Failed to create Android VirtualDisplay for MediaProjection.");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public MediaProjection Projection => _projection;

    public int DisplayWidth { get; }

    public int DisplayHeight { get; }

    public bool IsActive => !_stopped && !_disposed;

    public bool TryCapture(int sourceX, int sourceY, int width, int height, out SKBitmap? bitmap)
    {
        bitmap = null;

        lock (_captureLock)
        {
            if (_stopped || _disposed)
            {
                return false;
            }

            using Android.Media.Image? image = AcquireFrame();
            if (image is null)
            {
                return false;
            }

            bitmap = ExtractRegion(image, sourceX, sourceY, width, height);
            return true;
        }
    }

    private Android.Media.Image? AcquireFrame()
    {
        Android.Media.Image? image = _imageReader.AcquireLatestImage();
        if (image is not null)
        {
            return image;
        }

        _frameListener.Reset();
        image = _imageReader.AcquireLatestImage();
        if (image is not null)
        {
            return image;
        }

        if (!_frameListener.Wait(TimeSpan.FromSeconds(2)) || _stopped || _disposed)
        {
            return null;
        }

        return _imageReader.AcquireLatestImage();
    }

    private static unsafe SKBitmap ExtractRegion(Android.Media.Image image, int sourceX, int sourceY, int width, int height)
    {
        Android.Media.Image.Plane[]? planes = image.GetPlanes();
        if (planes is null || planes.Length == 0)
        {
            throw new InvalidOperationException("Android MediaProjection frame contained no image planes.");
        }

        Android.Media.Image.Plane plane = planes[0];
        ByteBuffer buffer = plane.Buffer
            ?? throw new InvalidOperationException("Android MediaProjection image plane buffer was null.");

        int imgWidth = image.Width;
        int imgHeight = image.Height;
        int pixelStride = plane.PixelStride;
        int rowStride = plane.RowStride;

        buffer.Rewind();
        int remaining = buffer.Remaining();
        byte[] srcBytes = new byte[remaining];
        buffer.Get(srcBytes);

        var result = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        result.Erase(SKColors.Transparent);

        int srcStartX = Math.Max(0, sourceX);
        int srcStartY = Math.Max(0, sourceY);
        int srcEndX = Math.Min(imgWidth, sourceX + width);
        int srcEndY = Math.Min(imgHeight, sourceY + height);

        int copyWidth = srcEndX - srcStartX;
        int copyHeight = srcEndY - srcStartY;
        if (copyWidth <= 0 || copyHeight <= 0)
        {
            return result;
        }

        int dstStartX = srcStartX - sourceX;
        int dstStartY = srcStartY - sourceY;
        int dstRowBytes = result.RowBytes;
        byte* dstBase = (byte*)result.GetPixels();

        fixed (byte* srcBase = srcBytes)
        {
            for (int row = 0; row < copyHeight; row++)
            {
                int srcOffset = ((srcStartY + row) * rowStride) + (srcStartX * pixelStride);
                if (srcOffset < 0 || srcOffset + (copyWidth * pixelStride) > remaining)
                {
                    break;
                }

                byte* dstRow = dstBase + ((dstStartY + row) * dstRowBytes) + (dstStartX * 4);
                if (pixelStride == 4)
                {
                    Buffer.MemoryCopy(srcBase + srcOffset, dstRow, copyWidth * 4L, copyWidth * 4L);
                }
                else
                {
                    byte* srcPixel = srcBase + srcOffset;
                    for (int col = 0; col < copyWidth; col++)
                    {
                        dstRow[col * 4] = srcPixel[0];
                        dstRow[(col * 4) + 1] = srcPixel[1];
                        dstRow[(col * 4) + 2] = srcPixel[2];
                        dstRow[(col * 4) + 3] = srcPixel[3];
                        srcPixel += pixelStride;
                    }
                }
            }
        }

        return result;
    }

    private void OnProjectionStopped()
    {
        _stopped = true;
        _frameListener?.Signal();
    }

    public void Dispose()
    {
        lock (_captureLock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _stopped = true;

            try
            {
                _virtualDisplay?.Release();
                _virtualDisplay?.Dispose();
            }
            catch
            {
                // Ignore teardown errors if the OS already reclaimed the VirtualDisplay.
            }

            try
            {
                _imageReader?.Close();
                _imageReader?.Dispose();
            }
            catch
            {
                // Ignore ImageReader teardown errors.
            }

            try
            {
                if (_callback is not null)
                {
                    _projection.UnregisterCallback(_callback);
                    _callback.Dispose();
                }
            }
            catch
            {
                // Ignore callback unregister errors.
            }

            _frameListener?.Dispose();
            _handler?.Dispose();
            _handlerThread.QuitSafely();
            _handlerThread.Dispose();
        }
    }

    private sealed class ProjectionCallback(AndroidMediaProjectionSession owner) : MediaProjection.Callback
    {
        public override void OnStop()
        {
            owner.OnProjectionStopped();
        }
    }

    private sealed class FrameAvailableListener : Java.Lang.Object, ImageReader.IOnImageAvailableListener
    {
        private readonly ManualResetEventSlim _frameReady = new(false);

        public void OnImageAvailable(ImageReader? reader)
        {
            _frameReady.Set();
        }

        public void Reset() => _frameReady.Reset();

        public void Signal() => _frameReady.Set();

        public bool Wait(TimeSpan timeout) => _frameReady.Wait(timeout);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _frameReady.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
#endif
