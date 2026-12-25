using System.Drawing;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests;

public sealed class SolidBrushTests
{
    [Fact]
    public void Constructor_AndColorProperty_RoundTrip()
    {
        using var brush = new SolidBrush(Color.CornflowerBlue);

        Assert.Equal(Color.CornflowerBlue, brush.Color);

        brush.Color = Color.Crimson;
        Assert.Equal(Color.Crimson, brush.Color);
    }

    [Fact]
    public void Clone_ReturnsIndependentCopy()
    {
        using var original = new SolidBrush(Color.DarkGreen);
        using var clone = (SolidBrush)original.Clone();

        Assert.NotSame(original, clone);
        Assert.Equal(Color.DarkGreen, clone.Color);

        clone.Color = Color.Gold;
        Assert.Equal(Color.DarkGreen, original.Color);
    }

    [Fact]
    public void HasTranslucentColors_ReturnsExpectedValues()
    {
        using var opaque = new SolidBrush(Color.FromArgb(255, 10, 20, 30));
        using var transparent = new SolidBrush(Color.FromArgb(0, 10, 20, 30));
        using var translucent = new SolidBrush(Color.FromArgb(128, 10, 20, 30));

        Assert.False(opaque.HasTranslucentColors);
        Assert.False(transparent.HasTranslucentColors);
        Assert.True(translucent.HasTranslucentColors);
    }

    [Fact]
    public void CreateSKPaint_ReturnsExpectedFillPaint()
    {
        using var brush = new SolidBrush(Color.FromArgb(200, 12, 34, 56));
        using SKPaint paint = brush.CreateSKPaint();

        Assert.Equal(brush.Color.ToSKColor(), paint.Color);
        Assert.Equal(SKPaintStyle.Fill, paint.Style);
        Assert.True(paint.IsAntialias);
    }
}
