using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class GammaBitmapBlitterTests
{
    [Fact]
    public void DrawImage_1To1GammaCompositing_BlendsOverOpaqueAndTranslucentDestinations()
    {
        using var src = new Bitmap(8, 8, PixelFormat.Format32bppArgb);
        src.SetPixel(1, 1, Color.Transparent);
        src.SetPixel(2, 2, Color.FromArgb(255, 220, 40, 30));
        src.SetPixel(3, 3, Color.FromArgb(128, 40, 220, 80));
        src.SetPixel(4, 4, Color.FromArgb(128, 250, 200, 50));

        // Opaque destination + translucent destination + empty destination pixels.
        using var dst = new Bitmap(8, 8, PixelFormat.Format32bppArgb);
        dst.SetPixel(1, 1, Color.FromArgb(255, 10, 20, 30));
        dst.SetPixel(2, 2, Color.FromArgb(255, 10, 20, 30));
        dst.SetPixel(3, 3, Color.FromArgb(255, 30, 30, 180));
        dst.SetPixel(4, 4, Color.FromArgb(100, 20, 60, 200));

        using (Graphics g = Graphics.FromImage(dst))
        {
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.DrawImage(src, new RectangleF(0f, 0f, 8f, 8f));
        }

        // Transparent source leaves destination unchanged.
        Assert.Equal(Color.FromArgb(255, 10, 20, 30).ToArgb(), dst.GetPixel(1, 1).ToArgb());
        // Opaque source overwrites destination.
        Assert.Equal(Color.FromArgb(255, 220, 40, 30).ToArgb(), dst.GetPixel(2, 2).ToArgb());
        // Gamma-2.2 blend over opaque destination is brighter than linear-sRGB average.
        Color overOpaque = dst.GetPixel(3, 3);
        Assert.Equal(255, overOpaque.A);
        Assert.True(overOpaque.G > 145);
        // Blend over translucent destination produces combined alpha > 128.
        Color overTrans = dst.GetPixel(4, 4);
        Assert.InRange(overTrans.A, (byte)160, (byte)185);

        // Blend onto empty (A == 0) pixel.
        using var emptyDst = new Bitmap(8, 8, PixelFormat.Format32bppArgb);
        using (Graphics g2 = Graphics.FromImage(emptyDst))
        {
            g2.CompositingQuality = CompositingQuality.GammaCorrected;
            using var opacityAttrs = new ImageAttributes();
            opacityAttrs.SetColorMatrix(new ColorMatrix { Matrix33 = 0.5f });
            g2.DrawImage(src, new Rectangle(0, 0, 8, 8), 0, 0, 8, 8, GraphicsUnit.Pixel, opacityAttrs);
        }

        Color halfAlpha = emptyDst.GetPixel(2, 2);
        Assert.InRange(halfAlpha.A, (byte)126, (byte)129);
    }

    [Fact]
    public void DrawImage_ScaledBilinearAndNearestNeighbor_WithNonRectangularClipAndClampedSrcRect()
    {
        using var src = new Bitmap(6, 6, PixelFormat.Format32bppArgb);
        using (Graphics sg = Graphics.FromImage(src))
        {
            sg.Clear(Color.FromArgb(180, 30, 160, 240));
        }

        using var dst = new Bitmap(16, 16, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(dst))
        {
            g.Clear(Color.FromArgb(255, 20, 24, 32));
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using var clipPath = new GraphicsPath();
            clipPath.AddEllipse(2, 2, 12, 12);
            g.SetClip(clipPath);

            // Bilinear scaled blit with oversized srcRect (exercising TryClampSrcAndDevDstToBitmap).
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.DrawImage(src, new RectangleF(0f, 0f, 16f, 16f), new RectangleF(-1f, -1f, 8f, 8f), GraphicsUnit.Pixel);

            // Nearest-neighbor scaled blit with opacity ImageAttributes.
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            using var attrs = new ImageAttributes();
            attrs.SetColorMatrix(new ColorMatrix { Matrix33 = 0.75f });
            g.DrawImage(src, new RectangleF(1f, 1f, 14f, 14f), 0f, 0f, 6f, 6f, GraphicsUnit.Pixel, attrs);

            // Zero-opacity blit is a safe no-op.
            using var zeroAttrs = new ImageAttributes();
            zeroAttrs.SetColorMatrix(new ColorMatrix { Matrix33 = 0f });
            g.DrawImage(src, new RectangleF(0f, 0f, 16f, 16f), 0f, 0f, 6f, 6f, GraphicsUnit.Pixel, zeroAttrs);
        }

        // Outside elliptical clip (0, 0) remains untouched background.
        Assert.Equal(Color.FromArgb(255, 20, 24, 32).ToArgb(), dst.GetPixel(0, 0).ToArgb());
        // Inside center (8, 8) was blended toward cyan.
        Color center = dst.GetPixel(8, 8);
        Assert.True(center.B > 150);
        Assert.True(center.G > 100);
    }
}
