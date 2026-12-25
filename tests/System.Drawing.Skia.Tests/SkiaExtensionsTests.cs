using System.Drawing;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests;

public sealed class SkiaExtensionsTests
{
    [Fact]
    public void ColorConversions_RoundTrip()
    {
        Color drawing = Color.FromArgb(123, 45, 67, 89);
        SKColor sk = drawing.ToSKColor();

        Assert.Equal(45, sk.Red);
        Assert.Equal(67, sk.Green);
        Assert.Equal(89, sk.Blue);
        Assert.Equal(123, sk.Alpha);
        Assert.Equal(drawing.ToArgb(), sk.ToDrawingColor().ToArgb());
    }

    [Fact]
    public void PointConversions_RoundTrip()
    {
        var p = new Point(10, -20);
        SKPoint skp = p.ToSKPoint();
        SKPointI skpi = p.ToSKPointI();

        Assert.Equal(10f, skp.X);
        Assert.Equal(-20f, skp.Y);
        Assert.Equal(p, skpi.ToDrawingPoint());
        Assert.Equal(new Point(11, -20), new SKPoint(10.6f, -19.6f).ToDrawingPoint());
        Assert.Equal(new PointF(1.5f, 2.5f), new PointF(1.5f, 2.5f).ToSKPoint().ToDrawingPointF());
    }

    [Fact]
    public void SizeConversions_RoundTrip()
    {
        var s = new Size(30, 40);
        SKSize sks = s.ToSKSize();
        SKSizeI sksi = s.ToSKSizeI();

        Assert.Equal(30f, sks.Width);
        Assert.Equal(40f, sks.Height);
        Assert.Equal(s, sksi.ToDrawingSize());
        Assert.Equal(new Size(3, 5), new SKSize(2.6f, 4.6f).ToDrawingSize());
        Assert.Equal(new SizeF(3.25f, 4.75f), new SizeF(3.25f, 4.75f).ToSKSize().ToDrawingSizeF());
    }

    [Fact]
    public void RectangleConversions_RoundTrip()
    {
        var r = new Rectangle(5, 10, 20, 30);
        SKRect skr = r.ToSKRect();
        SKRectI skri = r.ToSKRectI();

        Assert.Equal(5f, skr.Left);
        Assert.Equal(10f, skr.Top);
        Assert.Equal(25f, skr.Right);
        Assert.Equal(40f, skr.Bottom);
        Assert.Equal(r, skri.ToDrawingRectangle());
        Assert.Equal(new Rectangle(1, 2, 3, 4), new SKRect(1.1f, 1.9f, 4.1f, 5.9f).ToDrawingRectangle());
        Assert.Equal(new RectangleF(1.5f, 2.5f, 3.5f, 4.5f), new RectangleF(1.5f, 2.5f, 3.5f, 4.5f).ToSKRect().ToDrawingRectangleF());
    }

    [Theory]
    [InlineData(FontStyle.Regular)]
    [InlineData(FontStyle.Bold)]
    [InlineData(FontStyle.Italic)]
    [InlineData(FontStyle.Bold | FontStyle.Italic)]
    public void FontStyleConversions_RoundTrip(FontStyle style)
    {
        using SKFontStyle skStyle = style.ToSKFontStyle();
        FontStyle roundTripped = skStyle.ToDrawingFontStyle();

        Assert.Equal(style, roundTripped);
    }

    [Fact]
    public void BitmapFontAndGraphicsConversions_WorkAndValidateNull()
    {
        using var bitmap = new Bitmap(8, 8);
        bitmap.SetPixel(1, 2, Color.Red);
        SKBitmap skBitmap = bitmap.ToSKBitmap();
        Assert.Equal(8, skBitmap.Width);

        using Bitmap restoredBitmap = skBitmap.ToBitmap();
        Assert.Equal(Color.Red.ToArgb(), restoredBitmap.GetPixel(1, 2).ToArgb());

        using var font = new Font(FontFamily.GenericSansSerif, 14f, FontStyle.Bold, GraphicsUnit.Pixel);
        SKFont skFont = font.ToSKFont();
        Assert.Equal(14f, skFont.Size);

        using Font restoredFont = skFont.ToFont();
        Assert.Equal(14f, restoredFont.Size);

        using var zeroSizeSkFont = new SKFont { Size = 0f };
        using Font fallbackFont = zeroSizeSkFont.ToFont();
        Assert.Equal(12f, fallbackFont.Size);

        using var skCanvas = new SKCanvas(skBitmap);
        using Graphics g = skCanvas.ToGraphics();
        Assert.Same(skCanvas, g.ToSKCanvas());

        Assert.Throws<ArgumentNullException>(() => ((SKFontStyle)null!).ToDrawingFontStyle());
        Assert.Throws<ArgumentNullException>(() => ((Bitmap)null!).ToSKBitmap());
        Assert.Throws<ArgumentNullException>(() => ((SKBitmap)null!).ToBitmap());
        Assert.Throws<ArgumentNullException>(() => ((Font)null!).ToSKFont());
        Assert.Throws<ArgumentNullException>(() => ((SKFont)null!).ToFont());
        Assert.Throws<ArgumentNullException>(() => ((SKCanvas)null!).ToGraphics());
        Assert.Throws<ArgumentNullException>(() => ((Graphics)null!).ToSKCanvas());
    }

    [Theory]
    [InlineData(GraphicsUnit.Pixel, 12f, 96f, 12f)]
    [InlineData(GraphicsUnit.Point, 72f, 96f, 96f)]
    [InlineData(GraphicsUnit.Inch, 1f, 96f, 96f)]
    [InlineData(GraphicsUnit.Millimeter, 25.4f, 96f, 96f)]
    [InlineData(GraphicsUnit.Display, 10f, 96f, 10f)]
    [InlineData(GraphicsUnit.Document, 300f, 96f, 96f)]
    [InlineData(GraphicsUnit.World, 15f, 96f, 15f)]
    public void ToPixels_AllUnits_ReturnsExpectedPixels(GraphicsUnit unit, float size, float dpi, float expected)
    {
        float actual = SkiaExtensions.ToPixels(size, unit, dpi);

        Assert.Equal(expected, actual, precision: 3);
    }
}
