using SkiaSharp;

namespace System.Drawing.Internals;

/// <summary>
/// Compensates for DirectWrite's asymmetric foreground-luminance gamma boost on Windows so that
/// Skia ClearType subpixel text blends with the linear sRGB coverage and <see cref="Graphics.TextContrast"/>
/// behavior of GDI+.
/// </summary>
internal static class ClearTypeTextBlender
{
    private const int MaxScratchWidth = 2048;
    private const int MaxScratchHeight = 1024;
    private const int DefaultScratchWidth = 512;
    private const int DefaultScratchHeight = 64;

    // Precomputed LUTs indexed by Graphics.TextContrast (0..12).
    // Default TextContrast = 4 -> Light gamma = 1.80 (cancels DirectWrite's ~1/1.8 white-text lift)
    // and Dark gamma = 0.80 (cancels DirectWrite's dark-text thinning on light surfaces without halo).
    private static readonly byte[][] s_lightGammaLuts = BuildLightGammaLuts();
    private static readonly byte[][] s_darkGammaLuts = BuildDarkGammaLuts();

#pragma warning disable IDE1006 // [ThreadStatic] fields use t_ prefix per dotnet/runtime coding style
    [ThreadStatic]
    private static SKBitmap? t_scratchBitmap;

    [ThreadStatic]
    private static SKSurface? t_scratchSurface;

    [ThreadStatic]
    private static SKPaint? t_whiteMaskPaint;

    [ThreadStatic]
    private static SKPaint? t_blackMaskPaint;
#pragma warning restore IDE1006

    private static byte[][] BuildLightGammaLuts()
    {
        var luts = new byte[13][];
        for (int contrast = 0; contrast <= 12; contrast++)
        {
            float gamma = Math.Clamp(2.2f - contrast * 0.1f, 1.0f, 2.4f);
            var lut = new byte[256];
            lut[0] = 0;
            lut[255] = 255;
            for (int i = 1; i < 255; i++)
            {
                lut[i] = (byte)Math.Clamp((int)MathF.Round(MathF.Pow(i / 255f, gamma) * 255f), 0, 255);
            }
            luts[contrast] = lut;
        }

        return luts;
    }

    private static byte[][] BuildDarkGammaLuts()
    {
        var luts = new byte[13][];
        for (int contrast = 0; contrast <= 12; contrast++)
        {
            float gamma = Math.Clamp(1.0f - contrast * 0.05f, 0.5f, 1.0f);
            var lut = new byte[256];
            lut[0] = 0;
            lut[255] = 255;
            for (int i = 1; i < 255; i++)
            {
                lut[i] = (byte)Math.Clamp((int)MathF.Round(MathF.Pow(i / 255f, gamma) * 255f), 0, 255);
            }
            luts[contrast] = lut;
        }

        return luts;
    }

    public static bool TryDrawBlob(
        SKCanvas canvas,
        SKSurface? surface,
        SKTextBlob blob,
        SKFont skFont,
        SKPaint paint,
        int textContrast)
    {
        if (!CanApply(canvas, surface, skFont, paint, out var dstPixmap, out var fg, out bool isDarkFg, out bool isPureTranslate, out var matrix))
        {
            return false;
        }

        using (dstPixmap)
        {
            var bounds = blob.Bounds;
            if (bounds.IsEmpty)
            {
                return true;
            }

            float devLeft, devTop, devRight, devBottom;
            if (isPureTranslate)
            {
                devLeft = bounds.Left + matrix.TransX;
                devTop = bounds.Top + matrix.TransY;
                devRight = bounds.Right + matrix.TransX;
                devBottom = bounds.Bottom + matrix.TransY;
            }
            else
            {
                var devBounds = matrix.MapRect(bounds);
                devLeft = devBounds.Left;
                devTop = devBounds.Top;
                devRight = devBounds.Right;
                devBottom = devBounds.Bottom;
            }

            return DrawMaskAndBlend(
                canvas,
                dstPixmap,
                fg,
                isDarkFg,
                textContrast,
                skFont.Edging == SKFontEdging.Antialias,
                isPureTranslate,
                devLeft,
                devTop,
                devRight,
                devBottom,
                matrix,
                blob,
                text: null,
                textX: 0f,
                textBaselineY: 0f,
                textFont: null);
        }
    }

