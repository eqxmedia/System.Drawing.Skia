using System.Drawing;
using System.Drawing.Drawing2D;
using Xunit;

namespace System.Drawing.Skia.Tests.Drawing2D;

public sealed class ColorBlendTests
{
    [Fact]
    public void DefaultConstructor_InitializesSingleElementArrays()
    {
        var blend = new ColorBlend();

        Assert.NotNull(blend.Colors);
        Assert.NotNull(blend.Positions);
        Assert.Single(blend.Colors);
        Assert.Single(blend.Positions);
        Assert.Equal(Color.Empty, blend.Colors[0]);
        Assert.Equal(0f, blend.Positions[0]);
    }

    [Fact]
    public void CountConstructor_InitializesArraysWithSpecifiedLength()
    {
        var blend = new ColorBlend(3);

        Assert.Equal(3, blend.Colors.Length);
        Assert.Equal(3, blend.Positions.Length);
        Assert.All(blend.Colors, c => Assert.Equal(Color.Empty, c));
        Assert.All(blend.Positions, p => Assert.Equal(0f, p));
    }

    [Fact]
    public void Properties_CanBeReplacedAndReadBack()
    {
        var blend = new ColorBlend();
        Color[] colors = [Color.Red, Color.Green, Color.Blue];
        float[] positions = [0f, 0.5f, 1f];

        blend.Colors = colors;
        blend.Positions = positions;

        Assert.Same(colors, blend.Colors);
        Assert.Same(positions, blend.Positions);
    }
}
