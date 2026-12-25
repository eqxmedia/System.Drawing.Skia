using System.Drawing;
using Xunit;

namespace System.Drawing.Skia.Tests;

public sealed class BufferedGraphicsTests
{
    [Fact]
    public void Render_DefaultTarget_DrawsAtTargetRectangleOffset()
    {
        using var targetBitmap = new Bitmap(32, 32);
        using Graphics targetGraphics = Graphics.FromImage(targetBitmap);
        targetGraphics.Clear(Color.White);

        using var context = new BufferedGraphicsContext();
        using BufferedGraphics buffer = context.Allocate(targetGraphics, new Rectangle(8, 6, 10, 10));
        buffer.Graphics.Clear(Color.Blue);
        buffer.Render();

        Assert.Equal(Color.White.ToArgb(), targetBitmap.GetPixel(2, 2).ToArgb());
        Assert.Equal(Color.Blue.ToArgb(), targetBitmap.GetPixel(10, 10).ToArgb());
    }

    [Fact]
    public void Render_ExplicitTargetGraphicsAndNull_Works()
    {
        using var targetBitmap = new Bitmap(20, 20);
        using Graphics targetGraphics = Graphics.FromImage(targetBitmap);
        targetGraphics.Clear(Color.Black);

        using var context = new BufferedGraphicsContext();
        using BufferedGraphics buffer = context.Allocate(null, new Rectangle(0, 0, 12, 12));
        buffer.Graphics.Clear(Color.Green);

        buffer.Render((Graphics?)null);
        Assert.Equal(Color.Black.ToArgb(), targetBitmap.GetPixel(4, 4).ToArgb());

        buffer.Render(targetGraphics);
        Assert.Equal(Color.Green.ToArgb(), targetBitmap.GetPixel(4, 4).ToArgb());
    }

    [Fact]
    public void Render_ToHdcAndZeroHdc_Works()
    {
        using var targetBitmap = new Bitmap(16, 16);
        using Graphics targetGraphics = Graphics.FromImage(targetBitmap);
        targetGraphics.Clear(Color.White);

        IntPtr hdc = targetGraphics.GetHdc();
        try
        {
            using var context = new BufferedGraphicsContext();
            using BufferedGraphics buffer = context.Allocate(hdc, new Rectangle(0, 0, 16, 16));
            buffer.Graphics.Clear(Color.Red);
            buffer.Render();
            buffer.Render(IntPtr.Zero);
            buffer.Render(hdc);

            Assert.NotNull(buffer.Graphics);
        }
        finally
        {
            targetGraphics.ReleaseHdc(hdc);
        }
    }

    [Fact]
    public void Dispose_WithoutContext_DisposesOwnedBitmapAndThrowsOnUse()
    {
        var bufferBitmap = new Bitmap(8, 8);
        var buffer = new BufferedGraphics(null, null, IntPtr.Zero, new Rectangle(0, 0, 8, 8), bufferBitmap, isPooled: false);
        buffer.Graphics.Clear(Color.Yellow);

        buffer.Dispose();
        buffer.Dispose();

        Assert.Throws<ObjectDisposedException>(() => _ = buffer.Graphics);
        Assert.Throws<ObjectDisposedException>(() => buffer.Render());
        Assert.Throws<ObjectDisposedException>(() => buffer.Render((Graphics?)null));
        Assert.Throws<ObjectDisposedException>(() => buffer.Render(IntPtr.Zero));
    }
}
