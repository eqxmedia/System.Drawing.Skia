using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests;

public sealed class TextureBrushTests
{
    [Fact]
    public void Constructors_AllOverloads_InitializeCorrectly()
    {
        using var bmp = new Bitmap(8, 8);
        bmp.SetPixel(0, 0, Color.Red);
        using var attrs = new ImageAttributes();
        attrs.SetWrapMode(WrapMode.TileFlipXY);

        using var b1 = new TextureBrush(bmp);
        Assert.Equal(WrapMode.Tile, b1.WrapMode);

        using var b2 = new TextureBrush(bmp, WrapMode.Clamp);
        Assert.Equal(WrapMode.Clamp, b2.WrapMode);

        using var b3 = new TextureBrush(bmp, WrapMode.TileFlipX, new RectangleF(0f, 0f, 4f, 4f));
        Assert.Equal(WrapMode.TileFlipX, b3.WrapMode);

        using var b4 = new TextureBrush(bmp, WrapMode.TileFlipY, new Rectangle(1, 1, 4, 4));
        Assert.Equal(WrapMode.TileFlipY, b4.WrapMode);

        using var b5 = new TextureBrush(bmp, new RectangleF(0f, 0f, 6f, 6f));
        Assert.Equal(WrapMode.Tile, b5.WrapMode);

        using var b6 = new TextureBrush(bmp, new RectangleF(0f, 0f, 6f, 6f), attrs);
        Assert.Equal(WrapMode.TileFlipXY, b6.WrapMode);

        using var b7 = new TextureBrush(bmp, new Rectangle(0, 0, 6, 6));
        Assert.Equal(WrapMode.Tile, b7.WrapMode);

        using var b8 = new TextureBrush(bmp, new Rectangle(0, 0, 6, 6), attrs);
        Assert.Equal(WrapMode.TileFlipXY, b8.WrapMode);
    }

    [Fact]
    public void Constructors_NullImage_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new TextureBrush(null!));
        Assert.Throws<ArgumentNullException>(() => new TextureBrush(null!, WrapMode.Tile));
        Assert.Throws<ArgumentNullException>(() => new TextureBrush(null!, WrapMode.Tile, new RectangleF(0, 0, 4, 4)));
        Assert.Throws<ArgumentNullException>(() => new TextureBrush(null!, new RectangleF(0, 0, 4, 4), null));
    }

    [Fact]
    public void ImageAndTransformAndClone_WorkCorrectly()
    {
        using var bmp = new Bitmap(8, 8);
        bmp.SetPixel(2, 2, Color.Blue);
        using var brush = new TextureBrush(bmp, WrapMode.TileFlipX);

        using Image returnedImage = brush.Image;
        Assert.Equal(8, returnedImage.Width);
        Assert.Equal(8, returnedImage.Height);

        brush.WrapMode = WrapMode.TileFlipY;
        Assert.Equal(WrapMode.TileFlipY, brush.WrapMode);

        brush.TranslateTransform(4f, 5f);
        brush.TranslateTransform(1f, 2f, MatrixOrder.Append);
        brush.ScaleTransform(2f, 2f);
        brush.ScaleTransform(0.5f, 0.5f, MatrixOrder.Append);
        brush.RotateTransform(30f);
        brush.RotateTransform(-30f, MatrixOrder.Append);
        using var m = new Matrix(1, 0, 0, 1, 2, 3);
        brush.MultiplyTransform(m);
        brush.MultiplyTransform(m, MatrixOrder.Append);

        using var clone = (TextureBrush)brush.Clone();
        Assert.Equal(brush.WrapMode, clone.WrapMode);
        using Matrix cloneTransform = clone.Transform;
        Assert.False(cloneTransform.IsIdentity);

        brush.ResetTransform();
        using Matrix resetTransform = brush.Transform;
        Assert.True(resetTransform.IsIdentity);

        Assert.Throws<ArgumentNullException>(() => brush.Transform = null!);
    }

    [Fact]
    public void CreateSKPaint_FullAndCroppedAndWithAttributes_ProducesShader()
    {
        using var bmp = new Bitmap(8, 8);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Orange);
        }

        using var attrs = new ImageAttributes();
        attrs.SetColorMatrix(new ColorMatrix { Matrix33 = 0.5f });

        using var fullBrush = new TextureBrush(bmp, new Rectangle(0, 0, 8, 8), attrs);
        using SKPaint fullPaint = fullBrush.CreateSKPaint();
        Assert.NotNull(fullPaint.Shader);
        Assert.NotNull(fullPaint.ColorFilter);

        using var croppedBrush = new TextureBrush(bmp, WrapMode.Tile, new Rectangle(2, 2, 4, 4));
        using SKPaint croppedPaint = croppedBrush.CreateSKPaint(compensateHalfPixel: true);
        Assert.NotNull(croppedPaint.Shader);
    }

    [Fact]
    public void FillRectangle_ScaledBilinearSampling_MatchesGdiPlusTexelAlignment()
    {
        using var pat = new Bitmap(4, 4);
        for (int y = 0; y < 4; y++)
        {
            for (int x = 0; x < 4; x++)
            {
                Color color;
                if (x < 2)
                {
                    color = y < 2 ? Color.Red : Color.Blue;
                }
                else
                {
                    color = y < 2 ? Color.Lime : Color.Yellow;
                }

                pat.SetPixel(x, y, color);
            }
        }

        using var brush = new TextureBrush(pat, WrapMode.Tile);
        Assert.False(brush.HasTranslucentColors);

        using var dst = new Bitmap(12, 12);
        using (Graphics g = Graphics.FromImage(dst))
        {
            g.Clear(Color.White);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Default;
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.ScaleTransform(1.5f, 1.5f);
            g.FillRectangle(brush, 0, 0, 8, 8);
        }

        Color px1 = dst.GetPixel(1, 1);
        Color px2 = dst.GetPixel(2, 1);
        Color px3 = dst.GetPixel(3, 1);
        Assert.Equal(255, px1.R);
        Assert.Equal(0, px1.G);
        Assert.InRange(px2.R, 160, 180);
        Assert.InRange(px2.G, 75, 95);
        Assert.Equal(0, px3.R);
        Assert.Equal(255, px3.G);
    }
}