    public static bool TryDrawText(
        SKCanvas canvas,
        SKSurface? surface,
        string text,
        float x,
        float baselineY,
        SKFont skFont,
        SKPaint paint,
        int textContrast)
    {
        if (!CanApply(canvas, surface, skFont, paint, out var dstPixmap, out var fg, out bool isDarkFg, out bool isPureTranslate, out var matrix))
        {
            return false;
        }

        using (dstPixmap)
        {
            skFont.MeasureText(text, out var bounds);
            if (bounds.IsEmpty)
            {
                return true;
            }

            float devLeft, devTop, devRight, devBottom;
            if (isPureTranslate)
            {
                devLeft = x + bounds.Left + matrix.TransX;
                devTop = baselineY + bounds.Top + matrix.TransY;
                devRight = x + bounds.Right + matrix.TransX;
                devBottom = baselineY + bounds.Bottom + matrix.TransY;
            }
            else
            {
                var devBounds = matrix.MapRect(new SKRect(x + bounds.Left, baselineY + bounds.Top, x + bounds.Right, baselineY + bounds.Bottom));
                devLeft = devBounds.Left;
                devTop = devBounds.Top;
                devRight = devBounds.Right;
                devBottom = devBounds.Bottom;
            }

            return DrawMaskAndBlend(
                canvas,
                dstPixmap,
                fg,
                isDarkFg,
                textContrast,
                skFont.Edging == SKFontEdging.Antialias,
                isPureTranslate,
                devLeft,
                devTop,
                devRight,
                devBottom,
                matrix,
                blob: null,
                text,
                x,
                baselineY,
                skFont);
        }
    }

    private static bool CanApply(
        SKCanvas canvas,
        SKSurface? surface,
        SKFont skFont,
        SKPaint paint,
        out SKPixmap dstPixmap,
        out SKColor fg,
        out bool isDarkFg,
        out bool isPureTranslate,
        out SKMatrix matrix)
    {
        dstPixmap = default!;
        fg = default;
        isDarkFg = false;
        isPureTranslate = false;
        matrix = default;

        if (surface is null
            || skFont.Edging is not (SKFontEdging.SubpixelAntialias or SKFontEdging.Antialias)
            || paint.Shader is not null
            || paint.ColorFilter is not null
            || paint.ImageFilter is not null
            || paint.BlendMode != SKBlendMode.SrcOver
            || canvas.IsClipEmpty
            || !canvas.IsClipRect)
        {
            return false;
        }

        fg = paint.Color;
        if (fg.Alpha == 0)
        {
            return false;
        }

        var m = canvas.TotalMatrix;
        isPureTranslate = m.ScaleX == 1f && m.ScaleY == 1f && m.SkewX == 0f && m.SkewY == 0f;
        bool is90CwRotate = !isPureTranslate && m.ScaleX == 0f && m.ScaleY == 0f && MathF.Abs(m.SkewX + 1f) < 1e-4f && MathF.Abs(m.SkewY - 1f) < 1e-4f;
        if ((!isPureTranslate && !is90CwRotate) || m.Persp0 != 0f || m.Persp1 != 0f || m.Persp2 != 1f)
        {
            return false;
        }

        float luma = (0.299f * fg.Red + 0.587f * fg.Green + 0.114f * fg.Blue) / 255f;
        isDarkFg = luma < 0.30f;
        matrix = m;

        var pix = surface.PeekPixels();
        if (pix is null
            || pix.GetPixels() == IntPtr.Zero
            || pix.ColorType is not (SKColorType.Bgra8888 or SKColorType.Rgba8888))
        {
            pix?.Dispose();
            return false;
        }

        dstPixmap = pix;
        return true;
    }

