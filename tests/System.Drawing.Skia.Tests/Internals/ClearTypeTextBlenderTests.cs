using System.Drawing.Internals;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class ClearTypeTextBlenderTests
{
    private const string SampleText = "Hello ClearType";

    [Fact]
    public void TryDrawTextAndBlob_NullSurfaceOrUnsupportedState_ReturnsFalse()
    {
        var info = new SKImageInfo(200, 60, SKColorType.Bgra8888, SKAlphaType.Premul);
        using SKSurface surface = SKSurface.Create(info)!;
        using var font = new SKFont(SKTypeface.Default, 16f) { Edging = SKFontEdging.SubpixelAntialias };
        using var paint = new SKPaint { Color = SKColors.Black };
        using SKTextBlob blob = SKTextBlob.Create(SampleText, font)!;

        Assert.False(ClearTypeTextBlender.TryDrawText(surface.Canvas, null, SampleText, new SKPoint(10f, 30f), font, paint, 4));
        Assert.False(ClearTypeTextBlender.TryDrawBlob(surface.Canvas, null, blob, font, paint, 4));

        // Alias edging is rejected.
        font.Edging = SKFontEdging.Alias;
        Assert.False(ClearTypeTextBlender.TryDrawText(surface.Canvas, surface, SampleText, new SKPoint(10f, 30f), font, paint, 4));
        font.Edging = SKFontEdging.SubpixelAntialias;

        // Zero alpha is rejected.
        paint.Color = new SKColor(0, 0, 0, 0);
        Assert.False(ClearTypeTextBlender.TryDrawText(surface.Canvas, surface, SampleText, new SKPoint(10f, 30f), font, paint, 4));
        paint.Color = SKColors.Black;

        // Non-SrcOver blend mode is rejected.
        paint.BlendMode = SKBlendMode.Multiply;
        Assert.False(ClearTypeTextBlender.TryDrawText(surface.Canvas, surface, SampleText, new SKPoint(10f, 30f), font, paint, 4));
        paint.BlendMode = SKBlendMode.SrcOver;

        // Shader, ColorFilter, ImageFilter are rejected.
        using (SKShader shader = SKShader.CreateColor(SKColors.Red))
        {
            paint.Shader = shader;
            Assert.False(ClearTypeTextBlender.TryDrawText(surface.Canvas, surface, SampleText, new SKPoint(10f, 30f), font, paint, 4));
            paint.Shader = null;
        }

        using (SKColorFilter cf = SKColorFilter.CreateBlendMode(SKColors.Blue, SKBlendMode.SrcIn))
        {
            paint.ColorFilter = cf;
            Assert.False(ClearTypeTextBlender.TryDrawText(surface.Canvas, surface, SampleText, new SKPoint(10f, 30f), font, paint, 4));
            paint.ColorFilter = null;
        }

        using (SKImageFilter imgf = SKImageFilter.CreateBlur(1f, 1f))
        {
            paint.ImageFilter = imgf;
            Assert.False(ClearTypeTextBlender.TryDrawText(surface.Canvas, surface, SampleText, new SKPoint(10f, 30f), font, paint, 4));
            paint.ImageFilter = null;
        }

        // Non-rect clip path is rejected.
        surface.Canvas.Save();
        using (var ovalPath = new SKPath())
        {
            ovalPath.AddOval(new SKRect(0, 0, 100, 50));
            surface.Canvas.ClipPath(ovalPath);
            Assert.False(ClearTypeTextBlender.TryDrawText(surface.Canvas, surface, SampleText, new SKPoint(10f, 30f), font, paint, 4));
        }
        surface.Canvas.Restore();

        // Empty clip is rejected.
        surface.Canvas.Save();
        surface.Canvas.ClipRect(SKRect.Empty);
        Assert.False(ClearTypeTextBlender.TryDrawText(surface.Canvas, surface, SampleText, new SKPoint(10f, 30f), font, paint, 4));
        surface.Canvas.Restore();

        // Arbitrary rotation/scale matrix is rejected.
        surface.Canvas.Save();
        surface.Canvas.RotateDegrees(45f);
        Assert.False(ClearTypeTextBlender.TryDrawText(surface.Canvas, surface, SampleText, new SKPoint(10f, 30f), font, paint, 4));
        surface.Canvas.Restore();

        // Unsupported color type (Rgb565) is rejected.
        var info565 = new SKImageInfo(100, 40, SKColorType.Rgb565, SKAlphaType.Opaque);
        using SKSurface surface565 = SKSurface.Create(info565)!;
        Assert.False(ClearTypeTextBlender.TryDrawText(surface565.Canvas, surface565, SampleText, new SKPoint(10f, 25f), font, paint, 4));
    }

    [Theory]
    [InlineData(SKColorType.Bgra8888, SKFontEdging.SubpixelAntialias, true, 255, true, 4)]
    [InlineData(SKColorType.Bgra8888, SKFontEdging.SubpixelAntialias, true, 255, false, 0)]
    [InlineData(SKColorType.Bgra8888, SKFontEdging.SubpixelAntialias, false, 255, true, 12)]
    [InlineData(SKColorType.Bgra8888, SKFontEdging.Antialias, true, 255, true, 4)]
    [InlineData(SKColorType.Bgra8888, SKFontEdging.Antialias, false, 255, false, 4)]
    [InlineData(SKColorType.Bgra8888, SKFontEdging.SubpixelAntialias, true, 128, true, 4)]
    [InlineData(SKColorType.Bgra8888, SKFontEdging.SubpixelAntialias, false, 128, false, 4)]
    [InlineData(SKColorType.Rgba8888, SKFontEdging.SubpixelAntialias, true, 255, true, 4)]
    [InlineData(SKColorType.Rgba8888, SKFontEdging.SubpixelAntialias, false, 160, false, 8)]
    public void TryDrawTextAndBlob_ValidConfigurations_BlendsPixels(
        SKColorType colorType,
        SKFontEdging edging,
        bool darkForeground,
        byte alpha,
        bool opaqueBackground,
        int contrast)
    {
        var info = new SKImageInfo(220, 60, colorType, SKAlphaType.Premul);
        using SKSurface surface = SKSurface.Create(info)!;
        SKColor bgColor = opaqueBackground
            ? (darkForeground ? SKColors.White : SKColors.Black)
            : SKColors.Transparent;
        SKColor fgColor = darkForeground
            ? new SKColor(10, 15, 20, alpha)
            : new SKColor(245, 240, 235, alpha);

        surface.Canvas.Clear(bgColor);
        using var font = new SKFont(SKTypeface.Default, 18f) { Edging = edging };
        using var paint = new SKPaint { Color = fgColor };

        bool drewText = ClearTypeTextBlender.TryDrawText(surface.Canvas, surface, SampleText, new SKPoint(8f, 34f), font, paint, contrast);
        Assert.True(drewText);
        Assert.True(CountDifferingPixels(surface, bgColor) > 0);

        surface.Canvas.Clear(bgColor);
        using SKTextBlob blob = SKTextBlob.Create(SampleText, font, new SKPoint(8f, 34f))!;
        bool drewBlob = ClearTypeTextBlender.TryDrawBlob(surface.Canvas, surface, blob, font, paint, contrast);
        Assert.True(drewBlob);
        Assert.True(CountDifferingPixels(surface, bgColor) > 0);
    }

    [Fact]
    public void TryDrawTextAndBlob_Rotated90CwAndOutOfBoundsAndEmpty_HandleEdgeCases()
    {
        var info = new SKImageInfo(120, 220, SKColorType.Bgra8888, SKAlphaType.Premul);
        using SKSurface surface = SKSurface.Create(info)!;
        using var font = new SKFont(SKTypeface.Default, 16f) { Edging = SKFontEdging.SubpixelAntialias };
        using var paint = new SKPaint { Color = SKColors.Black };

        // Empty bounds (whitespace only) returns true cleanly.
        surface.Canvas.Clear(SKColors.White);
        Assert.True(ClearTypeTextBlender.TryDrawText(surface.Canvas, surface, "   ", new SKPoint(10f, 30f), font, paint, 4));

        // Completely outside clip bounds returns true cleanly.
        Assert.True(ClearTypeTextBlender.TryDrawText(surface.Canvas, surface, SampleText, new SKPoint(5000f, 5000f), font, paint, 4));

        // 90-degree clockwise rotation (vertical text path) is supported for both TryDrawText and TryDrawBlob.
        surface.Canvas.Clear(SKColors.White);
        surface.Canvas.Save();
        surface.Canvas.Translate(60f, 10f);
        surface.Canvas.RotateDegrees(90f);
        Assert.True(ClearTypeTextBlender.TryDrawText(surface.Canvas, surface, SampleText, SKPoint.Empty, font, paint, 4));
        surface.Canvas.Restore();
        Assert.True(CountDifferingPixels(surface, SKColors.White) > 0);

        surface.Canvas.Clear(SKColors.White);
        using SKTextBlob blob = SKTextBlob.Create(SampleText, font)!;
        surface.Canvas.Save();
        surface.Canvas.Translate(60f, 10f);
        surface.Canvas.RotateDegrees(90f);
        Assert.True(ClearTypeTextBlender.TryDrawBlob(surface.Canvas, surface, blob, font, paint, 4));
        surface.Canvas.Restore();
        Assert.True(CountDifferingPixels(surface, SKColors.White) > 0);
    }

    [Fact]
    public void TryDrawText_ExceedingMaxScratchWidth_ReturnsFalse()
    {
        var info = new SKImageInfo(2200, 48, SKColorType.Bgra8888, SKAlphaType.Premul);
        using SKSurface surface = SKSurface.Create(info)!;
        surface.Canvas.Clear(SKColors.White);

        using var font = new SKFont(SKTypeface.Default, 16f) { Edging = SKFontEdging.SubpixelAntialias };
        using var paint = new SKPaint { Color = SKColors.Black };
        string veryLong = new('W', 250);

        bool result = ClearTypeTextBlender.TryDrawText(surface.Canvas, surface, veryLong, new SKPoint(0f, 30f), font, paint, 4);
        Assert.False(result);
    }

    [Fact]
    public void TryDrawBlobAndText_WithFastContextAndTargetBitmap_BlendsPixelsAtOriginOffset()
    {
        var info = new SKImageInfo(240, 64, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var bitmap = new SKBitmap(info);
        using var surface = SKSurface.Create(info, bitmap.GetPixels(), bitmap.RowBytes, new SKSurfaceProperties(SKPixelGeometry.RgbHorizontal))!;
        surface.Canvas.Clear(SKColors.White);

        using var font = new SKFont(SKTypeface.Default, 18f) { Edging = SKFontEdging.SubpixelAntialias };
        using var paint = new SKPaint { Color = new SKColor(20, 30, 40, 255) };
        using SKTextBlob blob = SKTextBlob.Create(SampleText, font)!;

        var fastCtx = new TextDrawFastContext
        {
            Surface = surface,
            TargetBitmap = bitmap,
            HasTargetBitmapInfo = true,
            TargetWidth = bitmap.Width,
            TargetHeight = bitmap.Height,
            TargetRowBytes = bitmap.RowBytes,
            TargetColorType = bitmap.ColorType,
            IsKnownUnclipped = true,
            IsKnownSolidSrcOver = true,
            KnownSolidColor = paint.Color,
            PaintHasNoEffects = true,
            TextContrast = 4,
            HasCanvasMatrix = true,
            CanvasMatrix = surface.Canvas.TotalMatrix,
            HasResolvedEdging = true,
            ResolvedEdging = SKFontEdging.SubpixelAntialias,
        };

        bool drewBlob = ClearTypeTextBlender.TryDrawBlob(
            surface.Canvas,
            blob,
            new SKPoint(12f, 36f),
            blob.Bounds,
            font,
            paint,
            in fastCtx);
        Assert.True(drewBlob);
        Assert.True(CountDifferingPixels(surface, SKColors.White) > 0);

        surface.Canvas.Clear(SKColors.White);
        TextDrawFastContext fallbackBmpCtx = fastCtx with { HasTargetBitmapInfo = false };
        bool drewText = ClearTypeTextBlender.TryDrawText(
            surface.Canvas,
            SampleText,
            new SKPoint(12f, 36f),
            font,
            paint,
            in fallbackBmpCtx);
        Assert.True(drewText);
        Assert.True(CountDifferingPixels(surface, SKColors.White) > 0);
    }

    private static int CountDifferingPixels(SKSurface surface, SKColor baseline)
    {
        using SKPixmap pix = surface.PeekPixels();
        int count = 0;
        for (int y = 0; y < pix.Height; y++)
        {
            for (int x = 0; x < pix.Width; x++)
            {
                if (pix.GetPixelColor(x, y) != baseline)
                {
                    count++;
                }
            }
        }

        return count;
    }
}
