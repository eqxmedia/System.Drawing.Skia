using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Skia.Tests;

public sealed class ImageAnimatorTests
{
    [Fact]
    public void CanAnimate_ReturnsFalseForNullSingleFrameAndMultiPageTiff()
    {
        Assert.False(ImageAnimator.CanAnimate(null));

        using var single = new Bitmap(8, 8);
        Assert.False(ImageAnimator.CanAnimate(single));

        ImageCodecInfo tiffCodec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Tiff.Guid);
        using var page1 = new Bitmap(4, 4);
        using var page2 = new Bitmap(4, 4);
        using var tiffStream = new MemoryStream();
        using (var initParams = new EncoderParameters(1))
        {
            initParams.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.MultiFrame);
            page1.Save(tiffStream, tiffCodec, initParams);
        }

        using (var lastParams = new EncoderParameters(1))
        {
            lastParams.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.LastFrame);
            page1.SaveAdd(page2, lastParams);
        }

        tiffStream.Position = 0;
        using Image tiff = Image.FromStream(tiffStream);
        Assert.False(ImageAnimator.CanAnimate(tiff));
    }

    [Fact]
    public void CanAnimate_ReturnsTrueForAnimatedGif()
    {
        using var stream = new MemoryStream(CreateTwoFrameGifBytes());
        using Image gif = Image.FromStream(stream);

        Assert.True(ImageAnimator.CanAnimate(gif));
    }

    [Fact]
    public void Animate_UpdateFrames_AndStopAnimate_AdvancesAnimatedGifFrames()
    {
        using var stream = new MemoryStream(CreateTwoFrameGifBytes());
        using var gif = (Bitmap)Image.FromStream(stream);
        using var frameChanged = new ManualResetEventSlim(false);
        int callbackCount = 0;

        EventHandler handler = (_, _) =>
        {
            Interlocked.Increment(ref callbackCount);
            frameChanged.Set();
        };

        Color initialPixel = gif.GetPixel(0, 0);
        ImageAnimator.Animate(gif, handler);
        try
        {
            bool signaled = frameChanged.Wait(TimeSpan.FromSeconds(3));
            Assert.True(signaled);
            Assert.True(Volatile.Read(ref callbackCount) >= 1);

            ImageAnimator.UpdateFrames(gif);
            ImageAnimator.UpdateFrames();

            Color updatedPixel = gif.GetPixel(0, 0);
            Assert.NotEqual(initialPixel.ToArgb(), updatedPixel.ToArgb());
        }
        finally
        {
            ImageAnimator.StopAnimate(gif, handler);
        }
    }

    [Fact]
    public void NonAnimatableAndNullCalls_DoNotThrow()
    {
        using var single = new Bitmap(4, 4);
        EventHandler handler = (_, _) => { };

        ImageAnimator.Animate(single, handler);
        ImageAnimator.UpdateFrames(single);
        ImageAnimator.UpdateFrames(null);
        ImageAnimator.UpdateFrames();
        ImageAnimator.StopAnimate(single, handler);
        ImageAnimator.StopAnimate(null!, handler);

        Assert.False(ImageAnimator.CanAnimate(single));
    }

    [Fact]
    public void Animate_ChainedHandlersThrowingCallbackAndDisposedImages_HandledResiliently()
    {
        using var stream1 = new MemoryStream(CreateTwoFrameGifBytes(delayCentiseconds: 2));
        using var stream2 = new MemoryStream(CreateTwoFrameGifBytes(delayCentiseconds: 250));
        var gif1 = (Bitmap)Image.FromStream(stream1);
        using var gif2 = (Bitmap)Image.FromStream(stream2);
        using var secondHandlerCalled = new ManualResetEventSlim(false);

        EventHandler throwingHandler = (_, _) => throw new InvalidOperationException("Simulated callback failure.");
        EventHandler signalingHandler = (_, _) => secondHandlerCalled.Set();
        EventHandler idleHandler = (_, _) => { };

        ImageAnimator.Animate(gif1, signalingHandler);
        ImageAnimator.Animate(gif1, throwingHandler);
        ImageAnimator.Animate(gif2, idleHandler);
        try
        {
            Assert.True(secondHandlerCalled.Wait(TimeSpan.FromSeconds(3)));

            // Partial handler removal keeps gif1 registered for signalingHandler.
            ImageAnimator.StopAnimate(gif1, throwingHandler);

            // Update single image while gif2 remains clean (exercising RefreshDirtyFlagUnsafe).
            ImageAnimator.UpdateFrames(gif1);

            // Wait for one more dirty tick, then dispose gif1 so UpdateFrames() and timer prune disposed images.
            secondHandlerCalled.Reset();
            Assert.True(secondHandlerCalled.Wait(TimeSpan.FromSeconds(3)));
            gif1.Dispose();

            ImageAnimator.UpdateFrames();
        }
        finally
        {
            ImageAnimator.StopAnimate(gif1, signalingHandler);
            ImageAnimator.StopAnimate(gif2, idleHandler);
            gif1.Dispose();
        }
    }

    private static byte[] CreateTwoFrameGifBytes(byte delayCentiseconds = 3)
    {
        return
        [
            0x47, 0x49, 0x46, 0x38, 0x39, 0x61, // GIF89a
            0x02, 0x00, 0x02, 0x00,             // 2x2
            0x80, 0x00, 0x00,                   // GCT 2 colors
            0xFF, 0x00, 0x00,                   // Red
            0x00, 0x00, 0xFF,                   // Blue
            0x21, 0xFF, 0x0B,
            0x4E, 0x45, 0x54, 0x53, 0x43, 0x41, 0x50, 0x45, 0x32, 0x2E, 0x30,
            0x03, 0x01, 0x00, 0x00, 0x00,
            // Frame 0 GCE
            0x21, 0xF9, 0x04, 0x04, delayCentiseconds, 0x00, 0x00, 0x00,
            0x2C, 0x00, 0x00, 0x00, 0x00, 0x02, 0x00, 0x02, 0x00, 0x00,
            0x02, 0x02, 0x84, 0x51, 0x00,
            // Frame 1 GCE
            0x21, 0xF9, 0x04, 0x04, delayCentiseconds, 0x00, 0x00, 0x00,
            0x2C, 0x00, 0x00, 0x00, 0x00, 0x02, 0x00, 0x02, 0x00, 0x00,
            0x02, 0x02, 0x8C, 0x53, 0x00,
            0x3B,
        ];
    }
}
