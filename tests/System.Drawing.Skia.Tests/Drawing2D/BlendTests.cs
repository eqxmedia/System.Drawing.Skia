using System.Drawing.Drawing2D;
using Xunit;

namespace System.Drawing.Skia.Tests.Drawing2D;

public sealed class BlendTests
{
    [Fact]
    public void DefaultConstructor_InitializesSingleElementArrays()
    {
        var blend = new Blend();

        Assert.NotNull(blend.Factors);
        Assert.NotNull(blend.Positions);
        Assert.Single(blend.Factors);
        Assert.Single(blend.Positions);
        Assert.Equal(0f, blend.Factors[0]);
        Assert.Equal(0f, blend.Positions[0]);
    }

    [Fact]
    public void CountConstructor_InitializesArraysWithSpecifiedLength()
    {
        var blend = new Blend(4);

        Assert.Equal(4, blend.Factors.Length);
        Assert.Equal(4, blend.Positions.Length);
        Assert.All(blend.Factors, f => Assert.Equal(0f, f));
        Assert.All(blend.Positions, p => Assert.Equal(0f, p));
    }

    [Fact]
    public void Properties_CanBeReplacedAndReadBack()
    {
        var blend = new Blend();
        float[] factors = [0f, 0.5f, 1f];
        float[] positions = [0f, 0.25f, 1f];

        blend.Factors = factors;
        blend.Positions = positions;

        Assert.Same(factors, blend.Factors);
        Assert.Same(positions, blend.Positions);
    }
}
