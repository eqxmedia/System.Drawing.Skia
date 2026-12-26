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
    private static readonly byte[][] s_darkGammaLutsInverted = BuildInvertedDarkGammaLuts();

#pragma warning disable IDE1006 // [ThreadStatic] fields use t_ prefix per dotnet/runtime coding style
    [ThreadStatic]
    private static SKBitmap? t_scratchBitmap;

    [ThreadStatic]
    private static SKSurface? t_scratchSurface;

    [ThreadStatic]
    private static int t_scratchWidth;

    [ThreadStatic]
    private static int t_scratchHeight;

    [ThreadStatic]
    private static int t_scratchRowBytes;

    [ThreadStatic]
    private static SKPaint? t_whiteMaskPaint;

    [ThreadStatic]
    private static SKPaint? t_blackMaskPaint;
#pragma warning restore IDE1006

    private readonly record struct SurfaceTarget(
        SKBitmap? DstBitmap,
        SKPixmap? DstPixmap,
        int Width,
        int Height,
        int RowBytes,
        SKColorType ColorType);

    private readonly struct BlendTarget
    {
        public BlendTarget(
            SurfaceTarget surface,
            SKColor foreground,
            bool isDarkForeground,
            bool isPureTranslate,
            SKMatrix matrix)
        {
            Surface = surface;
            Foreground = foreground;
            IsDarkForeground = isDarkForeground;
            IsPureTranslate = isPureTranslate;
            Matrix = matrix;
        }

        public SurfaceTarget Surface { get; }
        public SKPixmap? DstPixmap => Surface.DstPixmap;
        public int DstWidth => Surface.Width;
        public int DstHeight => Surface.Height;
        public int DstRowBytes => Surface.RowBytes;
        public SKColorType DstColorType => Surface.ColorType;
        public SKColor Foreground { get; }
        public bool IsDarkForeground { get; }
        public bool IsPureTranslate { get; }
        public SKMatrix Matrix { get; }

        public ReadOnlySpan<byte> GetDestinationPixelSpan()
            => Surface.DstBitmap is not null ? Surface.DstBitmap.GetPixelSpan() : Surface.DstPixmap!.GetPixelSpan();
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
        public BlendConfig(SKColor fg, bool isBgra, bool isDarkFg, byte[] effectiveLut)
        {
            EffectiveLut = effectiveLut;
            IsBgra = isBgra;
            FgA = fg.Alpha;
            FgC0 = isBgra ? fg.Blue : fg.Red;
            FgC1 = fg.Green;
            FgC2 = isBgra ? fg.Red : fg.Blue;
            SkipRgb = isDarkFg ? 0x00FFFFFFu : 0x00000000u;
        }

        public byte[] EffectiveLut { get; }
        public bool IsBgra { get; }
        public int FgA { get; }
        public int FgC0 { get; }
        public int FgC1 { get; }
        public int FgC2 { get; }
        public uint SkipRgb { get; }
    }

    private static byte[][] BuildLightGammaLuts()
    {
        byte[][] luts = new byte[13][];
        for (int contrast = 0; contrast <= 12; contrast++)
        {
            float gamma = Math.Clamp(2.2f - contrast * 0.1f, 1.0f, 2.4f);
            luts[contrast] = BuildGammaLut(gamma);
        }

        return luts;
    }

    private static byte[][] BuildInvertedDarkGammaLuts()
    {
        byte[][] luts = new byte[13][];
        for (int contrast = 0; contrast <= 12; contrast++)
        {
            float gamma = Math.Clamp(1.0f - contrast * 0.05f, 0.5f, 1.0f);
            byte[] forward = BuildGammaLut(gamma);
            byte[] inverted = new byte[256];
            for (int i = 0; i < 256; i++)
            {
                inverted[i] = forward[i ^ 255];
            }

            luts[contrast] = inverted;
        }

        return luts;
    }

    private static byte[] BuildGammaLut(float gamma)
    {
        byte[] lut = new byte[256];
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
        int textContrast = 4)
        => TryDrawBlob(
            canvas,
            blob,
            SKPoint.Empty,
            precomputedBounds: null,
            skFont,
            paint,
            new TextDrawFastContext
            {
                Surface = surface,
                TextContrast = textContrast,
            });

    public static bool TryDrawBlob(
        SKCanvas canvas,
        SKTextBlob blob,
        SKPoint blobOrigin,
        SKRect? precomputedBounds,
        SKFont skFont,
        SKPaint paint,
        in TextDrawFastContext fastCtx)
    {
        if (!CanApply(canvas, skFont, paint, in fastCtx, out BlendTarget target, out bool isGrayscale))
        {
            return false;
        }

        using (target.DstPixmap)
        {
            SKRect rawBounds = precomputedBounds ?? blob.Bounds;
            if (rawBounds.IsEmpty)
            {
                return true;
            }

            var localBounds = new SKRect(
                blobOrigin.X + rawBounds.Left,
                blobOrigin.Y + rawBounds.Top,
                blobOrigin.X + rawBounds.Right,
                blobOrigin.Y + rawBounds.Bottom);
            SKRect devBounds = ComputeDeviceBounds(localBounds, in target);
            var source = new MaskRenderSource(blob, text: null, blobOrigin, textFont: null);
            return DrawMaskAndBlend(canvas, in target, devBounds, fastCtx.TextContrast, isGrayscale, fastCtx.IsKnownUnclipped, in source);
        }
    }

    public static bool TryDrawText(
        SKCanvas canvas,
        SKSurface? surface,
        string text,
        SKPoint origin,
        SKFont skFont,
        SKPaint paint,
        int textContrast = 4)
        => TryDrawText(
            canvas,
            text,
            origin,
            skFont,
            paint,
            new TextDrawFastContext
            {
                Surface = surface,
                TextContrast = textContrast,
            });

    public static bool TryDrawText(
        SKCanvas canvas,
        string text,
        SKPoint origin,
        SKFont skFont,
        SKPaint paint,
        in TextDrawFastContext fastCtx)
    {
        if (!CanApply(canvas, skFont, paint, in fastCtx, out BlendTarget target, out bool isGrayscale))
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
            return DrawMaskAndBlend(canvas, in target, devBounds, fastCtx.TextContrast, isGrayscale, fastCtx.IsKnownUnclipped, in source);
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
        SKFont skFont,
        SKPaint paint,
        in TextDrawFastContext fastCtx,
        out BlendTarget target,
        out bool isGrayscale)
    {
        target = default;
        isGrayscale = false;

        if (fastCtx.Surface is not { } surface)
        {
            return false;
        }

        SKFontEdging edging = fastCtx.HasResolvedEdging ? fastCtx.ResolvedEdging : skFont.Edging;
        if (edging is not (SKFontEdging.SubpixelAntialias or SKFontEdging.Antialias))
        {
            return false;
        }

        isGrayscale = edging == SKFontEdging.Antialias;
        if (!TryResolveForegroundColor(paint, in fastCtx, out SKColor fg))
        {
            return false;
        }

        if (!fastCtx.IsKnownUnclipped && (canvas.IsClipEmpty || !canvas.IsClipRect))
        {
            return false;
        }

        SKMatrix m = fastCtx.HasCanvasMatrix ? fastCtx.CanvasMatrix : canvas.TotalMatrix;
        if (!IsSupportedMatrix(m, out bool isPureTranslate)
            || !TryResolveSurfaceTarget(surface, in fastCtx, out SurfaceTarget surfaceTarget))
        {
            return false;
        }

        float luma = (0.299f * fg.Red + 0.587f * fg.Green + 0.114f * fg.Blue) / 255f;
        target = new BlendTarget(surfaceTarget, fg, isDarkForeground: luma < 0.30f, isPureTranslate, m);
        return true;
    }

    private static bool TryResolveForegroundColor(SKPaint paint, in TextDrawFastContext fastCtx, out SKColor fg)
    {
        if (fastCtx.IsKnownSolidSrcOver)
        {
            fg = fastCtx.KnownSolidColor;
            return fg.Alpha != 0;
        }

        if ((!fastCtx.PaintHasNoEffects && HasPaintEffects(paint, fastCtx.EffectWrappersAreUnshared))
            || paint.BlendMode != SKBlendMode.SrcOver)
        {
            fg = default;
            return false;
        }

        fg = paint.Color;
        return fg.Alpha != 0;
    }

    private static bool TryResolveSurfaceTarget(SKSurface surface, in TextDrawFastContext fastCtx, out SurfaceTarget surfaceTarget)
    {
        if (fastCtx.HasTargetBitmapInfo && fastCtx.TargetBitmap is not null)
        {
            surfaceTarget = new SurfaceTarget(
                fastCtx.TargetBitmap,
                DstPixmap: null,
                fastCtx.TargetWidth,
                fastCtx.TargetHeight,
                fastCtx.TargetRowBytes,
                fastCtx.TargetColorType);
            return true;
        }

        if (fastCtx.TargetBitmap is { } targetBitmap)
        {
            SKColorType bmpColorType = targetBitmap.ColorType;
            if (bmpColorType is not (SKColorType.Bgra8888 or SKColorType.Rgba8888)
                || targetBitmap.GetPixels() == IntPtr.Zero)
            {
                surfaceTarget = default;
                return false;
            }

            surfaceTarget = new SurfaceTarget(
                targetBitmap,
                DstPixmap: null,
                targetBitmap.Width,
                targetBitmap.Height,
                targetBitmap.RowBytes,
                bmpColorType);
            return true;
        }

        SKPixmap? pix = surface.PeekPixels();
        if (pix is null
            || pix.GetPixels() == IntPtr.Zero
            || pix.ColorType is not (SKColorType.Bgra8888 or SKColorType.Rgba8888))
        {
            pix?.Dispose();
            surfaceTarget = default;
            return false;
        }

        surfaceTarget = new SurfaceTarget(
            DstBitmap: null,
            pix,
            pix.Width,
            pix.Height,
            pix.RowBytes,
            pix.ColorType);
        return true;
    }

    /// <summary>
    /// Each SkiaSharp effect getter returns either an existing live wrapper or a freshly allocated owned one.
    /// When the caller guarantees no other live wrapper exists for these native objects, the fresh wrappers are
    /// disposed immediately instead of being left for the finalizer.
    /// </summary>
    private static bool HasPaintEffects(SKPaint paint, bool effectWrappersAreUnshared)
    {
        SKShader? shader = paint.Shader;
        SKColorFilter? colorFilter = paint.ColorFilter;
        SKImageFilter? imageFilter = paint.ImageFilter;
        bool hasEffects = shader is not null || colorFilter is not null || imageFilter is not null;
        if (effectWrappersAreUnshared)
        {
            shader?.Dispose();
            colorFilter?.Dispose();
            imageFilter?.Dispose();
        }

        return hasEffects;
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
        bool isKnownUnclipped,
        in MaskRenderSource source)
    {
        if (!TryComputeClippedRect(canvas, target.DstWidth, target.DstHeight, devBounds, isKnownUnclipped, out BlendRect rect))
        {
            return true;
        }

        if (rect.Width > MaxScratchWidth || rect.Height > MaxScratchHeight)
        {
            return false;
        }

        if (!EnsureScratch(rect.Width, rect.Height, out SKBitmap scratchBitmap, out SKSurface scratchSurface, out int maskStride))
        {
            return false;
        }

        RenderScratchMask(scratchBitmap, scratchSurface, maskStride, in target, in rect, in source);

        int clampedContrast = Math.Clamp(textContrast, 0, 12);
        byte[] effectiveLut = target.IsDarkForeground ? s_darkGammaLutsInverted[clampedContrast] : s_lightGammaLuts[clampedContrast];
        bool isBgra = target.DstColorType == SKColorType.Bgra8888;
        var cfg = new BlendConfig(target.Foreground, isBgra, target.IsDarkForeground, effectiveLut);

        ReadOnlySpan<byte> maskBytes = scratchBitmap.GetPixelSpan();
        Span<byte> dstBytes = GetMutableSpan(target.GetDestinationPixelSpan());
        int dstStride = target.DstRowBytes;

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

    private static bool TryComputeClippedRect(
        SKCanvas canvas,
        int dstWidth,
        int dstHeight,
        SKRect devBounds,
        bool isKnownUnclipped,
        out BlendRect rect)
    {
        int clipLeft;
        int clipTop;
        int clipRight;
        int clipBottom;
        if (isKnownUnclipped)
        {
            clipLeft = 0;
            clipTop = 0;
            clipRight = dstWidth;
            clipBottom = dstHeight;
        }
        else
        {
            SKRectI clip = canvas.DeviceClipBounds;
            clipLeft = Math.Max(0, clip.Left);
            clipTop = Math.Max(0, clip.Top);
            clipRight = Math.Min(dstWidth, clip.Right);
            clipBottom = Math.Min(dstHeight, clip.Bottom);
        }

        int rx0 = Math.Max(clipLeft, (int)MathF.Floor(devBounds.Left) - 2);
        int ry0 = Math.Max(clipTop, (int)MathF.Floor(devBounds.Top) - 1);
        int rx1 = Math.Min(clipRight, (int)MathF.Ceiling(devBounds.Right) + 2);
        int ry1 = Math.Min(clipBottom, (int)MathF.Ceiling(devBounds.Bottom) + 1);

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
        int maskStride,
        in BlendTarget target,
        in BlendRect rect,
        in MaskRenderSource source)
    {
        Span<byte> maskBytes = GetMutableSpan(scratchBitmap.GetPixelSpan());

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
            scratchCanvas.DrawText(source.Blob, source.Origin.X + offsetX, source.Origin.Y + offsetY, maskPaint);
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
        int rowBytes = rect.Width * 4;
        for (int y = 0; y < rect.Height; y++)
        {
            ReadOnlySpan<uint> maskRow = MemoryMarshal.Cast<byte, uint>(maskBytes.Slice(y * maskStride, rowBytes));
            Span<byte> dstRow = dstBytes.Slice((rect.Y0 + y) * dstStride + rect.X0 * 4, rowBytes);
            if (BitConverter.IsLittleEndian)
            {
                BlendGrayscaleRowU32(maskRow, MemoryMarshal.Cast<byte, uint>(dstRow), in cfg);
            }
            else
            {
                BlendGrayscaleRowBytes(maskRow, dstRow, in cfg);
            }
        }
    }

    private static void BlendGrayscaleRowU32(ReadOnlySpan<uint> maskRow, Span<uint> dstRow, in BlendConfig cfg)
    {
        byte[] lut = cfg.EffectiveLut;
        uint skipRgb = cfg.SkipRgb;
        for (int x = 0; x < maskRow.Length; x++)
        {
            uint mPx = maskRow[x];
            if ((mPx & 0x00FFFFFFu) != skipRgb)
            {
                int a = lut[(int)((mPx >> 8) & 0xFFu)];
                dstRow[x] = BlendPixelU32(dstRow[x], a, a, a, cfg.FgC0, cfg.FgC1, cfg.FgC2);
            }
        }
    }

    private static void BlendGrayscaleRowBytes(ReadOnlySpan<uint> maskRow, Span<byte> dstRow, in BlendConfig cfg)
    {
        byte[] lut = cfg.EffectiveLut;
        uint skipRgb = cfg.SkipRgb;
        for (int x = 0; x < maskRow.Length; x++)
        {
            uint mPx = maskRow[x];
            if ((mPx & 0x00FFFFFFu) != skipRgb)
            {
                int a = lut[(int)((mPx >> 8) & 0xFFu)];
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
        int rowBytes = rect.Width * 4;
        bool useFastU32 = BitConverter.IsLittleEndian && cfg.IsBgra;
        for (int y = 0; y < rect.Height; y++)
        {
            ReadOnlySpan<uint> maskRow = MemoryMarshal.Cast<byte, uint>(maskBytes.Slice(y * maskStride, rowBytes));
            Span<byte> dstRow = dstBytes.Slice((rect.Y0 + y) * dstStride + rect.X0 * 4, rowBytes);
            if (useFastU32)
            {
                BlendSubpixelBgraRowU32(maskRow, MemoryMarshal.Cast<byte, uint>(dstRow), in cfg);
            }
            else
            {
                BlendSubpixelRowBytes(maskRow, dstRow, in cfg);
            }
        }
    }

    private static void BlendSubpixelBgraRowU32(ReadOnlySpan<uint> maskRow, Span<uint> dstRow, in BlendConfig cfg)
    {
        byte[] lut = cfg.EffectiveLut;
        uint skipRgb = cfg.SkipRgb;
        for (int x = 0; x < maskRow.Length; x++)
        {
            uint mPx = maskRow[x];
            if ((mPx & 0x00FFFFFFu) != skipRgb)
            {
                int a0 = lut[(int)(mPx & 0xFFu)];
                int a1 = lut[(int)((mPx >> 8) & 0xFFu)];
                int a2 = lut[(int)((mPx >> 16) & 0xFFu)];
                dstRow[x] = BlendPixelU32(dstRow[x], a0, a1, a2, cfg.FgC0, cfg.FgC1, cfg.FgC2);
            }
        }
    }

    private static void BlendSubpixelRowBytes(ReadOnlySpan<uint> maskRow, Span<byte> dstRow, in BlendConfig cfg)
    {
        byte[] lut = cfg.EffectiveLut;
        uint skipRgb = cfg.SkipRgb;
        int c0Shift = cfg.IsBgra ? 0 : 16;
        int c2Shift = cfg.IsBgra ? 16 : 0;
        for (int x = 0; x < maskRow.Length; x++)
        {
            uint mPx = maskRow[x];
            if ((mPx & 0x00FFFFFFu) != skipRgb)
            {
                int a0 = lut[(int)((mPx >> c0Shift) & 0xFFu)];
                int a1 = lut[(int)((mPx >> 8) & 0xFFu)];
                int a2 = lut[(int)((mPx >> c2Shift) & 0xFFu)];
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
        byte[] lut = cfg.EffectiveLut;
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

                int a0 = Div255(lut[(int)(cfg.IsBgra ? (mPx & 0xFFu) : ((mPx >> 16) & 0xFFu))] * cfg.FgA + 127);
                int a1 = Div255(lut[(int)((mPx >> 8) & 0xFFu)] * cfg.FgA + 127);
                int a2 = Div255(lut[(int)(cfg.IsBgra ? ((mPx >> 16) & 0xFFu) : (mPx & 0xFFu))] * cfg.FgA + 127);
                BlendPixel(dstRow.Slice(x * 4, 4), a0, a1, a2, in cfg);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Div255(int v) => (v + 1 + (v >> 8)) >> 8;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint BlendPixelU32(uint dPx, int a0, int a1, int a2, int fgC0, int fgC1, int fgC2)
    {
        int d0 = (int)(dPx & 0xFFu);
        int d1 = (int)((dPx >> 8) & 0xFFu);
        int d2 = (int)((dPx >> 16) & 0xFFu);
        uint out0 = (uint)Div255(fgC0 * a0 + d0 * (255 - a0) + 127);
        uint out1 = (uint)Div255(fgC1 * a1 + d1 * (255 - a1) + 127);
        uint out2 = (uint)Div255(fgC2 * a2 + d2 * (255 - a2) + 127);
        if (dPx >= 0xFF000000u)
        {
            return 0xFF000000u | out0 | (out1 << 8) | (out2 << 16);
        }

        int d3 = (int)(dPx >> 24);
        int aMax = Math.Max(a0, Math.Max(a1, a2));
        uint out3 = (uint)(d3 + Div255(aMax * (255 - d3) + 127));
        return (out3 << 24) | out0 | (out1 << 8) | (out2 << 16);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void BlendPixel(Span<byte> dp, int a0, int a1, int a2, in BlendConfig cfg)
    {
        dp[0] = (byte)Div255((cfg.FgC0 * a0) + dp[0] * (255 - a0) + 127);
        dp[1] = (byte)Div255((cfg.FgC1 * a1) + dp[1] * (255 - a1) + 127);
        dp[2] = (byte)Div255((cfg.FgC2 * a2) + dp[2] * (255 - a2) + 127);
        if (dp[3] != 255)
        {
            int aMax = Math.Max(a0, Math.Max(a1, a2));
            dp[3] = (byte)(dp[3] + Div255(aMax * (255 - dp[3]) + 127));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Span<byte> GetMutableSpan(ReadOnlySpan<byte> span)
        => MemoryMarshal.CreateSpan(ref MemoryMarshal.GetReference(span), span.Length);

    private static bool EnsureScratch(int neededWidth, int neededHeight, out SKBitmap bitmap, out SKSurface surface, out int rowBytes)
    {
        if (t_scratchBitmap is not null
            && t_scratchSurface is not null
            && t_scratchWidth >= neededWidth
            && t_scratchHeight >= neededHeight)
        {
            bitmap = t_scratchBitmap;
            surface = t_scratchSurface;
            rowBytes = t_scratchRowBytes;
            return true;
        }

        int prevW = t_scratchBitmap is not null ? t_scratchWidth : DefaultScratchWidth;
        int prevH = t_scratchBitmap is not null ? t_scratchHeight : DefaultScratchHeight;
        t_scratchSurface?.Dispose();
        t_scratchSurface = null;
        t_scratchBitmap?.Dispose();
        t_scratchBitmap = null;

        int allocW = Math.Min(MaxScratchWidth, Math.Max(prevW, neededWidth));
        int allocH = Math.Min(MaxScratchHeight, Math.Max(prevH, neededHeight));
        var info = new SKImageInfo(allocW, allocH, SKColorType.Bgra8888, SKAlphaType.Premul);
        var bmp = new SKBitmap(info);
        int stride = bmp.RowBytes;
        var props = new SKSurfaceProperties(SKPixelGeometry.RgbHorizontal);
        var surf = SKSurface.Create(info, bmp.GetPixels(), stride, props);
        if (surf is null)
        {
            bmp.Dispose();
            bitmap = null!;
            surface = null!;
            rowBytes = 0;
            return false;
        }

        t_scratchBitmap = bmp;
        t_scratchSurface = surf;
        t_scratchWidth = allocW;
        t_scratchHeight = allocH;
        t_scratchRowBytes = stride;
        bitmap = bmp;
        surface = surf;
        rowBytes = stride;
        return true;
    }
}
