using System.Drawing;
using Xunit;

namespace System.Drawing.Skia.Tests;

public sealed class BufferedGraphicsContextTests
{
    [Fact]
    public void MaximumBuffer_DefaultAndValidation_Works()
    {
        using var context = new BufferedGraphicsContext();

        Assert.Equal(new Size(225, 96), context.MaximumBuffer);

        context.MaximumBuffer = new Size(320, 240);
        Assert.Equal(new Size(320, 240), context.MaximumBuffer);

        Assert.Throws<ArgumentException>(() => context.MaximumBuffer = new Size(0, 10));
        Assert.Throws<ArgumentException>(() => context.MaximumBuffer = new Size(10, -5));
    }

    [Fact]
    public void Allocate_PoolingReuseResizeAndConcurrentLease_Works()
    {
        using var targetBitmap = new Bitmap(300, 150);
        using Graphics targetGraphics = Graphics.FromImage(targetBitmap);
        using var context = new BufferedGraphicsContext();

        // First allocation within MaximumBuffer is pooled
        using (BufferedGraphics first = context.Allocate(targetGraphics, new Rectangle(0, 0, 20, 20)))
        {
            first.Graphics.Clear(Color.Red);

            // Second concurrent allocation while first is leased must be unpooled
            using BufferedGraphics concurrent = context.Allocate(targetGraphics, new Rectangle(0, 0, 20, 20));
            concurrent.Graphics.Clear(Color.Blue);
            Assert.NotSame(first.Graphics, concurrent.Graphics);
        }

        // Re-allocate same size: reuses pooled buffer and erases previous content
        using (BufferedGraphics reused = context.Allocate(targetGraphics, new Rectangle(0, 0, 20, 20)))
        {
            Assert.Equal(targetGraphics.DpiX, reused.Graphics.DpiX);
        }

        // Re-allocate different size within MaximumBuffer: replaces pooled buffer
        using (BufferedGraphics resized = context.Allocate(targetGraphics, new Rectangle(0, 0, 30, 25)))
        {
            Assert.NotNull(resized.Graphics);
        }

        // Allocate larger than MaximumBuffer: unpooled
        using (BufferedGraphics large = context.Allocate(targetGraphics, new Rectangle(0, 0, 250, 120)))
        {
            Assert.NotNull(large.Graphics);
        }
    }

    [Fact]
    public void MaximumBuffer_ShrinkingIdleAndLeased_InvalidatesPool()
    {
        using var context = new BufferedGraphicsContext
        {
            MaximumBuffer = new Size(100, 100),
        };

        // Idle pool shrink
        using (BufferedGraphics bg = context.Allocate(null, new Rectangle(0, 0, 80, 80)))
        {
            Assert.NotNull(bg.Graphics);
        }

        context.MaximumBuffer = new Size(40, 40);
        Assert.Equal(new Size(40, 40), context.MaximumBuffer);

        // Leased pool shrink defers disposal until release
        using (BufferedGraphics leased = context.Allocate(null, new Rectangle(0, 0, 30, 30)))
        {
            context.MaximumBuffer = new Size(10, 10);
            Assert.NotNull(leased.Graphics);
        }

        Assert.Equal(new Size(10, 10), context.MaximumBuffer);
    }

    [Fact]
    public void Invalidate_WhenIdleAndWhenLeased_Works()
    {
        using var context = new BufferedGraphicsContext();

        using (BufferedGraphics bg = context.Allocate(null, new Rectangle(0, 0, 16, 16)))
        {
            Assert.NotNull(bg.Graphics);
        }

        context.Invalidate();

        using (BufferedGraphics leased = context.Allocate(null, new Rectangle(0, 0, 16, 16)))
        {
            context.Invalidate();
            Assert.NotNull(leased.Graphics);
        }

        // Allocate with IntPtr.Zero
        using BufferedGraphics fromZeroHdc = context.Allocate(IntPtr.Zero, new Rectangle(0, 0, 0, 0));
        Assert.NotNull(fromZeroHdc.Graphics);
    }
}