    private static unsafe bool DrawMaskAndBlend(
        SKCanvas canvas,
        SKPixmap dstPixmap,
        SKColor fg,
        bool isDarkFg,
        int textContrast,
        bool isGrayscale,
        bool isPureTranslate,
        float devLeft,
        float devTop,
        float devRight,
        float devBottom,
        SKMatrix matrix,
        SKTextBlob? blob,
        string? text,
        float textX,
        float textBaselineY,
        SKFont? textFont)
    {
        var clip = canvas.DeviceClipBounds;
        int rx0 = Math.Max(Math.Max(0, clip.Left), (int)MathF.Floor(devLeft) - 2);
        int ry0 = Math.Max(Math.Max(0, clip.Top), (int)MathF.Floor(devTop) - 1);
        int rx1 = Math.Min(Math.Min(dstPixmap.Width, clip.Right), (int)MathF.Ceiling(devRight) + 2);
        int ry1 = Math.Min(Math.Min(dstPixmap.Height, clip.Bottom), (int)MathF.Ceiling(devBottom) + 1);

        int rw = rx1 - rx0;
        int rh = ry1 - ry0;
        if (rw <= 0 || rh <= 0)
        {
            return true;
        }

        if (rw > MaxScratchWidth || rh > MaxScratchHeight)
        {
            return false;
        }

        if (!EnsureScratch(rw, rh, out var scratchBitmap, out var scratchSurface))
        {
            return false;
        }

        byte* dstBase = (byte*)dstPixmap.GetPixels();
        int dstStride = dstPixmap.RowBytes;
        byte* maskBase = (byte*)scratchBitmap.GetPixels();
        int maskStride = scratchBitmap.RowBytes;

        // Clear only the tight bounding region of the scratch mask using SIMD Span.Fill:
        // Black-on-White for dark foregrounds (halo-free DirectWrite dark rasterizer),
        // White-on-Black for light foregrounds.
        uint clearPixel = isDarkFg ? 0xFFFFFFFFu : 0xFF000000u;
        for (int y = 0; y < rh; y++)
        {
            new Span<uint>(maskBase + y * maskStride, rw).Fill(clearPixel);
        }

        var scratchCanvas = scratchSurface.Canvas;
        var maskPaint = isDarkFg
            ? (t_blackMaskPaint ??= new SKPaint { Color = SKColors.Black, IsAntialias = true })
            : (t_whiteMaskPaint ??= new SKPaint { Color = SKColors.White, IsAntialias = true });
        if (isPureTranslate)
        {
            float ox = matrix.TransX - rx0;
            float oy = matrix.TransY - ry0;
            if (blob is not null)
            {
                scratchCanvas.DrawText(blob, ox, oy, maskPaint);
            }
            else
            {
                scratchCanvas.DrawText(text!, textX + ox, textBaselineY + oy, SKTextAlign.Left, textFont!, maskPaint);
            }
        }
        else
        {
            scratchCanvas.Save();
            scratchCanvas.SetMatrix(SKMatrix.CreateTranslation(-rx0, -ry0).PreConcat(matrix));
            if (blob is not null)
            {
                scratchCanvas.DrawText(blob, 0f, 0f, maskPaint);
            }
            else
            {
                scratchCanvas.DrawText(text!, textX, textBaselineY, SKTextAlign.Left, textFont!, maskPaint);
            }
            scratchCanvas.Restore();
        }

        int clampedContrast = Math.Clamp(textContrast, 0, 12);
        byte[] lut = isDarkFg ? s_darkGammaLuts[clampedContrast] : s_lightGammaLuts[clampedContrast];
        bool isBgra = dstPixmap.ColorType == SKColorType.Bgra8888;
        int fgA = fg.Alpha;
        int fgC0 = isBgra ? fg.Blue : fg.Red;
        int fgC1 = fg.Green;
        int fgC2 = isBgra ? fg.Red : fg.Blue;
        uint skipRgb = isDarkFg ? 0x00FFFFFFu : 0x00000000u;
        int invertMask = isDarkFg ? 255 : 0;

        if (fgA == 255 && isGrayscale)
        {
            for (int y = 0; y < rh; y++)
            {
                byte* mRow = maskBase + y * maskStride;
                byte* dRow = dstBase + (ry0 + y) * dstStride + rx0 * 4;
                for (int x = 0; x < rw; x++)
                {
                    uint mPx = *(uint*)(mRow + x * 4);
                    if ((mPx & 0x00FFFFFFu) == skipRgb)
                    {
                        continue;
                    }

                    int gCov = ((int)((mPx >> 8) & 0xFFu)) ^ invertMask;
                    int a = lut[gCov];
                    byte* dp = dRow + x * 4;
                    if (dp[3] == 255)
                    {
                        int d0 = dp[0];
                        int d1 = dp[1];
                        int d2 = dp[2];
                        int t0 = a * (fgC0 - d0);
                        int t1 = a * (fgC1 - d1);
                        int t2 = a * (fgC2 - d2);
                        dp[0] = (byte)(d0 + ((t0 + (t0 >= 0 ? 127 : -127)) / 255));
                        dp[1] = (byte)(d1 + ((t1 + (t1 >= 0 ? 127 : -127)) / 255));
                        dp[2] = (byte)(d2 + ((t2 + (t2 >= 0 ? 127 : -127)) / 255));
                    }
                    else
                    {
                        dp[0] = (byte)(((fgC0 * a) + dp[0] * (255 - a) + 127) / 255);
                        dp[1] = (byte)(((fgC1 * a) + dp[1] * (255 - a) + 127) / 255);
                        dp[2] = (byte)(((fgC2 * a) + dp[2] * (255 - a) + 127) / 255);
                        dp[3] = (byte)(dp[3] + ((a * (255 - dp[3]) + 127) / 255));
                    }
                }
            }
        }
        else if (fgA == 255)
        {
            for (int y = 0; y < rh; y++)
            {
                byte* mRow = maskBase + y * maskStride;
                byte* dRow = dstBase + (ry0 + y) * dstStride + rx0 * 4;
                for (int x = 0; x < rw; x++)
                {
                    uint mPx = *(uint*)(mRow + x * 4);
                    if ((mPx & 0x00FFFFFFu) == skipRgb)
                    {
                        continue;
                    }

                    byte* dp = dRow + x * 4;
                    int a0 = lut[(int)(isBgra ? (mPx & 0xFFu) : ((mPx >> 16) & 0xFFu)) ^ invertMask];
                    int a1 = lut[(int)((mPx >> 8) & 0xFFu) ^ invertMask];
                    int a2 = lut[(int)(isBgra ? ((mPx >> 16) & 0xFFu) : (mPx & 0xFFu)) ^ invertMask];

                    if (dp[3] == 255)
                    {
                        int d0 = dp[0];
                        int d1 = dp[1];
                        int d2 = dp[2];
                        int t0 = a0 * (fgC0 - d0);
                        int t1 = a1 * (fgC1 - d1);
                        int t2 = a2 * (fgC2 - d2);
                        dp[0] = (byte)(d0 + ((t0 + (t0 >= 0 ? 127 : -127)) / 255));
                        dp[1] = (byte)(d1 + ((t1 + (t1 >= 0 ? 127 : -127)) / 255));
                        dp[2] = (byte)(d2 + ((t2 + (t2 >= 0 ? 127 : -127)) / 255));
                    }
                    else
                    {
                        int aMax = Math.Max(a0, Math.Max(a1, a2));
                        dp[0] = (byte)(((fgC0 * a0) + dp[0] * (255 - a0) + 127) / 255);
                        dp[1] = (byte)(((fgC1 * a1) + dp[1] * (255 - a1) + 127) / 255);
                        dp[2] = (byte)(((fgC2 * a2) + dp[2] * (255 - a2) + 127) / 255);
                        dp[3] = (byte)(dp[3] + ((aMax * (255 - dp[3]) + 127) / 255));
                    }
                }
            }
        }
        else
        {
            for (int y = 0; y < rh; y++)
            {
                byte* mRow = maskBase + y * maskStride;
                byte* dRow = dstBase + (ry0 + y) * dstStride + rx0 * 4;
                for (int x = 0; x < rw; x++)
                {
                    uint mPx = *(uint*)(mRow + x * 4);
                    if ((mPx & 0x00FFFFFFu) == skipRgb)
                    {
                        continue;
                    }

                    byte* dp = dRow + x * 4;
                    int a0 = (lut[(int)(isBgra ? (mPx & 0xFFu) : ((mPx >> 16) & 0xFFu)) ^ invertMask] * fgA + 127) / 255;
                    int a1 = (lut[(int)((mPx >> 8) & 0xFFu) ^ invertMask] * fgA + 127) / 255;
                    int a2 = (lut[(int)(isBgra ? ((mPx >> 16) & 0xFFu) : (mPx & 0xFFu)) ^ invertMask] * fgA + 127) / 255;

                    if (dp[3] == 255)
                    {
                        int d0 = dp[0];
                        int d1 = dp[1];
                        int d2 = dp[2];
                        int t0 = a0 * (fgC0 - d0);
                        int t1 = a1 * (fgC1 - d1);
                        int t2 = a2 * (fgC2 - d2);
                        dp[0] = (byte)(d0 + ((t0 + (t0 >= 0 ? 127 : -127)) / 255));
                        dp[1] = (byte)(d1 + ((t1 + (t1 >= 0 ? 127 : -127)) / 255));
                        dp[2] = (byte)(d2 + ((t2 + (t2 >= 0 ? 127 : -127)) / 255));
                    }
                    else
                    {
                        int aMax = Math.Max(a0, Math.Max(a1, a2));
                        dp[0] = (byte)(((fgC0 * a0) + dp[0] * (255 - a0) + 127) / 255);
                        dp[1] = (byte)(((fgC1 * a1) + dp[1] * (255 - a1) + 127) / 255);
                        dp[2] = (byte)(((fgC2 * a2) + dp[2] * (255 - a2) + 127) / 255);
                        dp[3] = (byte)(dp[3] + ((aMax * (255 - dp[3]) + 127) / 255));
                    }
                }
            }
        }

        return true;
    }

