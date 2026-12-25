using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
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
    private const float FloatEpsilon = 1e-6f;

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

    private readonly struct BlendTarget
    {
        public BlendTarget(SKPixmap dstPixmap, SKColor foreground, bool isDarkForeground, bool isPureTranslate, SKMatrix matrix)
        {
            DstPixmap = dstPixmap;
            Foreground = foreground;
            IsDarkForeground = isDarkForeground;
            IsPureTranslate = isPureTranslate;
            Matrix = matrix;
        }

        public SKPixmap DstPixmap { get; }
        public SKColor Foreground { get; }
        public bool IsDarkForeground { get; }
        public bool IsPureTranslate { get; }
        public SKMatrix Matrix { get; }
    }

    private readonly struct MaskRenderSource
    {
        public MaskRenderSource(SKTextBlob? blob, string? text, SKPoint origin, SKFont? textFont)
        {
            Blob = blob;
            Text = text;
            Origin = origin;
            TextFont = textFont;
        }

        public SKTextBlob? Blob { get; }
        public string? Text { get; }
        public SKPoint Origin { get; }
        public SKFont? TextFont { get; }
    }

    private readonly struct BlendRect
    {
        public BlendRect(int x0, int y0, int width, int height)
        {
            X0 = x0;
            Y0 = y0;
            Width = width;
            Height = height;
        }

        public int X0 { get; }
        public int Y0 { get; }
        public int Width { get; }
        public int Height { get; }
    }

    private readonly struct BlendConfig
    {
        public BlendConfig(SKColor fg, bool isBgra, bool isDarkFg, byte[] lut)
        {
            Lut = lut;
            IsBgra = isBgra;
            FgA = fg.Alpha;
            FgC0 = isBgra ? fg.Blue : fg.Red;
            FgC1 = fg.Green;
            FgC2 = isBgra ? fg.Red : fg.Blue;
            SkipRgb = isDarkFg ? 0x00FFFFFFu : 0x00000000u;
            InvertMask = isDarkFg ? 255 : 0;
        }

        public byte[] Lut { get; }
        public bool IsBgra { get; }
        public int FgA { get; }
        public int FgC0 { get; }
        public int FgC1 { get; }
        public int FgC2 { get; }
        public uint SkipRgb { get; }
        public int InvertMask { get; }
    }

    private static byte[][] BuildLightGammaLuts()
    {
        var luts = new byte[13][];
        for (int contrast = 0; contrast <= 12; contrast++)
        {
            float gamma = Math.Clamp(2.2f - contrast * 0.1f, 1.0f, 2.4f);
            luts[contrast] = BuildGammaLut(gamma);
        }

        return luts;
    }

    private static byte[][] BuildDarkGammaLuts()
    {
        var luts = new byte[13][];
        for (int contrast = 0; contrast <= 12; contrast++)
        {
            float gamma = Math.Clamp(1.0f - contrast * 0.05f, 0.5f, 1.0f);
            luts[contrast] = BuildGammaLut(gamma);
        }

        return luts;
    }

    private static byte[] BuildGammaLut(float gamma)
    {
        var lut = new byte[256];
        lut[0] = 0;
        lut[255] = 255;
        for (int i = 1; i < 255; i++)
        {
            lut[i] = (byte)Math.Clamp((int)MathF.Round(MathF.Pow(i / 255f, gamma) * 255f), 0, 255);
        }

        return lut;
    }

    public static bool TryDrawBlob(
        SKCanvas canvas,
        SKSurface? surface,
        SKTextBlob blob,
        SKFont skFont,
        SKPaint paint,
        int textContrast)
    {
        if (!CanApply(canvas, surface, skFont, paint, out BlendTarget target))
        {
            return false;
        }

        using (target.DstPixmap)
        {
            var bounds = blob.Bounds;
            if (bounds.IsEmpty)
            {
                return true;
            }

            SKRect devBounds = ComputeDeviceBounds(bounds, in target);
            var source = new MaskRenderSource(blob, text: null, SKPoint.Empty, textFont: null);
            return DrawMaskAndBlend(canvas, in target, devBounds, textContrast, skFont.Edging == SKFontEdging.Antialias, in source);
        }
    }

    public static bool TryDrawText(
        SKCanvas canvas,
        SKSurface? surface,
        string text,
        SKPoint origin,
        SKFont skFont,
        SKPaint paint,
        int textContrast)
    {
        if (!CanApply(canvas, surface, skFont, paint, out BlendTarget target))
        {
            return false;
        }

        using (target.DstPixmap)
        {
            skFont.MeasureText(text, out var bounds);
            if (bounds.IsEmpty)
            {
                return true;
            }

            var localBounds = new SKRect(
                origin.X + bounds.Left,
                origin.Y + bounds.Top,
                origin.X + bounds.Right,
                origin.Y + bounds.Bottom);
            SKRect devBounds = ComputeDeviceBounds(localBounds, in target);
            var source = new MaskRenderSource(blob: null, text, origin, skFont);
            return DrawMaskAndBlend(canvas, in target, devBounds, textContrast, skFont.Edging == SKFontEdging.Antialias, in source);
        }
    }

    private static SKRect ComputeDeviceBounds(SKRect localBounds, in BlendTarget target)
    {
        if (target.IsPureTranslate)
        {
            return new SKRect(
                localBounds.Left + target.Matrix.TransX,
                localBounds.Top + target.Matrix.TransY,
                localBounds.Right + target.Matrix.TransX,
                localBounds.Bottom + target.Matrix.TransY);
        }

        return target.Matrix.MapRect(localBounds);
    }

    private static bool CanApply(
        SKCanvas canvas,
        SKSurface? surface,
        SKFont skFont,
        SKPaint paint,
        out BlendTarget target)
    {
        target = default;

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

        SKColor fg = paint.Color;
        if (fg.Alpha == 0)
        {
            return false;
        }

        SKMatrix m = canvas.TotalMatrix;
        if (!IsSupportedMatrix(m, out bool isPureTranslate))
        {
            return false;
        }

        SKPixmap? pix = surface.PeekPixels();
        if (pix is null
            || pix.GetPixels() == IntPtr.Zero
            || pix.ColorType is not (SKColorType.Bgra8888 or SKColorType.Rgba8888))
        {
            pix?.Dispose();
            return false;
        }

        float luma = (0.299f * fg.Red + 0.587f * fg.Green + 0.114f * fg.Blue) / 255f;
        target = new BlendTarget(pix, fg, luma < 0.30f, isPureTranslate, m);
        return true;
    }

    private static bool IsSupportedMatrix(SKMatrix m, out bool isPureTranslate)
    {
        isPureTranslate = MathF.Abs(m.ScaleX - 1f) < FloatEpsilon
            && MathF.Abs(m.ScaleY - 1f) < FloatEpsilon
            && MathF.Abs(m.SkewX) < FloatEpsilon
            && MathF.Abs(m.SkewY) < FloatEpsilon;

        bool is90CwRotate = !isPureTranslate
            && MathF.Abs(m.ScaleX) < FloatEpsilon
            && MathF.Abs(m.ScaleY) < FloatEpsilon
            && MathF.Abs(m.SkewX + 1f) < 1e-4f
            && MathF.Abs(m.SkewY - 1f) < 1e-4f;

        if (!isPureTranslate && !is90CwRotate)
        {
            return false;
        }

        return MathF.Abs(m.Persp0) < FloatEpsilon
            && MathF.Abs(m.Persp1) < FloatEpsilon
            && MathF.Abs(m.Persp2 - 1f) < FloatEpsilon;
    }

    private static bool DrawMaskAndBlend(
        SKCanvas canvas,
        in BlendTarget target,
        SKRect devBounds,
        int textContrast,
        bool isGrayscale,
        in MaskRenderSource source)
    {
        if (!TryComputeClippedRect(canvas, target.DstPixmap, devBounds, out BlendRect rect))
        {
            return true;
        }

        if (rect.Width > MaxScratchWidth || rect.Height > MaxScratchHeight)
        {
            return false;
        }

        if (!EnsureScratch(rect.Width, rect.Height, out SKBitmap scratchBitmap, out SKSurface scratchSurface))
        {
            return false;
        }

        RenderScratchMask(scratchBitmap, scratchSurface, in target, in rect, in source);

        int clampedContrast = Math.Clamp(textContrast, 0, 12);
        byte[] lut = target.IsDarkForeground ? s_darkGammaLuts[clampedContrast] : s_lightGammaLuts[clampedContrast];
        bool isBgra = target.DstPixmap.ColorType == SKColorType.Bgra8888;
        var cfg = new BlendConfig(target.Foreground, isBgra, target.IsDarkForeground, lut);

        ReadOnlySpan<byte> maskBytes = scratchBitmap.GetPixelSpan();
        int maskStride = scratchBitmap.RowBytes;
        Span<byte> dstBytes = GetMutableSpan(target.DstPixmap.GetPixelSpan());
        int dstStride = target.DstPixmap.RowBytes;

        if (cfg.FgA == 255 && isGrayscale)
        {
            BlendGrayscaleOpaque(maskBytes, maskStride, dstBytes, dstStride, in rect, in cfg);
        }
        else if (cfg.FgA == 255)
        {
            BlendSubpixelOpaque(maskBytes, maskStride, dstBytes, dstStride, in rect, in cfg);
        }
        else
        {
            BlendSubpixelAlpha(maskBytes, maskStride, dstBytes, dstStride, in rect, in cfg);
        }

        return true;
    }

    private static bool TryComputeClippedRect(SKCanvas canvas, SKPixmap dstPixmap, SKRect devBounds, out BlendRect rect)
    {
        var clip = canvas.DeviceClipBounds;
        int rx0 = Math.Max(Math.Max(0, clip.Left), (int)MathF.Floor(devBounds.Left) - 2);
        int ry0 = Math.Max(Math.Max(0, clip.Top), (int)MathF.Floor(devBounds.Top) - 1);
        int rx1 = Math.Min(Math.Min(dstPixmap.Width, clip.Right), (int)MathF.Ceiling(devBounds.Right) + 2);
        int ry1 = Math.Min(Math.Min(dstPixmap.Height, clip.Bottom), (int)MathF.Ceiling(devBounds.Bottom) + 1);

        int rw = rx1 - rx0;
        int rh = ry1 - ry0;
        if (rw <= 0 || rh <= 0)
        {
            rect = default;
            return false;
        }

        rect = new BlendRect(rx0, ry0, rw, rh);
        return true;
    }

    private static void RenderScratchMask(
        SKBitmap scratchBitmap,
        SKSurface scratchSurface,
        in BlendTarget target,
        in BlendRect rect,
        in MaskRenderSource source)
    {
        Span<byte> maskBytes = GetMutableSpan(scratchBitmap.GetPixelSpan());
        int maskStride = scratchBitmap.RowBytes;

        // Clear only the tight bounding region of the scratch mask using SIMD Span.Fill:
        // Black-on-White for dark foregrounds (halo-free DirectWrite dark rasterizer),
        // White-on-Black for light foregrounds.
        uint clearPixel = target.IsDarkForeground ? 0xFFFFFFFFu : 0xFF000000u;
        for (int y = 0; y < rect.Height; y++)
        {
            MemoryMarshal.Cast<byte, uint>(maskBytes.Slice(y * maskStride, rect.Width * 4)).Fill(clearPixel);
        }

        SKCanvas scratchCanvas = scratchSurface.Canvas;
        SKPaint maskPaint = target.IsDarkForeground
            ? (t_blackMaskPaint ??= new SKPaint { Color = SKColors.Black, IsAntialias = true })
            : (t_whiteMaskPaint ??= new SKPaint { Color = SKColors.White, IsAntialias = true });

        if (target.IsPureTranslate)
        {
            float ox = target.Matrix.TransX - rect.X0;
            float oy = target.Matrix.TransY - rect.Y0;
            DrawMaskContent(scratchCanvas, maskPaint, ox, oy, in source);
        }
        else
        {
            scratchCanvas.Save();
            scratchCanvas.SetMatrix(SKMatrix.CreateTranslation(-rect.X0, -rect.Y0).PreConcat(target.Matrix));
            DrawMaskContent(scratchCanvas, maskPaint, 0f, 0f, in source);
            scratchCanvas.Restore();
        }
    }

    private static void DrawMaskContent(SKCanvas scratchCanvas, SKPaint maskPaint, float offsetX, float offsetY, in MaskRenderSource source)
    {
        if (source.Blob is not null)
        {
            scratchCanvas.DrawText(source.Blob, offsetX, offsetY, maskPaint);
        }
        else
        {
            scratchCanvas.DrawText(
                source.Text!,
                source.Origin.X + offsetX,
                source.Origin.Y + offsetY,
                SKTextAlign.Left,
                source.TextFont!,
                maskPaint);
        }
    }

    private static void BlendGrayscaleOpaque(
        ReadOnlySpan<byte> maskBytes,
        int maskStride,
        Span<byte> dstBytes,
        int dstStride,
        in BlendRect rect,
        in BlendConfig cfg)
    {
        for (int y = 0; y < rect.Height; y++)
        {
            ReadOnlySpan<uint> maskRow = MemoryMarshal.Cast<byte, uint>(maskBytes.Slice(y * maskStride, rect.Width * 4));
            Span<byte> dstRow = dstBytes.Slice((rect.Y0 + y) * dstStride + rect.X0 * 4, rect.Width * 4);
            for (int x = 0; x < rect.Width; x++)
            {
                uint mPx = maskRow[x];
                if ((mPx & 0x00FFFFFFu) == cfg.SkipRgb)
                {
                    continue;
                }

                int gCov = ((int)((mPx >> 8) & 0xFFu)) ^ cfg.InvertMask;
                int a = cfg.Lut[gCov];
                BlendPixel(dstRow.Slice(x * 4, 4), a, a, a, in cfg);
            }
        }
    }

    private static void BlendSubpixelOpaque(
        ReadOnlySpan<byte> maskBytes,
        int maskStride,
        Span<byte> dstBytes,
        int dstStride,
        in BlendRect rect,
        in BlendConfig cfg)
    {
        for (int y = 0; y < rect.Height; y++)
        {
            ReadOnlySpan<uint> maskRow = MemoryMarshal.Cast<byte, uint>(maskBytes.Slice(y * maskStride, rect.Width * 4));
            Span<byte> dstRow = dstBytes.Slice((rect.Y0 + y) * dstStride + rect.X0 * 4, rect.Width * 4);
            for (int x = 0; x < rect.Width; x++)
            {
                uint mPx = maskRow[x];
                if ((mPx & 0x00FFFFFFu) == cfg.SkipRgb)
                {
                    continue;
                }

                int a0 = cfg.Lut[(int)(cfg.IsBgra ? (mPx & 0xFFu) : ((mPx >> 16) & 0xFFu)) ^ cfg.InvertMask];
                int a1 = cfg.Lut[(int)((mPx >> 8) & 0xFFu) ^ cfg.InvertMask];
                int a2 = cfg.Lut[(int)(cfg.IsBgra ? ((mPx >> 16) & 0xFFu) : (mPx & 0xFFu)) ^ cfg.InvertMask];
                BlendPixel(dstRow.Slice(x * 4, 4), a0, a1, a2, in cfg);
            }
        }
    }

    private static void BlendSubpixelAlpha(
        ReadOnlySpan<byte> maskBytes,
        int maskStride,
        Span<byte> dstBytes,
        int dstStride,
        in BlendRect rect,
        in BlendConfig cfg)
    {
        for (int y = 0; y < rect.Height; y++)
        {
            ReadOnlySpan<uint> maskRow = MemoryMarshal.Cast<byte, uint>(maskBytes.Slice(y * maskStride, rect.Width * 4));
            Span<byte> dstRow = dstBytes.Slice((rect.Y0 + y) * dstStride + rect.X0 * 4, rect.Width * 4);
            for (int x = 0; x < rect.Width; x++)
            {
                uint mPx = maskRow[x];
                if ((mPx & 0x00FFFFFFu) == cfg.SkipRgb)
                {
                    continue;
                }

                int a0 = (cfg.Lut[(int)(cfg.IsBgra ? (mPx & 0xFFu) : ((mPx >> 16) & 0xFFu)) ^ cfg.InvertMask] * cfg.FgA + 127) / 255;
                int a1 = (cfg.Lut[(int)((mPx >> 8) & 0xFFu) ^ cfg.InvertMask] * cfg.FgA + 127) / 255;
                int a2 = (cfg.Lut[(int)(cfg.IsBgra ? ((mPx >> 16) & 0xFFu) : (mPx & 0xFFu)) ^ cfg.InvertMask] * cfg.FgA + 127) / 255;
                BlendPixel(dstRow.Slice(x * 4, 4), a0, a1, a2, in cfg);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void BlendPixel(Span<byte> dp, int a0, int a1, int a2, in BlendConfig cfg)
    {
        if (dp[3] == 255)
        {
            int d0 = dp[0];
            int d1 = dp[1];
            int d2 = dp[2];
            int t0 = a0 * (cfg.FgC0 - d0);
            int t1 = a1 * (cfg.FgC1 - d1);
            int t2 = a2 * (cfg.FgC2 - d2);
            dp[0] = (byte)(d0 + ((t0 + (t0 >= 0 ? 127 : -127)) / 255));
            dp[1] = (byte)(d1 + ((t1 + (t1 >= 0 ? 127 : -127)) / 255));
            dp[2] = (byte)(d2 + ((t2 + (t2 >= 0 ? 127 : -127)) / 255));
        }
        else
        {
            int aMax = Math.Max(a0, Math.Max(a1, a2));
            dp[0] = (byte)(((cfg.FgC0 * a0) + dp[0] * (255 - a0) + 127) / 255);
            dp[1] = (byte)(((cfg.FgC1 * a1) + dp[1] * (255 - a1) + 127) / 255);
            dp[2] = (byte)(((cfg.FgC2 * a2) + dp[2] * (255 - a2) + 127) / 255);
            dp[3] = (byte)(dp[3] + ((aMax * (255 - dp[3]) + 127) / 255));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Span<byte> GetMutableSpan(ReadOnlySpan<byte> span)
        => MemoryMarshal.CreateSpan(ref MemoryMarshal.GetReference(span), span.Length);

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
