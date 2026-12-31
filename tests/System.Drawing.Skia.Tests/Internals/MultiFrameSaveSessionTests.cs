using System.Drawing.Internals;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class MultiFrameSaveSessionTests
{
    [Fact]
    public void FlushAndClose_WithOwnsStreamTrue_WritesTiffDisposesStreamAndIsIdempotent()
    {
        using var page0 = CreateBitmap(4, 4, SKColors.Red);
        using var page1 = CreateBitmap(4, 4, SKColors.Green);
        var stream = new TrackingMemoryStream();

        var session = new MultiFrameSaveSession(stream, ownsStream: true, compress: false, dpiX: 120f, dpiY: 120f, page0);
        session.AddPage(page1);
        session.FlushAndClose();
        session.FlushAndClose();

        Assert.True(stream.IsDisposed);
        Assert.True(stream.CapturedBytes.Length > 16);

        DecodedImageResult? decoded = MultiFrameImageCodec.DecodeFromBytes(stream.CapturedBytes);
        Assert.NotNull(decoded);
        try
        {
            Assert.NotNull(decoded.Frames);
            Assert.Equal(2, decoded.Frames.Length);
        }
        finally
        {
            foreach (SKBitmap frame in decoded.Frames!)
            {
                frame.Dispose();
            }
        }

        session.Dispose();
        session.Dispose();
        Assert.Throws<ObjectDisposedException>(() => session.AddPage(page0));
    }

    [Fact]
    public void Dispose_WhenUnflushed_AutomaticallyFlushesPages()
    {
        using var page0 = CreateBitmap(3, 3, SKColors.Blue);
        using var stream = new MemoryStream();

        using (var session = new MultiFrameSaveSession(stream, ownsStream: false, compress: true, dpiX: 96f, dpiY: 96f, page0))
        {
            Assert.Equal(0, stream.Length);
        }

        Assert.True(stream.Length > 16);
    }

    [Fact]
    public void Dispose_WhenUnderlyingStreamThrowsOnWrite_SwallowsExceptionAndDisposesOwnedStream()
    {
        using var page0 = CreateBitmap(3, 3, SKColors.Yellow);
        var throwingStream = new ThrowingWriteStream();

        var session = new MultiFrameSaveSession(throwingStream, ownsStream: true, compress: true, dpiX: 96f, dpiY: 96f, page0);
        Exception? exception = Record.Exception(() => session.Dispose());

        Assert.Null(exception);
        Assert.True(throwingStream.IsDisposed);
    }

    private static SKBitmap CreateBitmap(int width, int height, SKColor color)
    {
        var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        bitmap.Erase(color);
        return bitmap;
    }

    private sealed class TrackingMemoryStream : MemoryStream
    {
        public byte[] CapturedBytes { get; private set; } = [];

        public bool IsDisposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            if (!IsDisposed)
            {
                CapturedBytes = ToArray();
                IsDisposed = true;
            }

            base.Dispose(disposing);
        }
    }

    private sealed class ThrowingWriteStream : Stream
    {
        public bool IsDisposed { get; private set; }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => 0;

        public override long Position
        {
            get => 0;
            set => throw new NotSupportedException();
        }

        public override void Flush() => throw new IOException("Simulated flush failure.");

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new IOException("Simulated write failure.");

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }
}
