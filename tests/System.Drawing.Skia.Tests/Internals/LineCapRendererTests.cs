using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Internals;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class LineCapRendererTests
{
    [Fact]
    public void DrawLineEndpointCaps_ZeroLengthOrZeroWidth_DoesNotDraw()
    {
        using var bmp = new SKBitmap(16, 16);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.White);

        using var pen = new Pen(Color.Black, 6f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Square,
        };
        using var zeroWidthPaint = new SKPaint { Color = SKColors.Black, StrokeWidth = 0f, Style = SKPaintStyle.Stroke };
        using var thickPaint = new SKPaint { Color = SKColors.Black, StrokeWidth = 6f, Style = SKPaintStyle.Stroke };

        LineCapRenderer.DrawLineEndpointCaps(canvas, thickPaint, pen, 8f, 8f, 8f, 8f);
        LineCapRenderer.DrawLineEndpointCaps(canvas, zeroWidthPaint, pen, 2f, 8f, 14f, 8f);

        Assert.Equal(SKColors.White, bmp.GetPixel(8, 8));
        Assert.Equal(SKColors.White, bmp.GetPixel(2, 8));
    }

    [Theory]
    [InlineData(LineCap.Round, LineCap.Square)]
    [InlineData(LineCap.RoundAnchor, LineCap.SquareAnchor)]
    [InlineData(LineCap.Triangle, LineCap.Flat)]
    public void DrawLineEndpointCaps_VariousCaps_DrawsEndpointPixels(LineCap startCap, LineCap endCap)
    {
        using var bmp = new SKBitmap(32, 32);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.White);

        using var pen = new Pen(Color.Blue, 8f)
        {
            StartCap = startCap,
            EndCap = endCap,
        };
        using var paint = new SKPaint { Color = SKColors.Blue, StrokeWidth = 8f, Style = SKPaintStyle.Stroke };

        LineCapRenderer.DrawLineEndpointCaps(canvas, paint, pen, 10f, 16f, 22f, 16f);

        // Start cap extends to the left of x=10
        Assert.Equal(SKColors.Blue, bmp.GetPixel(8, 16));
    }

    [Fact]
    public void DrawArcEndpointCaps_InvalidBoundsAndValidSweepDirections_Works()
    {
        using var bmp = new SKBitmap(40, 40);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.White);

        using var pen = new Pen(Color.Red, 6f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Triangle,
        };
        using var paint = new SKPaint { Color = SKColors.Red, StrokeWidth = 6f, Style = SKPaintStyle.Stroke };

        // Non-positive width/height early returns
        LineCapRenderer.DrawArcEndpointCaps(canvas, paint, pen, SKRect.Create(5f, 5f, 0f, 20f), 0f, 90f);
        LineCapRenderer.DrawArcEndpointCaps(canvas, paint, pen, SKRect.Create(5f, 5f, 20f, -1f), 0f, 90f);
        Assert.Equal(SKColors.White, bmp.GetPixel(20, 20));

        // Positive and negative sweeps
        LineCapRenderer.DrawArcEndpointCaps(canvas, paint, pen, SKRect.Create(8f, 8f, 24f, 24f), 0f, 90f);
        LineCapRenderer.DrawArcEndpointCaps(canvas, paint, pen, SKRect.Create(8f, 8f, 24f, 24f), 180f, -90f);

        // Start of first arc is at (32, 20)
        Assert.Equal(SKColors.Red, bmp.GetPixel(32, 20));
    }
}
