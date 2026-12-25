using System.Drawing;
using Xunit;

namespace System.Drawing.Skia.Tests;

public sealed class BufferedGraphicsManagerTests
{
    [Fact]
    public void Current_ReturnsSingletonContextThatCanAllocate()
    {
        BufferedGraphicsContext current = BufferedGraphicsManager.Current;

        Assert.NotNull(current);
        Assert.Same(current, BufferedGraphicsManager.Current);

        using var target = new Bitmap(16, 16);
        using Graphics g = Graphics.FromImage(target);
        using BufferedGraphics bg = current.Allocate(g, new Rectangle(0, 0, 16, 16));
        bg.Graphics.Clear(Color.Cyan);
        bg.Render();

        Assert.Equal(Color.Cyan.ToArgb(), target.GetPixel(8, 8).ToArgb());
    }
}