    private static bool EnsureScratch(int neededWidth, int neededHeight, out SKBitmap bitmap, out SKSurface surface)
    {
        if (t_scratchBitmap is not null
            && t_scratchSurface is not null
            && t_scratchBitmap.Width >= neededWidth
            && t_scratchBitmap.Height >= neededHeight)
        {
            bitmap = t_scratchBitmap;
            surface = t_scratchSurface;
            return true;
        }

        int prevW = t_scratchBitmap?.Width ?? DefaultScratchWidth;
        int prevH = t_scratchBitmap?.Height ?? DefaultScratchHeight;
        t_scratchSurface?.Dispose();
        t_scratchSurface = null;
        t_scratchBitmap?.Dispose();
        t_scratchBitmap = null;

        int allocW = Math.Min(MaxScratchWidth, Math.Max(prevW, neededWidth));
        int allocH = Math.Min(MaxScratchHeight, Math.Max(prevH, neededHeight));
        var info = new SKImageInfo(allocW, allocH, SKColorType.Bgra8888, SKAlphaType.Premul);
        var bmp = new SKBitmap(info);
        var props = new SKSurfaceProperties(SKPixelGeometry.RgbHorizontal);
        var surf = SKSurface.Create(info, bmp.GetPixels(), bmp.RowBytes, props);
        if (surf is null)
        {
            bmp.Dispose();
            bitmap = null!;
            surface = null!;
            return false;
        }

        t_scratchBitmap = bmp;
        t_scratchSurface = surf;
        bitmap = bmp;
        surface = surf;
        return true;
    }
}
