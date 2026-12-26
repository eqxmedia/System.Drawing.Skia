using System.Drawing.Text;
using SkiaSharp;

namespace System.Drawing.Internals;

internal static class TextLayoutEngine
{
    private const float GenericHorizontalInsetDivisor = 6f;
    private const float GenericVerticalPadDivisor = 8f;
    // GDI+ GenericDefault scales character advance widths by ~3% (1.03x) for wrapping and MeasureString
    // to compensate for grid-fitting, whereas GenericTypographic uses exact unscaled advances.
    private const float GenericDefaultWidthFactor = 1.03f;
    private const string Ellipsis = "...";
    private const string UnicodeEllipsis = "\u2026";

#pragma warning disable IDE1006 // [ThreadStatic] fields use t_ prefix per dotnet/runtime coding style
    [ThreadStatic]
    private static SKTextBlobBuilder? t_blobBuilder;
#pragma warning restore IDE1006

    internal readonly struct LayoutLine
    {
        public string Text { get; init; }
        public bool[]? HotkeyFlags { get; init; }
        public float MeasuredWidth { get; init; }
        public float DrawWidth { get; init; }
        public int SourceStart { get; init; }
        public int SourceEnd { get; init; }
        public byte[]? BidiLevels { get; init; }
        public int[]? CharSourceStarts { get; init; }
        public int[]? CharSourceEnds { get; init; }
        public bool IsEllipsisTrimmed { get; init; }
    }

    internal readonly struct LayoutResult
    {
        public List<LayoutLine> Lines { get; init; }
        public SizeF MeasuredSize { get; init; }
        public int CharactersFitted { get; init; }
        public int LinesFilled { get; init; }
        public float LineHeight { get; init; }
        public float HorizontalInset { get; init; }
        public float VerticalPad { get; init; }
        public bool IsVertical { get; init; }
        public bool IsRtl { get; init; }
        public bool HasPrimaryBound { get; init; }
        public bool HasSecondaryBound { get; init; }
        public bool UsedFullTextLayout { get; init; }
    }

    private readonly struct TabSpec
    {
        public TabSpec(float firstTabOffset, float[]? tabStops)
        {
            FirstTabOffset = firstTabOffset;
            TabStops = tabStops;
        }

        public float FirstTabOffset { get; }
        public float[]? TabStops { get; }
    }

    private readonly struct MeasureOptions
    {
        public MeasureOptions(bool measureTrailingSpaces, bool allowFallback, TabSpec tabs)
        {
            MeasureTrailingSpaces = measureTrailingSpaces;
            AllowFallback = allowFallback;
            Tabs = tabs;
        }

        public bool MeasureTrailingSpaces { get; }
        public bool AllowFallback { get; }
        public TabSpec Tabs { get; }
    }

    private readonly struct LayoutOptions
    {
        public SKFont SkFont { get; init; }
        public float LineHeight { get; init; }
        public StringTrimming Trimming { get; init; }
        public HotkeyPrefix HotkeyPrefix { get; init; }
        public bool IsVertical { get; init; }
        public bool IsRtl { get; init; }
        public bool NoWrap { get; init; }
        public bool LineLimit { get; init; }
        public bool DisplayFormatControl { get; init; }
        public StringDigitSubstitute DigitMethod { get; init; }
        public int DigitLanguage { get; init; }
        public float HorizontalInset { get; init; }
        public float VerticalPad { get; init; }
        public float WidthFactor { get; init; }
        public MeasureOptions Measure { get; init; }
    }

    private readonly struct WrapContext
    {
        public SKFont SkFont { get; init; }
        public float MaxLineWidth { get; init; }
        public float WidthFactor { get; init; }
        public bool HasPrimaryBound { get; init; }
        public bool NoWrap { get; init; }
        public StringTrimming Trimming { get; init; }
        public MeasureOptions Measure { get; init; }
        public int MaxLines { get; init; }
    }

    private readonly struct PreprocessedText
    {
        public PreprocessedText(string text, bool[]? hotkeyFlags, int[] sourceStarts, int[] sourceEnds, bool hasRemappedSources)
        {
            Text = text;
            HotkeyFlags = hotkeyFlags;
            SourceStarts = sourceStarts;
            SourceEnds = sourceEnds;
            HasRemappedSources = hasRemappedSources;
        }

        public string Text { get; }
        public bool[]? HotkeyFlags { get; }
        public int[] SourceStarts { get; }
        public int[] SourceEnds { get; }
        public bool HasRemappedSources { get; }

        public int GetSourceEnd(int index)
            => SourceEnds.Length > 0 ? SourceEnds[index] : index + 1;
    }

    private readonly struct Paragraph
    {
        public Paragraph(int start, int length, int sourceEndIncludingBreak)
        {
            Start = start;
            Length = length;
            SourceEndIncludingBreak = sourceEndIncludingBreak;
        }

        public int Start { get; }
        public int Length { get; }
        public int SourceEndIncludingBreak { get; }
    }

    public static LayoutResult Layout(
        ReadOnlySpan<char> text,
        Font font,
        SizeF layoutArea,
        StringFormat? format,
        float dpiY = SkiaExtensions.DefaultDpi,
        string? originalString = null)
    {
        LayoutOptions opts = CreateLayoutOptions(font, format, dpiY);
        float primaryArea = opts.IsVertical ? layoutArea.Height : layoutArea.Width;
        float secondaryArea = opts.IsVertical ? layoutArea.Width : layoutArea.Height;
        bool hasPrimaryBound = IsPositiveFinite(primaryArea);
        bool hasSecondaryBound = IsPositiveFinite(secondaryArea);

        if (text.IsEmpty)
        {
            return new LayoutResult
            {
                Lines = [],
                MeasuredSize = SizeF.Empty,
                CharactersFitted = 0,
                LinesFilled = 0,
                LineHeight = opts.LineHeight,
                HorizontalInset = opts.HorizontalInset,
                VerticalPad = opts.VerticalPad,
                IsVertical = opts.IsVertical,
                IsRtl = opts.IsRtl,
                HasPrimaryBound = hasPrimaryBound,
                HasSecondaryBound = hasSecondaryBound,
                UsedFullTextLayout = false,
            };
        }

        float maxLineWidth = hasPrimaryBound
            ? MathF.Max(0f, primaryArea - 2f * opts.HorizontalInset)
            : float.PositiveInfinity;

        PreprocessedText prep = PreprocessText(text, in opts, originalString);
        List<Paragraph> paragraphs = SplitParagraphs(prep, text.Length);
        int maxLines = ComputeMaxLines(hasSecondaryBound, secondaryArea, opts.LineHeight, opts.LineLimit);

        var wrapCtx = new WrapContext
        {
            SkFont = opts.SkFont,
            MaxLineWidth = maxLineWidth,
            WidthFactor = opts.WidthFactor,
            HasPrimaryBound = hasPrimaryBound,
            NoWrap = opts.NoWrap,
            Trimming = opts.Trimming,
            Measure = opts.Measure,
            MaxLines = maxLines,
        };

        var lines = new List<LayoutLine>(paragraphs.Count);
        bool truncatedVertically = WrapAllParagraphs(prep, paragraphs, in opts, in wrapCtx, lines);

        // Apply ellipsis on last line if truncated vertically and ellipsis trimming is active.
        if (truncatedVertically && lines.Count > 0 && hasPrimaryBound && IsEllipsisTrimming(opts.Trimming))
        {
            int lastIdx = lines.Count - 1;
            lines[lastIdx] = TrimLine(lines[lastIdx], in wrapCtx, forceEllipsis: true);
        }

        ReorderBidiLines(lines, in opts);

        var bounds = new LayoutBoundsInfo
        {
            PrimaryArea = primaryArea,
            SecondaryArea = secondaryArea,
            HasPrimaryBound = hasPrimaryBound,
            HasSecondaryBound = hasSecondaryBound,
            MaxLineWidth = maxLineWidth,
            TruncatedVertically = truncatedVertically,
        };

        return BuildLayoutResult(text, prep, lines, font, dpiY, in opts, in bounds);
    }

    private static LayoutOptions CreateLayoutOptions(Font font, StringFormat? format, float dpiY)
    {
        SKFont skFont = font.GetSKFont(dpiY);
        StringFormatFlags flags = format?.FormatFlags ?? 0;
        bool isTypographic = format?.IsGenericTypographic ?? false;
        var tabs = new TabSpec(format?.FirstTabOffsetInternal ?? 0f, format?.TabStopsInternal);
        var measure = new MeasureOptions(
            (flags & StringFormatFlags.MeasureTrailingSpaces) != 0,
            (flags & StringFormatFlags.NoFontFallback) == 0,
            tabs);

        return new LayoutOptions
        {
            SkFont = skFont,
            LineHeight = font.GetHeight(dpiY),
            Trimming = format?.Trimming ?? StringTrimming.Character,
            HotkeyPrefix = format?.HotkeyPrefix ?? HotkeyPrefix.None,
            IsVertical = (flags & StringFormatFlags.DirectionVertical) != 0,
            IsRtl = (flags & StringFormatFlags.DirectionRightToLeft) != 0,
            NoWrap = (flags & StringFormatFlags.NoWrap) != 0,
            LineLimit = (flags & StringFormatFlags.LineLimit) != 0,
            DisplayFormatControl = (flags & StringFormatFlags.DisplayFormatControl) != 0,
            DigitMethod = format?.DigitSubstitutionMethod ?? StringDigitSubstitute.User,
            DigitLanguage = format?.DigitSubstitutionLanguage ?? 0,
            HorizontalInset = isTypographic ? 0f : skFont.Size / GenericHorizontalInsetDivisor,
            VerticalPad = isTypographic ? 0f : skFont.Size / GenericVerticalPadDivisor,
            WidthFactor = isTypographic ? 1f : GenericDefaultWidthFactor,
            Measure = measure,
        };
    }

    private static bool IsPositiveFinite(float value)
        => value > 0f && !float.IsInfinity(value) && !float.IsNaN(value);

    private static int ComputeMaxLines(bool hasSecondaryBound, float secondaryArea, float lineHeight, bool lineLimit)
    {
        if (!hasSecondaryBound || lineHeight <= 0f)
        {
            return int.MaxValue;
        }

        // Without LineLimit, GDI+ only starts a partial last line when at least ~25% of
        // lineHeight remains inside secondaryArea (otherwise it trims the previous line).
        int maxLines = lineLimit
            ? (int)MathF.Floor((secondaryArea + 0.01f) / lineHeight)
            : Math.Max(1, (int)MathF.Floor((secondaryArea + lineHeight * 0.75f) / lineHeight));
        return Math.Max(0, maxLines);
    }

    private static bool WrapAllParagraphs(
        PreprocessedText prep,
        List<Paragraph> paragraphs,
        in LayoutOptions opts,
        in WrapContext wrapCtx,
        List<LayoutLine> lines)
    {
        for (int pIdx = 0; pIdx < paragraphs.Count; pIdx++)
        {
            if (lines.Count >= wrapCtx.MaxLines)
            {
                return true;
            }

            Paragraph para = paragraphs[pIdx];
            byte[]? paraBidiLevels = ResolveParagraphBidiIfNeeded(prep.Text, para, opts.IsVertical, opts.IsRtl);
            if (WrapParagraph(prep, para, paraBidiLevels, in wrapCtx, lines))
            {
                return true;
            }
        }

        return false;
    }

    private static byte[]? ResolveParagraphBidiIfNeeded(string text, Paragraph para, bool isVertical, bool isRtl)
    {
        if (para.Length == 0)
        {
            return null;
        }

        // UAX #9: Resolve paragraph-level embedding levels BEFORE line wrapping so
        // weak/neutral punctuation in the middle of a paragraph stays attached to surrounding LTR runs.
        ReadOnlySpan<char> paraSpan = text.AsSpan(para.Start, para.Length);
        bool paraNeedsBidi = isVertical
            ? ContainsRtlSpan(paraSpan)
            : (isRtl || ContainsRtlSpan(paraSpan));
        return paraNeedsBidi ? ResolveBidiParagraphLevels(paraSpan, isRtl && !isVertical) : null;
    }

    private static void ReorderBidiLines(List<LayoutLine> lines, in LayoutOptions opts)
    {
        // Apply UAX #9 L1/L2 visual reordering per line using the paragraph-resolved embedding levels.
        // In GDI+, DirectionVertical | DirectionRightToLeft reverses column order rather than Latin line characters.
        bool rtlBase = opts.IsRtl && !opts.IsVertical;
        for (int i = 0; i < lines.Count; i++)
        {
            LayoutLine line = lines[i];
            if (line.BidiLevels is null)
            {
                continue;
            }

            var (reorderedText, reorderedFlags, reorderedSrcStarts, reorderedSrcEnds) = ReorderBidiLineWithLevels(line, rtlBase);
            float drawW = MeasureLineWidth(opts.SkFont, reorderedText, reorderedFlags, opts.Measure);
            lines[i] = new LayoutLine
            {
                Text = reorderedText,
                HotkeyFlags = reorderedFlags,
                MeasuredWidth = drawW * opts.WidthFactor,
                DrawWidth = drawW,
                SourceStart = line.SourceStart,
                SourceEnd = line.SourceEnd,
                BidiLevels = null,
                CharSourceStarts = reorderedSrcStarts,
                CharSourceEnds = reorderedSrcEnds,
                IsEllipsisTrimmed = line.IsEllipsisTrimmed,
            };
        }
    }

    private readonly struct LayoutBoundsInfo
    {
        public float PrimaryArea { get; init; }
        public float SecondaryArea { get; init; }
        public bool HasPrimaryBound { get; init; }
        public bool HasSecondaryBound { get; init; }
        public float MaxLineWidth { get; init; }
        public bool TruncatedVertically { get; init; }
    }

    private static LayoutResult BuildLayoutResult(
        ReadOnlySpan<char> text,
        PreprocessedText prep,
        List<LayoutLine> lines,
        Font font,
        float dpiY,
        in LayoutOptions opts,
        in LayoutBoundsInfo bounds)
    {
        int linesFilled = lines.Count;
        int charactersFitted = ComputeCharactersFitted(lines, text.Length, bounds.TruncatedVertically, opts.NoWrap);
        float maxMeasuredPrimary = ComputeMaxMeasuredWidth(lines);

        float totalPrimary = linesFilled > 0 ? maxMeasuredPrimary + 2f * opts.HorizontalInset : 0f;
        if (bounds.HasPrimaryBound && totalPrimary > bounds.PrimaryArea)
        {
            totalPrimary = bounds.PrimaryArea;
        }

        bool usedFullTextLayout = DetermineUsedFullTextLayout(text, prep, lines, in opts, in bounds);
        float totalSecondary = ComputeTotalSecondary(linesFilled, usedFullTextLayout, font, dpiY, in opts, in bounds);
        SizeF measuredSize = opts.IsVertical
            ? new SizeF(totalSecondary, totalPrimary)
            : new SizeF(totalPrimary, totalSecondary);

        return new LayoutResult
        {
            Lines = lines,
            MeasuredSize = measuredSize,
            CharactersFitted = charactersFitted,
            LinesFilled = linesFilled,
            LineHeight = opts.LineHeight,
            HorizontalInset = opts.HorizontalInset,
            VerticalPad = opts.VerticalPad,
            IsVertical = opts.IsVertical,
            IsRtl = opts.IsRtl,
            HasPrimaryBound = bounds.HasPrimaryBound,
            HasSecondaryBound = bounds.HasSecondaryBound,
            UsedFullTextLayout = usedFullTextLayout,
        };
    }

    private static int ComputeCharactersFitted(List<LayoutLine> lines, int textLength, bool truncatedVertically, bool noWrap)
    {
        if (lines.Count == 0)
        {
            return 0;
        }

        if (truncatedVertically || (noWrap && lines.Count == 1 && lines[0].SourceEnd < textLength))
        {
            return lines[^1].SourceEnd;
        }

        return textLength;
    }

    private static float ComputeMaxMeasuredWidth(List<LayoutLine> lines)
    {
        float maxWidth = 0f;
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].MeasuredWidth > maxWidth)
            {
                maxWidth = lines[i].MeasuredWidth;
            }
        }

        return maxWidth;
    }

    private static bool DetermineUsedFullTextLayout(
        ReadOnlySpan<char> text,
        PreprocessedText prep,
        List<LayoutLine> lines,
        in LayoutOptions opts,
        in LayoutBoundsInfo bounds)
    {
        if (lines.Count > 1 || opts.IsRtl || bounds.TruncatedVertically || text.IndexOf('\t') >= 0)
        {
            return true;
        }

        if (opts.HotkeyPrefix != HotkeyPrefix.None && text.IndexOf('&') >= 0)
        {
            return true;
        }

        return bounds.HasPrimaryBound
            && lines.Count == 1
            && (lines[0].MeasuredWidth > bounds.MaxLineWidth
                || lines[0].Text.Length != prep.Text.Length
                || lines[0].IsEllipsisTrimmed);
    }

    private static float ComputeTotalSecondary(
        int linesFilled,
        bool usedFullTextLayout,
        Font font,
        float dpiY,
        in LayoutOptions opts,
        in LayoutBoundsInfo bounds)
    {
        float totalSecondary = 0f;
        if (linesFilled > 0)
        {
            float contentHeight;
            if (linesFilled == 1 && !usedFullTextLayout)
            {
                SKFontMetrics fontMetrics = font.GetSKFontMetrics(dpiY);
                contentHeight = -fontMetrics.Ascent + fontMetrics.Descent;
            }
            else
            {
                contentHeight = linesFilled * opts.LineHeight;
            }

            totalSecondary = contentHeight + opts.VerticalPad;
        }

        if (bounds.HasSecondaryBound && !opts.LineLimit && totalSecondary > bounds.SecondaryArea)
        {
            totalSecondary = bounds.SecondaryArea;
        }

        return totalSecondary;
    }

    private readonly struct DrawTarget
    {
        public readonly SKCanvas Canvas;
        public readonly SKPaint Paint;
        public readonly TextDrawFastContext FastContext;

        public DrawTarget(SKCanvas canvas, SKPaint paint, in TextDrawFastContext fastContext)
        {
            Canvas = canvas;
            Paint = paint;
            FastContext = fastContext;
        }
    }

    private readonly struct GridFitSpec
    {
        public GridFitSpec(
            SKFont gdiMetricsFont,
            SKFont linearMetricsFont,
            GridFitAdvanceMode advanceMode,
            float drawWidthFactor,
            float exactPixelSize)
        {
            GdiMetricsFont = gdiMetricsFont;
            LinearMetricsFont = linearMetricsFont;
            AdvanceMode = advanceMode;
            DrawWidthFactor = drawWidthFactor;
            ExactPixelSize = exactPixelSize;
        }

        public SKFont GdiMetricsFont { get; }
        public SKFont LinearMetricsFont { get; }
        public GridFitAdvanceMode AdvanceMode { get; }
        public float DrawWidthFactor { get; }
        public float ExactPixelSize { get; }
    }

    private readonly struct LineDrawContext
    {
        public DrawTarget Target { get; init; }
        public GridFitSpec GridFit { get; init; }
        public SKFont SkFont { get; init; }
        public SKFontMetrics Metrics { get; init; }
        public Font Font { get; init; }
        public bool UseGridFit { get; init; }
        public bool CacheableRenderFont { get; init; }
        public MeasureOptions Measure { get; init; }
        public bool ForceLinearAdvances { get; init; }
    }

    private readonly struct RenderFontState
    {
        public SKFont ExactSkFont { get; init; }
        public SKFont SkFont { get; init; }
        public SKFont GdiMetricsFont { get; init; }
        public SKFont LinearMetricsFont { get; init; }
        public SKFontMetrics Metrics { get; init; }
        public SKFontEdging TargetEdging { get; init; }
        public bool UseGridFit { get; init; }
        public GridFitAdvanceMode AdvanceMode { get; init; }
        public float IdealWidthFactor { get; init; }
        public float DrawWidthFactor { get; init; }
        public float PixelSize { get; init; }
        public float Ascent { get; init; }
        public float FastBaselineOffset { get; init; }
        public bool RestoreSkFontProps { get; init; }
        public SKFontEdging PreviousEdging { get; init; }
        public bool PreviousSubpixel { get; init; }
        public SKFontHinting PreviousHinting { get; init; }

        public void Restore()
        {
            if (RestoreSkFontProps)
            {
                SkFont.Edging = PreviousEdging;
                SkFont.Subpixel = PreviousSubpixel;
                SkFont.Hinting = PreviousHinting;
            }
        }
    }

    private readonly struct DrawLayoutSettings
    {
        public LayoutResult LayoutData { get; init; }
        public RenderFontState Fonts { get; init; }
        public Font Font { get; init; }
        public RectangleF LayoutRectangle { get; init; }
        public StringAlignment Alignment { get; init; }
        public StringAlignment LineAlignment { get; init; }
        public bool FitBlackBox { get; init; }
        public MeasureOptions Measure { get; init; }
        public float BlockSecondarySize { get; init; }
        public float BaselineOffset { get; init; }
    }

    private readonly struct RangeMeasureContext
    {
        public LayoutResult LayoutData { get; init; }
        public RenderFontState Fonts { get; init; }
        public RectangleF LayoutRectangle { get; init; }
        public StringAlignment Alignment { get; init; }
        public bool FitBlackBox { get; init; }
        public MeasureOptions Measure { get; init; }
        public float BlockStart { get; init; }
    }

    public static void Draw(
        SKCanvas canvas,
        ReadOnlySpan<char> text,
        Font font,
        SKPaint paint,
        RectangleF layoutRectangle,
        StringFormat? format,
        in TextDrawFastContext fastContext = default)
    {
        if (text.IsEmpty)
        {
            return;
        }

        float dpiY = fastContext.DpiY > 0f ? fastContext.DpiY : SkiaExtensions.DefaultDpi;
        SKMatrix canvasMatrix = canvas.TotalMatrix;
        bool isRotatedOrSheared = MathF.Abs(canvasMatrix.SkewX) >= 1e-6f || MathF.Abs(canvasMatrix.SkewY) >= 1e-6f;
        bool isTypographic = format?.IsGenericTypographic ?? false;
        RenderFontState fonts = ResolveDrawFontState(font, fastContext.TextRenderingHint, dpiY, isRotatedOrSheared, isTypographic);
        TextDrawFastContext resolvedFastCtx = fastContext with
        {
            HasCanvasMatrix = true,
            CanvasMatrix = canvasMatrix,
            HasResolvedEdging = true,
            ResolvedEdging = fonts.TargetEdging,
        };

        if (CanUseFastDrawPath(text, layoutRectangle, format))
        {
            var fastTarget = new DrawTarget(canvas, paint, in resolvedFastCtx);
            try
            {
                DrawFastUnboundedLine(in fastTarget, in fonts, text, font, layoutRectangle, format);
                return;
            }
            finally
            {
                fonts.Restore();
            }
        }

        LayoutResult layout = Layout(text, font, layoutRectangle.Size, format, dpiY, fastContext.OriginalString);
        if (layout.Lines.Count == 0)
        {
            fonts.Restore();
            return;
        }

        StringFormatFlags flags = format?.FormatFlags ?? 0;
        StringAlignment lineAlignment = format?.LineAlignment ?? StringAlignment.Near;
        bool shouldClip = (flags & StringFormatFlags.NoClip) == 0 && (layout.HasPrimaryBound || layout.HasSecondaryBound);
        if (shouldClip)
        {
            canvas.Save();
            canvas.ClipRect(ComputeClipRect(in layout, layoutRectangle));
            if (resolvedFastCtx.IsKnownUnclipped)
            {
                resolvedFastCtx = resolvedFastCtx with { IsKnownUnclipped = false };
            }
        }

        var target = new DrawTarget(canvas, paint, in resolvedFastCtx);

        bool useFastVdmxBaseline = fonts.UseGridFit && !layout.UsedFullTextLayout && !layout.IsVertical;
        var settings = new DrawLayoutSettings
        {
            LayoutData = layout,
            Fonts = fonts,
            Font = font,
            LayoutRectangle = layoutRectangle,
            Alignment = format?.Alignment ?? StringAlignment.Near,
            LineAlignment = lineAlignment,
            FitBlackBox = (flags & StringFormatFlags.FitBlackBox) == 0,
            Measure = new MeasureOptions(
                measureTrailingSpaces: false,
                (flags & StringFormatFlags.NoFontFallback) == 0,
                new TabSpec(format?.FirstTabOffsetInternal ?? 0f, format?.TabStopsInternal)),
            BlockSecondarySize = ComputeBlockSecondarySize(in layout, fonts.Metrics, lineAlignment),
            BaselineOffset = useFastVdmxBaseline ? fonts.FastBaselineOffset : fonts.Ascent,
        };

        try
        {
            if (!layout.IsVertical)
            {
                DrawHorizontalLines(in target, in settings);
            }
            else
            {
                DrawVerticalLines(in target, in settings);
            }
        }
        finally
        {
            fonts.Restore();
            if (shouldClip)
            {
                canvas.Restore();
            }
        }
    }

    private static bool IsGridFitHint(TextRenderingHint hint)
        => hint is TextRenderingHint.SystemDefault
            or TextRenderingHint.ClearTypeGridFit
            or TextRenderingHint.AntiAliasGridFit
            or TextRenderingHint.SingleBitPerPixelGridFit;

    private static SKFontEdging ResolveTargetEdging(TextRenderingHint effectiveHint, bool isRotatedOrSheared, SKTypeface? typeface, float targetRasterSize)
    {
        switch (effectiveHint)
        {
            case TextRenderingHint.SingleBitPerPixel:
            case TextRenderingHint.SingleBitPerPixelGridFit:
                return SKFontEdging.Alias;
            case TextRenderingHint.ClearTypeGridFit:
            case TextRenderingHint.SystemDefault:
                return SKFontEdging.SubpixelAntialias;
            case TextRenderingHint.AntiAliasGridFit when !isRotatedOrSheared:
                return TrueTypeGaspCache.ShouldUseGrayscaleAntialias(typeface, targetRasterSize)
                    ? SKFontEdging.Antialias
                    : SKFontEdging.Alias;
            default:
                return SKFontEdging.Antialias;
        }
    }

    private static SKFont ResolveMetricsFont(Font font, float dpiY, bool useGridFit, bool isClearTypeHint, SKFont exactSkFont)
    {
        if (!useGridFit)
        {
            return exactSkFont;
        }

        return isClearTypeHint ? font.GetClearTypeMetricsSKFont(dpiY) : font.GetGdiMetricsSKFont(dpiY);
    }

    private static float ResolveDrawWidthFactor(
        bool useGridFit,
        bool isGridFitHint,
        bool isTypographic,
        GridFitAdvanceMode advanceMode,
        float pixelSize,
        float snappedSize,
        bool isMeasureRanges)
    {
        float idealWidthFactor = isTypographic ? 1f : GenericDefaultWidthFactor;
        if (!useGridFit)
        {
            if (isMeasureRanges)
            {
                return idealWidthFactor;
            }

            return !isGridFitHint && !isTypographic ? GenericDefaultWidthFactor : 1f;
        }

        if (advanceMode == GridFitAdvanceMode.ClearTypeHybrid)
        {
            return !isTypographic && pixelSize > 0f ? MathF.Max(1f, snappedSize / pixelSize) : 1f;
        }

        return idealWidthFactor;
    }

    private static RenderFontState ResolveDrawFontState(
        Font font,
        TextRenderingHint textRenderingHint,
        float dpiY,
        bool isRotatedOrSheared,
        bool isTypographic)
    {
        SKFont exactSkFont = font.GetSKFont(dpiY);
        // On Windows (ClearType enabled by default), GDI+ TextRenderingHint.SystemDefault renders identically
        // to ClearTypeGridFit even on 32bpp ARGB/PArgb off-screen Bitmaps.
        TextRenderingHint effectiveHint = textRenderingHint == TextRenderingHint.SystemDefault
            ? TextRenderingHint.ClearTypeGridFit
            : textRenderingHint;
        bool isGridFitHint = IsGridFitHint(effectiveHint);
        bool useGridFit = !isRotatedOrSheared && isGridFitHint;
        bool isClearTypeHint = effectiveHint is TextRenderingHint.ClearTypeGridFit or TextRenderingHint.SystemDefault;
        bool isNonGridFitRaster = !isRotatedOrSheared && effectiveHint is TextRenderingHint.AntiAlias or TextRenderingHint.SingleBitPerPixel;
        bool useSnappedRaster = useGridFit || isNonGridFitRaster;

        SKFont gdiMetricsFont = ResolveMetricsFont(font, dpiY, useGridFit, isClearTypeHint, exactSkFont);
        SKFont linearMetricsFont = font.GetLinearMetricsSKFont(dpiY);
        float targetRasterSize = useSnappedRaster ? MathF.Max(1f, MathF.Ceiling(exactSkFont.Size - 0.5f)) : exactSkFont.Size;
        SKFontEdging targetEdging = ResolveTargetEdging(effectiveHint, isRotatedOrSheared, exactSkFont.Typeface, targetRasterSize);
        bool targetSubpixel = effectiveHint == TextRenderingHint.AntiAlias && !isRotatedOrSheared;
        bool targetUnhintedSnapped = effectiveHint == TextRenderingHint.SingleBitPerPixel && !isRotatedOrSheared;

        SKFont? skFont = font.TryGetImmutableRenderSKFont(dpiY, useSnappedRaster, isRotatedOrSheared, targetEdging, targetSubpixel, targetUnhintedSnapped);
        bool restoreSkFontProps = false;
        SKFontEdging previousEdging = default;
        bool previousSubpixel = false;
        SKFontHinting previousHinting = default;

        if (skFont is null)
        {
            skFont = ResolveMutableFallbackFont(font, dpiY, useSnappedRaster, isRotatedOrSheared, linearMetricsFont, exactSkFont);
            previousEdging = skFont.Edging;
            previousSubpixel = skFont.Subpixel;
            previousHinting = skFont.Hinting;
            ConfigureMutableRenderFont(skFont, targetEdging, targetSubpixel, targetUnhintedSnapped);
            restoreSkFontProps = true;
        }

        SKFontMetrics metrics = font.GetSKFontMetrics(dpiY);
        float pixelSize = exactSkFont.Size;
        float ascent = -metrics.Ascent;
        bool isFixedPitch = TypefaceStyleCache.IsFixedPitch(skFont.Typeface);
        GridFitAdvanceMode advanceMode = ResolveGridFitAdvanceMode(useGridFit, isClearTypeHint, isFixedPitch, font.Bold, pixelSize, skFont.Size);
        float drawWidthFactor = ResolveDrawWidthFactor(useGridFit, isGridFitHint, isTypographic, advanceMode, pixelSize, skFont.Size, isMeasureRanges: false);
        float fastBaselineOffset = useGridFit && pixelSize > 0f
            ? TrueTypeVdmxCache.GetGridFitAscent(exactSkFont.Typeface, pixelSize, ascent)
            : ascent;

        return new RenderFontState
        {
            ExactSkFont = exactSkFont,
            SkFont = skFont,
            GdiMetricsFont = gdiMetricsFont,
            LinearMetricsFont = linearMetricsFont,
            Metrics = metrics,
            TargetEdging = targetEdging,
            UseGridFit = useGridFit,
            AdvanceMode = advanceMode,
            IdealWidthFactor = isTypographic ? 1f : GenericDefaultWidthFactor,
            DrawWidthFactor = drawWidthFactor,
            PixelSize = pixelSize,
            Ascent = ascent,
            FastBaselineOffset = fastBaselineOffset,
            RestoreSkFontProps = restoreSkFontProps,
            PreviousEdging = previousEdging,
            PreviousSubpixel = previousSubpixel,
            PreviousHinting = previousHinting,
        };
    }

    private static SKFont ResolveMutableFallbackFont(
        Font font,
        float dpiY,
        bool useSnappedRaster,
        bool isRotatedOrSheared,
        SKFont linearMetricsFont,
        SKFont exactSkFont)
    {
        if (useSnappedRaster)
        {
            return font.GetGridFitSKFont(dpiY);
        }

        return isRotatedOrSheared ? linearMetricsFont : exactSkFont;
    }

    private static void ConfigureMutableRenderFont(SKFont skFont, SKFontEdging targetEdging, bool targetSubpixel, bool targetUnhintedSnapped)
    {
        skFont.Edging = targetEdging;
        if (targetSubpixel)
        {
            // GDI+ AntiAlias rasterizes hinted glyphs at snapped ppem while positioning at subpixel linear advances.
            skFont.Subpixel = true;
        }

        if (targetUnhintedSnapped)
        {
            skFont.Hinting = SKFontHinting.None;
        }
    }

    private static bool CanUseFastDrawPath(ReadOnlySpan<char> text, RectangleF layoutRectangle, StringFormat? format)
    {
        // Zero-layout fast path for unbounded, single-line, left-aligned text without hotkeys, tabs,
        // digit substitution, format control characters, or RTL.
        if (IsPositiveFinite(layoutRectangle.Width) || IsPositiveFinite(layoutRectangle.Height))
        {
            return false;
        }

        StringFormatFlags flags = format?.FormatFlags ?? 0;
        if ((flags & (StringFormatFlags.DirectionVertical | StringFormatFlags.DirectionRightToLeft | StringFormatFlags.DisplayFormatControl)) != 0)
        {
            return false;
        }

        if ((format?.Alignment ?? StringAlignment.Near) != StringAlignment.Near
            || (format?.LineAlignment ?? StringAlignment.Near) != StringAlignment.Near
            || (format?.HotkeyPrefix ?? HotkeyPrefix.None) != HotkeyPrefix.None)
        {
            return false;
        }

        StringDigitSubstitute digitMethod = format?.DigitSubstitutionMethod ?? StringDigitSubstitute.User;
        int digitLanguage = format?.DigitSubstitutionLanguage ?? 0;
        char digitZero = TextPreprocessHelper.ResolveDigitZero(digitLanguage, digitMethod);
        if (digitZero != '\0' && TextPreprocessHelper.ContainsAsciiDigit(text))
        {
            return false;
        }

        return text.IndexOfAny('\r', '\n', '\t') < 0
            && !ContainsRtlSpan(text)
            && !TextPreprocessHelper.ContainsFormatControl(text);
    }

    private static void DrawFastUnboundedLine(
        in DrawTarget target,
        in RenderFontState fonts,
        ReadOnlySpan<char> text,
        Font font,
        RectangleF layoutRectangle,
        StringFormat? format)
    {
        StringFormatFlags flags = format?.FormatFlags ?? 0;
        bool isTypographic = format?.IsGenericTypographic ?? false;
        bool fitBlackBox = (flags & StringFormatFlags.FitBlackBox) == 0;
        bool allowFallback = (flags & StringFormatFlags.NoFontFallback) == 0;

        float fastInset = isTypographic ? 0f : fonts.PixelSize / GenericHorizontalInsetDivisor;
        float fastX = layoutRectangle.Left + fastInset;
        if (fitBlackBox && text.Length > 0)
        {
            fastX = ApplyFitBlackBoxLeft(fonts.SkFont, text[0], fastX, layoutRectangle.Left);
        }

        float fastBaselineY = fonts.UseGridFit
            ? MathF.Round(layoutRectangle.Top + fonts.FastBaselineOffset)
            : layoutRectangle.Top + fonts.FastBaselineOffset;
        bool fastGridFit = fonts.UseGridFit && IsSimpleLatinSpan(text);
        string fastStr = target.FastContext.OriginalString is { } orig && orig.Length == text.Length
            ? orig
            : text.ToString();
        var fastLine = new LayoutLine
        {
            Text = fastStr,
            SourceStart = 0,
            SourceEnd = fastStr.Length,
        };
        var lineCtx = new LineDrawContext
        {
            Target = target,
            GridFit = new GridFitSpec(fonts.GdiMetricsFont, fonts.LinearMetricsFont, fonts.AdvanceMode, fonts.DrawWidthFactor, fonts.PixelSize),
            SkFont = fonts.SkFont,
            Metrics = fonts.Metrics,
            Font = font,
            UseGridFit = fastGridFit,
            CacheableRenderFont = !fonts.RestoreSkFontProps,
            Measure = new MeasureOptions(measureTrailingSpaces: false, allowFallback, new TabSpec(0f, null)),
            ForceLinearAdvances = false,
        };
        DrawLineWithDecorations(in lineCtx, fastLine, fastX, fastBaselineY);
    }

    private static float ComputeBlockSecondarySize(in LayoutResult layout, SKFontMetrics metrics, StringAlignment lineAlignment)
    {
        if (layout.IsVertical)
        {
            float extraPad = lineAlignment == StringAlignment.Far ? layout.VerticalPad : 0f;
            return layout.Lines.Count * layout.LineHeight + extraPad;
        }

        float contentHeight = !layout.UsedFullTextLayout && layout.Lines.Count == 1
            ? (-metrics.Ascent + metrics.Descent)
            : layout.Lines.Count * layout.LineHeight;
        return contentHeight + layout.VerticalPad;
    }

    private static SKRect ComputeClipRect(in LayoutResult layout, RectangleF layoutRectangle)
    {
        const float Huge = 1e6f;
        bool clipHoriz = layout.IsVertical ? layout.HasSecondaryBound : layout.HasPrimaryBound;
        bool clipVert = layout.IsVertical ? layout.HasPrimaryBound : layout.HasSecondaryBound;

        float clipLeft = clipHoriz ? layoutRectangle.Left : -Huge;
        float clipRight = clipHoriz ? layoutRectangle.Right : Huge;
        float clipTop = clipVert ? layoutRectangle.Top : -Huge;
        float clipBottom = clipVert ? layoutRectangle.Bottom : Huge;
        return new SKRect(clipLeft, clipTop, clipRight, clipBottom);
    }

    private static void DrawHorizontalLines(in DrawTarget target, in DrawLayoutSettings settings)
    {
        LayoutResult layout = settings.LayoutData;
        float blockTop = ComputeSecondaryStart(
            settings.LayoutRectangle.Top,
            settings.LayoutRectangle.Height,
            settings.BlockSecondarySize,
            layout.HasSecondaryBound,
            settings.LineAlignment,
            reverseOrder: false);

        for (int i = 0; i < layout.Lines.Count; i++)
        {
            LayoutLine line = layout.Lines[i];
            if (line.Text.Length == 0)
            {
                continue;
            }

            DrawSingleHorizontalLine(in target, in settings, line, blockTop + i * layout.LineHeight + settings.BaselineOffset);
        }
    }

    private static void DrawSingleHorizontalLine(
        in DrawTarget target,
        in DrawLayoutSettings settings,
        LayoutLine line,
        float rawBaselineY)
    {
        LayoutResult layout = settings.LayoutData;
        RenderFontState fonts = settings.Fonts;
        bool gridFitLine = fonts.UseGridFit && IsSimpleLatin(line.Text);
        ResolveHorizontalLineAdvance(in layout, in fonts, line, gridFitLine, out GridFitAdvanceMode lineAdvanceMode, out float lineDrawWidthFactor);

        float lineTolerancePx = line.IsEllipsisTrimmed ? EllipsisExactToleranceSentinel : fonts.PixelSize;
        var gridFitSpec = new GridFitSpec(fonts.GdiMetricsFont, fonts.LinearMetricsFont, lineAdvanceMode, lineDrawWidthFactor, lineTolerancePx);
        bool needsLineWidth = layout.IsRtl || settings.Alignment != StringAlignment.Near;
        float effectiveDrawWidth = needsLineWidth
            ? ComputeEffectiveLineDrawWidth(in gridFitSpec, line, gridFitLine, fonts.UseGridFit, settings.Measure)
            : 0f;

        float lineX = ComputePrimaryStart(
            settings.LayoutRectangle.Left,
            settings.LayoutRectangle.Width,
            effectiveDrawWidth,
            layout.HorizontalInset,
            layout.HasPrimaryBound,
            settings.Alignment,
            layout.IsRtl);
        if (settings.FitBlackBox && settings.Alignment == StringAlignment.Near && !layout.IsRtl)
        {
            lineX = ApplyFitBlackBoxLeft(fonts.SkFont, line.Text[0], lineX, settings.LayoutRectangle.Left);
        }

        float baselineY = fonts.UseGridFit ? MathF.Round(rawBaselineY) : rawBaselineY;
        var lineCtx = new LineDrawContext
        {
            Target = target,
            GridFit = gridFitSpec,
            SkFont = fonts.SkFont,
            Metrics = fonts.Metrics,
            Font = settings.Font,
            UseGridFit = gridFitLine,
            CacheableRenderFont = !fonts.RestoreSkFontProps,
            Measure = settings.Measure,
            ForceLinearAdvances = false,
        };
        DrawLineWithDecorations(in lineCtx, line, lineX, baselineY);
    }

    private static void ResolveHorizontalLineAdvance(
        in LayoutResult layout,
        in RenderFontState fonts,
        LayoutLine line,
        bool gridFitLine,
        out GridFitAdvanceMode lineAdvanceMode,
        out float lineDrawWidthFactor)
    {
        bool useUniscribeHybrid = layout.UsedFullTextLayout
            && !line.IsEllipsisTrimmed
            && (layout.IsRtl || (line.Text.IndexOf(' ') >= 0 && ContainsComplexScriptOrSymbol(line.Text)));

        if (gridFitLine && useUniscribeHybrid && fonts.AdvanceMode == GridFitAdvanceMode.PureGdi)
        {
            lineAdvanceMode = GridFitAdvanceMode.ClearTypeHybrid;
            lineDrawWidthFactor = fonts.IdealWidthFactor;
        }
        else
        {
            lineAdvanceMode = fonts.AdvanceMode;
            lineDrawWidthFactor = fonts.DrawWidthFactor;
        }
    }

    private static float ComputeEffectiveLineDrawWidth(
        in GridFitSpec spec,
        LayoutLine line,
        bool effectiveGridFit,
        bool useGridFit,
        in MeasureOptions measure)
    {
        if (effectiveGridFit)
        {
            return MeasureGridFitWidth(in spec, line.Text, in measure);
        }

        if (!useGridFit && MathF.Abs(spec.DrawWidthFactor - 1f) > 0.001f)
        {
            return MeasureScaledLinearWidth(spec.LinearMetricsFont, line.Text, spec.DrawWidthFactor, in measure);
        }

        return line.DrawWidth;
    }

    private static void DrawVerticalLines(in DrawTarget target, in DrawLayoutSettings settings)
    {
        LayoutResult layout = settings.LayoutData;
        RenderFontState fonts = settings.Fonts;
        float blockLeft = ComputeSecondaryStart(
            settings.LayoutRectangle.Left,
            settings.LayoutRectangle.Width,
            settings.BlockSecondarySize,
            layout.HasSecondaryBound,
            settings.LineAlignment,
            reverseOrder: layout.IsRtl);

        int count = layout.Lines.Count;
        for (int i = 0; i < count; i++)
        {
            LayoutLine line = layout.Lines[i];
            if (line.Text.Length == 0)
            {
                continue;
            }

            float colX = layout.IsRtl
                ? blockLeft + (count - 1 - i) * layout.LineHeight
                : blockLeft + i * layout.LineHeight;
            bool gridFitVert = fonts.UseGridFit && IsSimpleLatin(line.Text);
            float lineOffset = ComputePrimaryStart(
                0f,
                settings.LayoutRectangle.Height,
                line.DrawWidth,
                layout.HorizontalInset,
                layout.HasPrimaryBound,
                settings.Alignment,
                isRtl: false);

            // GDI+ DirectionVertical places LTR columns at colX + descent + verticalPad and RTL columns
            // anchored from the column's right edge at colX + lineHeight - ascent.
            // Vertical columns advance along the 90° axis with exact unhinted linear widths while
            // rasterizing hinted glyphs at snapped ppem.
            float vertBaselineX = layout.IsRtl
                ? colX + layout.LineHeight - fonts.Ascent
                : colX + fonts.Metrics.Descent + layout.VerticalPad;
            SKFont vertDrawFont = gridFitVert ? fonts.SkFont : fonts.LinearMetricsFont;
            TextDrawFastContext vertFastCtx = target.FastContext with
            {
                HasCanvasMatrix = false,
                HasResolvedEdging = false,
            };
            var vertTarget = new DrawTarget(target.Canvas, target.Paint, in vertFastCtx);
            var lineCtx = new LineDrawContext
            {
                Target = vertTarget,
                GridFit = new GridFitSpec(fonts.GdiMetricsFont, fonts.LinearMetricsFont, GridFitAdvanceMode.PureGdi, 1f, fonts.PixelSize),
                SkFont = vertDrawFont,
                Metrics = fonts.Metrics,
                Font = settings.Font,
                UseGridFit = false,
                CacheableRenderFont = false,
                Measure = settings.Measure,
                ForceLinearAdvances = gridFitVert,
            };

            target.Canvas.Save();
            target.Canvas.Translate(vertBaselineX, settings.LayoutRectangle.Top);
            target.Canvas.RotateDegrees(90f);
            DrawLineWithDecorations(in lineCtx, line, lineOffset, baselineY: 0f);
            target.Canvas.Restore();
        }
    }

    private static float ApplyFitBlackBoxLeft(SKFont skFont, char firstChar, float lineX, float rectLeft)
    {
        ushort glyph = skFont.GetGlyph(firstChar);
        if (glyph == 0)
        {
            return lineX;
        }

        Span<ushort> gSpan = stackalloc ushort[1] { glyph };
        Span<SKRect> bSpan = stackalloc SKRect[1];
        skFont.GetGlyphWidths(gSpan, Span<float>.Empty, bSpan);
        float overhang = rectLeft - (lineX + bSpan[0].Left);
        return overhang > 0.01f ? lineX + overhang : lineX;
    }

    public static Region[] MeasureCharacterRanges(
        ReadOnlySpan<char> text,
        Font font,
        RectangleF layoutRectangle,
        StringFormat? format,
        TextRenderingHint textRenderingHint = TextRenderingHint.SystemDefault,
        float dpiY = SkiaExtensions.DefaultDpi)
    {
        if (text.IsEmpty || format is null)
        {
            return [];
        }

        CharacterRange[]? ranges = format.GetMeasurableCharacterRangesInternal();
        if (ranges is null || ranges.Length == 0)
        {
            return [];
        }

        LayoutResult layout = Layout(text, font, layoutRectangle.Size, format, dpiY);
        StringFormatFlags flags = format.FormatFlags;
        StringAlignment lineAlignment = format.LineAlignment;
        bool isTypographic = format.IsGenericTypographic;
        RenderFontState fonts = ResolveMeasureRangeFontState(font, textRenderingHint, dpiY, isTypographic);
        float blockSecondarySize = ComputeBlockSecondarySize(in layout, fonts.Metrics, lineAlignment);
        float blockStart = ComputeMeasureRangeBlockStart(in layout, layoutRectangle, blockSecondarySize, lineAlignment);

        var ctx = new RangeMeasureContext
        {
            LayoutData = layout,
            Fonts = fonts,
            LayoutRectangle = layoutRectangle,
            Alignment = format.Alignment,
            FitBlackBox = (flags & StringFormatFlags.FitBlackBox) == 0,
            Measure = new MeasureOptions(
                measureTrailingSpaces: true,
                (flags & StringFormatFlags.NoFontFallback) == 0,
                new TabSpec(format.FirstTabOffsetInternal, format.TabStopsInternal)),
            BlockStart = blockStart,
        };

        bool shouldClipRegion = (flags & StringFormatFlags.NoClip) == 0 && layoutRectangle.Width > 0f && layoutRectangle.Height > 0f;
        var results = new Region[ranges.Length];
        for (int r = 0; r < ranges.Length; r++)
        {
            int rangeStart = Math.Clamp(ranges[r].First, 0, text.Length);
            int rangeEnd = Math.Clamp(rangeStart + ranges[r].Length, rangeStart, text.Length);
            results[r] = BuildCharacterRangeRegion(in ctx, rangeStart, rangeEnd, shouldClipRegion);
        }

        return results;
    }

    private static RenderFontState ResolveMeasureRangeFontState(
        Font font,
        TextRenderingHint textRenderingHint,
        float dpiY,
        bool isTypographic)
    {
        SKFont exactSkFont = font.GetSKFont(dpiY);
        bool useGridFit = IsGridFitHint(textRenderingHint);
        bool isClearTypeHint = textRenderingHint is TextRenderingHint.ClearTypeGridFit or TextRenderingHint.SystemDefault;
        SKFont skFont = ResolveMeasureRangeSkFont(font, dpiY, textRenderingHint, useGridFit, exactSkFont);
        SKFont gdiMetricsFont = ResolveMetricsFont(font, dpiY, useGridFit, isClearTypeHint, exactSkFont);
        SKFont linearMetricsFont = font.GetLinearMetricsSKFont(dpiY);
        float pixelSize = exactSkFont.Size;
        bool isFixedPitch = skFont.Typeface?.IsFixedPitch ?? false;
        GridFitAdvanceMode advanceMode = ResolveGridFitAdvanceMode(useGridFit, isClearTypeHint, isFixedPitch, font.Bold, pixelSize, skFont.Size);
        float drawWidthFactor = ResolveDrawWidthFactor(useGridFit, useGridFit, isTypographic, advanceMode, pixelSize, skFont.Size, isMeasureRanges: true);

        return new RenderFontState
        {
            ExactSkFont = exactSkFont,
            SkFont = skFont,
            GdiMetricsFont = gdiMetricsFont,
            LinearMetricsFont = linearMetricsFont,
            Metrics = font.GetSKFontMetrics(dpiY),
            UseGridFit = useGridFit,
            AdvanceMode = advanceMode,
            IdealWidthFactor = isTypographic ? 1f : GenericDefaultWidthFactor,
            DrawWidthFactor = drawWidthFactor,
            PixelSize = pixelSize,
        };
    }

    private static SKFont ResolveMeasureRangeSkFont(
        Font font,
        float dpiY,
        TextRenderingHint hint,
        bool useGridFit,
        SKFont exactSkFont)
    {
        if (useGridFit)
        {
            return font.GetGridFitSKFont(dpiY);
        }

        return hint == TextRenderingHint.AntiAlias ? font.GetLinearMetricsSKFont(dpiY) : exactSkFont;
    }

    private static float ComputeMeasureRangeBlockStart(
        in LayoutResult layout,
        RectangleF layoutRectangle,
        float blockSecondarySize,
        StringAlignment lineAlignment)
    {
        if (layout.IsVertical)
        {
            return ComputeSecondaryStart(
                layoutRectangle.Left,
                layoutRectangle.Width,
                blockSecondarySize,
                layout.HasSecondaryBound,
                lineAlignment,
                reverseOrder: layout.IsRtl);
        }

        return ComputeSecondaryStart(
            layoutRectangle.Top,
            layoutRectangle.Height,
            blockSecondarySize,
            layout.HasSecondaryBound,
            lineAlignment,
            reverseOrder: false);
    }

    private static Region BuildCharacterRangeRegion(in RangeMeasureContext ctx, int rangeStart, int rangeEnd, bool shouldClipRegion)
    {
        var region = new Region();
        region.MakeEmpty();

        if (rangeEnd > rangeStart)
        {
            int lineCount = ctx.LayoutData.Lines.Count;
            for (int i = 0; i < lineCount; i++)
            {
                LayoutLine line = ctx.LayoutData.Lines[i];
                if (line.Text.Length > 0)
                {
                    UnionRangeOnLine(region, in ctx, line, i, rangeStart, rangeEnd);
                }
            }
        }

        if (shouldClipRegion)
        {
            region.Intersect(ctx.LayoutRectangle);
        }

        return region;
    }

    private static void UnionRangeOnLine(
        Region region,
        in RangeMeasureContext ctx,
        LayoutLine line,
        int lineIndex,
        int rangeStart,
        int rangeEnd)
    {
        LayoutResult layout = ctx.LayoutData;
        RenderFontState fonts = ctx.Fonts;
        int lineCount = layout.Lines.Count;
        bool effectiveGridFit = !layout.IsVertical && fonts.UseGridFit && IsSimpleLatin(line.Text);
        GridFitAdvanceMode lineAdvanceMode = ResolveRangeLineAdvanceMode(in layout, in fonts, line, effectiveGridFit);
        float lineDrawWidthFactor = layout.IsVertical ? 1f : fonts.DrawWidthFactor;
        var gridFitSpec = new GridFitSpec(fonts.GdiMetricsFont, fonts.LinearMetricsFont, lineAdvanceMode, lineDrawWidthFactor, fonts.PixelSize);

        float effectiveDrawWidth = ComputeEffectiveLineDrawWidth(in gridFitSpec, line, effectiveGridFit, fonts.UseGridFit, ctx.Measure);
        float linePrimaryStart = ComputeRangeLinePrimaryStart(in ctx, line, effectiveDrawWidth);
        float secStart = ComputeRangeLineSecondaryStart(in layout, ctx.BlockStart, lineIndex, lineCount);
        float secThickness = lineIndex == lineCount - 1 ? (-fonts.Metrics.Ascent + fonts.Metrics.Descent) : layout.LineHeight;
        var lineMetrics = new RangeLineGeometry(lineIndex, linePrimaryStart, secStart, secThickness);

        int visIdx = 0;
        int visLen = line.Text.Length;
        while (visIdx < visLen)
        {
            if (!IsVisualCharInRange(line, visIdx, rangeStart, rangeEnd))
            {
                visIdx++;
                continue;
            }

            int spanStart = visIdx;
            while (visIdx < visLen && IsVisualCharInRange(line, visIdx, rangeStart, rangeEnd))
            {
                visIdx++;
            }

            float p0 = spanStart > 0
                ? MeasurePrefixWidth(in gridFitSpec, fonts.SkFont, line.Text, spanStart, effectiveGridFit, fonts.UseGridFit, ctx.Measure)
                : 0f;
            float p1 = MeasurePrefixWidth(in gridFitSpec, fonts.SkFont, line.Text, visIdx, effectiveGridFit, fonts.UseGridFit, ctx.Measure);
            if (p1 > p0)
            {
                UnionSpanRect(region, in ctx, in lineMetrics, p0, p1);
            }
        }
    }

    private readonly struct RangeLineGeometry
    {
        public RangeLineGeometry(int lineIndex, float primaryStart, float secondaryStart, float secondaryThickness)
        {
            LineIndex = lineIndex;
            PrimaryStart = primaryStart;
            SecondaryStart = secondaryStart;
            SecondaryThickness = secondaryThickness;
        }

        public int LineIndex { get; }
        public float PrimaryStart { get; }
        public float SecondaryStart { get; }
        public float SecondaryThickness { get; }
    }

    private static GridFitAdvanceMode ResolveRangeLineAdvanceMode(
        in LayoutResult layout,
        in RenderFontState fonts,
        LayoutLine line,
        bool effectiveGridFit)
    {
        if (layout.IsVertical)
        {
            return GridFitAdvanceMode.PureGdi;
        }

        bool useUniscribeHybrid = layout.UsedFullTextLayout
            && !line.IsEllipsisTrimmed
            && (layout.IsRtl || (line.Text.IndexOf(' ') >= 0 && ContainsComplexScriptOrSymbol(line.Text)));
        if (effectiveGridFit && useUniscribeHybrid && fonts.AdvanceMode == GridFitAdvanceMode.PureGdi)
        {
            return GridFitAdvanceMode.ClearTypeHybrid;
        }

        return fonts.AdvanceMode;
    }

    private static float ComputeRangeLinePrimaryStart(in RangeMeasureContext ctx, LayoutLine line, float effectiveDrawWidth)
    {
        LayoutResult layout = ctx.LayoutData;
        float primaryOrigin = layout.IsVertical ? ctx.LayoutRectangle.Top : ctx.LayoutRectangle.Left;
        float primarySpan = layout.IsVertical ? ctx.LayoutRectangle.Height : ctx.LayoutRectangle.Width;
        float linePrimaryStart = ComputePrimaryStart(
            primaryOrigin,
            primarySpan,
            effectiveDrawWidth,
            layout.HorizontalInset,
            layout.HasPrimaryBound,
            ctx.Alignment,
            !layout.IsVertical && layout.IsRtl);
        if (!layout.IsVertical && ctx.FitBlackBox && ctx.Alignment == StringAlignment.Near && !layout.IsRtl)
        {
            linePrimaryStart = ApplyFitBlackBoxLeft(ctx.Fonts.SkFont, line.Text[0], linePrimaryStart, ctx.LayoutRectangle.Left);
        }

        return linePrimaryStart;
    }

    private static float ComputeRangeLineSecondaryStart(in LayoutResult layout, float blockStart, int lineIndex, int lineCount)
    {
        if (layout.IsVertical && layout.IsRtl)
        {
            return blockStart + (lineCount - 1 - lineIndex) * layout.LineHeight;
        }

        return blockStart + lineIndex * layout.LineHeight;
    }

    private static void UnionSpanRect(
        Region region,
        in RangeMeasureContext ctx,
        in RangeLineGeometry geom,
        float p0,
        float p1)
    {
        LayoutResult layout = ctx.LayoutData;
        float rx0;
        float rx1;
        float ry0;
        float ry1;

        if (!layout.IsVertical)
        {
            rx0 = MathF.Round(geom.PrimaryStart + p0);
            rx1 = MathF.Round(geom.PrimaryStart + p1);
            ry0 = MathF.Ceiling(geom.SecondaryStart - 0.001f);
            ry1 = geom.LineIndex < layout.Lines.Count - 1
                ? MathF.Ceiling(ctx.BlockStart + (geom.LineIndex + 1) * layout.LineHeight - 0.001f)
                : MathF.Round(geom.SecondaryStart + geom.SecondaryThickness);
        }
        else
        {
            rx0 = MathF.Round(geom.SecondaryStart);
            rx1 = MathF.Round(geom.SecondaryStart + geom.SecondaryThickness);
            ry0 = MathF.Round(geom.PrimaryStart + p0);
            ry1 = MathF.Round(geom.PrimaryStart + p1);
        }

        if (rx1 > rx0 && ry1 > ry0)
        {
            region.Union(new RectangleF(rx0, ry0, rx1 - rx0, ry1 - ry0));
        }
    }

    private static bool IsVisualCharInRange(LayoutLine line, int visualIndex, int rangeStart, int rangeEnd)
    {
        int srcStart;
        int srcEnd;
        if (line.CharSourceStarts is not null && line.CharSourceEnds is not null
            && visualIndex < line.CharSourceStarts.Length && visualIndex < line.CharSourceEnds.Length)
        {
            srcStart = line.CharSourceStarts[visualIndex];
            srcEnd = line.CharSourceEnds[visualIndex];
        }
        else
        {
            srcStart = line.SourceStart + visualIndex;
            srcEnd = srcStart + 1;
        }

        return srcEnd > rangeStart && srcStart < rangeEnd;
    }

    private readonly struct PathTarget
    {
        public PathTarget(List<PointF> points, List<byte> types, SKPoint[] ptsBuf)
        {
            Points = points;
            Types = types;
            PtsBuf = ptsBuf;
        }

        public List<PointF> Points { get; }
        public List<byte> Types { get; }
        public SKPoint[] PtsBuf { get; }
    }

    private readonly struct PathTransform
    {
        public PathTransform(bool isVertical, float originX, float originY)
        {
            IsVertical = isVertical;
            OriginX = originX;
            OriginY = originY;
        }

        public bool IsVertical { get; }
        public float OriginX { get; }
        public float OriginY { get; }
    }

    private readonly struct PathDecorationMetrics
    {
        public PathDecorationMetrics(float underlineOffset, float underlineThickness, float strikeOffset, float strikeThickness)
        {
            UnderlineOffset = underlineOffset;
            UnderlineThickness = underlineThickness;
            StrikeOffset = strikeOffset;
            StrikeThickness = strikeThickness;
        }

        public float UnderlineOffset { get; }
        public float UnderlineThickness { get; }
        public float StrikeOffset { get; }
        public float StrikeThickness { get; }
    }

    private readonly struct GlyphCache
    {
        public GlyphCache(ushort[]? glyphs, float[]? widths)
        {
            Glyphs = glyphs;
            Widths = widths;
        }

        public ushort[]? Glyphs { get; }
        public float[]? Widths { get; }
    }

    private readonly struct PathLineContext
    {
        public SKFont SkFont { get; init; }
        public Font Font { get; init; }
        public SKFontMetrics Metrics { get; init; }
        public float WidthFactor { get; init; }
        public MeasureOptions Measure { get; init; }
        public PathTarget Target { get; init; }
        public PathDecorationMetrics Decorations { get; init; }
        public bool TypefaceHasKerning { get; init; }
        public float BlockSecondarySize { get; init; }
    }

    public static void AddStringToPath(
        string text,
        FontFamily family,
        FontStyle style,
        float emSize,
        RectangleF layoutRectangle,
        StringFormat? format,
        List<PointF> points,
        List<byte> types)
    {
        if (string.IsNullOrEmpty(text) || emSize <= 0f)
        {
            return;
        }

        using var font = new Font(family, emSize, style, GraphicsUnit.Pixel);
        LayoutResult layout = Layout(text.AsSpan(), font, layoutRectangle.Size, format);
        if (layout.Lines.Count == 0)
        {
            return;
        }

        SKFont skFont = font.GetSKFont();
        SKFontMetrics metrics = font.GetSKFontMetrics();
        StringFormatFlags flags = format?.FormatFlags ?? 0;
        StringAlignment alignment = format?.Alignment ?? StringAlignment.Near;
        StringAlignment lineAlignment = format?.LineAlignment ?? StringAlignment.Near;
        bool isTypographic = format?.IsGenericTypographic ?? false;
        bool fitBlackBox = (flags & StringFormatFlags.FitBlackBox) == 0;
        float underlineThickness = MathF.Max(1f, metrics.UnderlineThickness ?? (skFont.Size * 0.08f));
        float underlineOffset = metrics.UnderlinePosition ?? MathF.Max(1f, skFont.Size * 0.14f);
        float strikeOffset = metrics.StrikeoutPosition ?? (-skFont.Size * 0.3f);
        float strikeThickness = MathF.Max(1f, metrics.StrikeoutThickness ?? underlineThickness);

        var ctx = new PathLineContext
        {
            SkFont = skFont,
            Font = font,
            Metrics = metrics,
            WidthFactor = isTypographic ? 1f : GenericDefaultWidthFactor,
            Measure = new MeasureOptions(
                measureTrailingSpaces: false,
                (flags & StringFormatFlags.NoFontFallback) == 0,
                new TabSpec(format?.FirstTabOffsetInternal ?? 0f, format?.TabStopsInternal)),
            Target = new PathTarget(points, types, new SKPoint[4]),
            Decorations = new PathDecorationMetrics(underlineOffset, underlineThickness, strikeOffset, strikeThickness),
            TypefaceHasKerning = TrueTypeKerningCache.HasKerning(skFont.Typeface),
            BlockSecondarySize = layout.Lines.Count * layout.LineHeight + (lineAlignment != StringAlignment.Near ? layout.VerticalPad : 0f),
        };

        if (!layout.IsVertical)
        {
            AddHorizontalLinesToPath(in layout, in ctx, layoutRectangle, alignment, lineAlignment, fitBlackBox);
        }
        else
        {
            AddVerticalLinesToPath(in layout, in ctx, layoutRectangle, alignment, lineAlignment);
        }
    }

    private static void AddHorizontalLinesToPath(
        in LayoutResult layout,
        in PathLineContext ctx,
        RectangleF layoutRectangle,
        StringAlignment alignment,
        StringAlignment lineAlignment,
        bool fitBlackBox)
    {
        float baselineOffset = -ctx.Metrics.Ascent;
        float blockTop = ComputeSecondaryStart(
            layoutRectangle.Top,
            layoutRectangle.Height,
            ctx.BlockSecondarySize,
            layout.HasSecondaryBound,
            lineAlignment,
            reverseOrder: false);
        var transform = new PathTransform(isVertical: false, 0f, 0f);

        for (int i = 0; i < layout.Lines.Count; i++)
        {
            LayoutLine line = layout.Lines[i];
            if (line.Text.Length == 0)
            {
                continue;
            }

            float lineDrawW = MeasureHorizontalPathLineWidth(in layout, in ctx, i, out GlyphCache cached);
            float lineX = ComputePrimaryStart(
                layoutRectangle.Left,
                layoutRectangle.Width,
                lineDrawW,
                layout.HorizontalInset,
                layout.HasPrimaryBound,
                alignment,
                layout.IsRtl);
            if (fitBlackBox && alignment == StringAlignment.Near && !layout.IsRtl)
            {
                lineX = ApplyFitBlackBoxLeft(ctx.SkFont, line.Text[0], lineX, layoutRectangle.Left);
            }

            float baselineY = blockTop + i * layout.LineHeight + baselineOffset;
            float renderedWidth = AppendLineToPath(in ctx, line.Text, new SKPoint(lineX, baselineY), in cached, in transform);
            AppendPathDecorations(in ctx, line, new SKPoint(lineX, baselineY), renderedWidth, in transform);
        }
    }

    private static float MeasureHorizontalPathLineWidth(
        in LayoutResult layout,
        in PathLineContext ctx,
        int lineIndex,
        out GlyphCache cached)
    {
        LayoutLine line = layout.Lines[lineIndex];
        cached = default;
        bool hasTabs = line.Text.IndexOf('\t') >= 0;
        bool needsFallback = ctx.Measure.AllowFallback
            && !AsciiGlyphMetricsCache.IsPureAscii(line.Text.AsSpan())
            && TextFallbackResolver.SegmentFallbackRuns(ctx.SkFont, line.Text.AsSpan()) is not null;

        float lineDrawW;
        if (!hasTabs && !needsFallback && (ctx.TypefaceHasKerning || MathF.Abs(ctx.WidthFactor - 1f) >= 0.001f) && line.Text.Length > 1)
        {
            ushort[] glyphs = ctx.SkFont.GetGlyphs(line.Text);
            float[] widths = ctx.SkFont.GetGlyphWidths(glyphs);
            cached = new GlyphCache(glyphs, widths);
            lineDrawW = MeasurePathGlyphsWidth(ctx.SkFont.Typeface, glyphs, widths, ctx.SkFont.Size, ctx.WidthFactor, ctx.TypefaceHasKerning);
        }
        else
        {
            lineDrawW = MeasurePathLineWidth(ctx.SkFont, line.Text, ctx.WidthFactor, ctx.Measure);
        }

        lineDrawW += ComputeContinuationKerning(in layout, in ctx, lineIndex, in cached);
        return lineDrawW;
    }

    private static float ComputeContinuationKerning(
        in LayoutResult layout,
        in PathLineContext ctx,
        int lineIndex,
        in GlyphCache cached)
    {
        // GDI+ AddString computes kerning over the full paragraph before wrapping, so a character-wrapped
        // line still carries the kern pair against the first glyph of the continuation line in its advance.
        if (!ctx.TypefaceHasKerning || lineIndex + 1 >= layout.Lines.Count)
        {
            return 0f;
        }

        LayoutLine line = layout.Lines[lineIndex];
        LayoutLine nextLine = layout.Lines[lineIndex + 1];
        if (nextLine.Text.Length == 0
            || line.SourceEnd != nextLine.SourceStart
            || char.IsWhiteSpace(line.Text[^1])
            || char.IsWhiteSpace(nextLine.Text[0]))
        {
            return 0f;
        }

        ushort lastG = cached.Glyphs is { Length: > 0 } ? cached.Glyphs[^1] : ctx.SkFont.GetGlyph(line.Text[^1]);
        ushort nextG = ctx.SkFont.GetGlyph(nextLine.Text[0]);
        return TrueTypeKerningCache.GetKerningPixels(ctx.SkFont.Typeface, lastG, nextG, ctx.SkFont.Size);
    }

    private static void AddVerticalLinesToPath(
        in LayoutResult layout,
        in PathLineContext ctx,
        RectangleF layoutRectangle,
        StringAlignment alignment,
        StringAlignment lineAlignment)
    {
        float baselineOffset = -ctx.Metrics.Ascent;
        float blockLeft = ComputeSecondaryStart(
            layoutRectangle.Left,
            layoutRectangle.Width,
            ctx.BlockSecondarySize,
            layout.HasSecondaryBound,
            lineAlignment,
            reverseOrder: layout.IsRtl);

        int count = layout.Lines.Count;
        GlyphCache noCache = default;
        for (int i = 0; i < count; i++)
        {
            LayoutLine line = layout.Lines[i];
            if (line.Text.Length == 0)
            {
                continue;
            }

            float colX = layout.IsRtl
                ? blockLeft + (count - 1 - i) * layout.LineHeight
                : blockLeft + i * layout.LineHeight;
            float vertBaselineX = layout.IsRtl
                ? colX + layout.LineHeight - baselineOffset
                : colX + ctx.Metrics.Descent + layout.VerticalPad;
            float lineDrawW = MeasurePathLineWidth(ctx.SkFont, line.Text, ctx.WidthFactor, ctx.Measure);
            float lineOffset = ComputePrimaryStart(
                0f,
                layoutRectangle.Height,
                lineDrawW,
                layout.HorizontalInset,
                layout.HasPrimaryBound,
                alignment,
                isRtl: false);

            var transform = new PathTransform(isVertical: true, vertBaselineX, layoutRectangle.Top);
            var origin = new SKPoint(lineOffset, 0f);
            float renderedWidth = AppendLineToPath(in ctx, line.Text, origin, in noCache, in transform);
            AppendPathDecorations(in ctx, line, origin, renderedWidth, in transform);
        }
    }

    private static float AppendLineToPath(
        in PathLineContext ctx,
        string lineText,
        SKPoint origin,
        in GlyphCache cached,
        in PathTransform transform)
    {
        int startPointIndex = ctx.Target.Points.Count;
        float renderedWidth = lineText.IndexOf('\t') < 0
            ? AppendSpacedTextPath(in ctx, lineText, origin, in cached)
            : AppendTabbedLineToPath(in ctx, lineText, origin);

        if (transform.IsVertical)
        {
            RotatePointsClockwise90(ctx.Target.Points, startPointIndex, transform.OriginX, transform.OriginY);
        }

        return renderedWidth;
    }

    private static float AppendTabbedLineToPath(in PathLineContext ctx, string lineText, SKPoint origin)
    {
        float cursorX = 0f;
        float defaultTab = ctx.SkFont.Size * 4f;
        int segStart = 0;
        GlyphCache noCache = default;

        for (int k = 0; k <= lineText.Length; k++)
        {
            if (k != lineText.Length && lineText[k] != '\t')
            {
                continue;
            }

            if (k > segStart)
            {
                string seg = lineText.Substring(segStart, k - segStart);
                cursorX += AppendSpacedTextPath(in ctx, seg, new SKPoint(origin.X + cursorX, origin.Y), in noCache);
            }

            if (k < lineText.Length)
            {
                cursorX = ComputeNextTabStop(cursorX, ctx.Measure.Tabs.FirstTabOffset, ctx.Measure.Tabs.TabStops, defaultTab);
            }

            segStart = k + 1;
        }

        return cursorX;
    }

    private static void AppendPathDecorations(
        in PathLineContext ctx,
        LayoutLine line,
        SKPoint origin,
        float renderedWidth,
        in PathTransform transform)
    {
        if (!ctx.Font.Underline && !ctx.Font.Strikeout && line.HotkeyFlags is null)
        {
            return;
        }

        int startPointIndex = ctx.Target.Points.Count;
        if (ctx.Font.Underline && renderedWidth > 0f)
        {
            AppendClosedRectContour(
                ctx.Target.Points,
                ctx.Target.Types,
                new RectangleF(origin.X, origin.Y + ctx.Decorations.UnderlineOffset, renderedWidth, ctx.Decorations.UnderlineThickness));
        }
        else if (line.HotkeyFlags is not null)
        {
            AppendHotkeyPathUnderlines(in ctx, line, origin);
        }

        if (ctx.Font.Strikeout && renderedWidth > 0f)
        {
            AppendClosedRectContour(
                ctx.Target.Points,
                ctx.Target.Types,
                new RectangleF(origin.X, origin.Y + ctx.Decorations.StrikeOffset, renderedWidth, ctx.Decorations.StrikeThickness));
        }

        if (transform.IsVertical && ctx.Target.Points.Count > startPointIndex)
        {
            RotatePointsClockwise90(ctx.Target.Points, startPointIndex, transform.OriginX, transform.OriginY);
        }
    }

    private static void AppendHotkeyPathUnderlines(in PathLineContext ctx, LayoutLine line, SKPoint origin)
    {
        bool[] flags = line.HotkeyFlags!;
        int len = Math.Min(flags.Length, line.Text.Length);
        int k = 0;
        while (k < len)
        {
            if (!flags[k])
            {
                k++;
                continue;
            }

            int runStart = k;
            while (k < len && flags[k])
            {
                k++;
            }

            float x0 = runStart > 0
                ? MeasurePathLineWidth(ctx.SkFont, line.Text[..runStart], ctx.WidthFactor, ctx.Measure)
                : 0f;
            float x1 = MeasurePathLineWidth(ctx.SkFont, line.Text[..k], ctx.WidthFactor, ctx.Measure);
            if (x1 > x0)
            {
                AppendClosedRectContour(
                    ctx.Target.Points,
                    ctx.Target.Types,
                    new RectangleF(origin.X + x0, origin.Y + ctx.Decorations.UnderlineOffset, x1 - x0, ctx.Decorations.UnderlineThickness));
            }
        }
    }

    private static void AppendClosedRectContour(List<PointF> points, List<byte> types, RectangleF rect)
    {
        points.Add(new PointF(rect.Left, rect.Top));
        types.Add(PathGeometryHelper.TypeStart);
        points.Add(new PointF(rect.Right, rect.Top));
        types.Add(PathGeometryHelper.TypeLine);
        points.Add(new PointF(rect.Right, rect.Bottom));
        types.Add(PathGeometryHelper.TypeLine);
        points.Add(new PointF(rect.Left, rect.Bottom));
        types.Add((byte)(PathGeometryHelper.TypeLine | PathGeometryHelper.FlagCloseSubpath));
    }

    private static void RotatePointsClockwise90(List<PointF> points, int startIndex, float originX, float originY)
    {
        for (int i = startIndex; i < points.Count; i++)
        {
            var p = points[i];
            points[i] = new PointF(originX - p.Y, originY + p.X);
        }
    }

    private static float MeasurePathLineWidth(SKFont skFont, string text, float widthFactor, in MeasureOptions measure)
    {
        if (text.IndexOf('\t') < 0)
        {
            return MeasurePathSpanWidth(skFont, text, widthFactor, measure.AllowFallback);
        }

        float cursorX = 0f;
        float defaultTab = skFont.Size * 4f;
        int segStart = 0;
        for (int k = 0; k <= text.Length; k++)
        {
            if (k == text.Length || text[k] == '\t')
            {
                if (k > segStart)
                {
                    cursorX += MeasurePathSpanWidth(skFont, text.Substring(segStart, k - segStart), widthFactor, measure.AllowFallback);
                }

                if (k < text.Length)
                {
                    cursorX = ComputeNextTabStop(cursorX, measure.Tabs.FirstTabOffset, measure.Tabs.TabStops, defaultTab);
                }

                segStart = k + 1;
            }
        }

        return cursorX;
    }

    private static float MeasurePathSpanWidth(SKFont skFont, string text, float widthFactor, bool allowFallback)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0f;
        }

        if (allowFallback && !AsciiGlyphMetricsCache.IsPureAscii(text.AsSpan()))
        {
            var runs = TextFallbackResolver.SegmentFallbackRuns(skFont, text.AsSpan());
            if (runs is not null)
            {
                float runTotal = 0f;
                for (int r = 0; r < runs.Count; r++)
                {
                    var (start, length, tf) = runs[r];
                    string sub = text.Substring(start, length);
                    if (ReferenceEquals(tf, skFont.Typeface))
                    {
                        runTotal += MeasurePathSpanWidthSingleFont(skFont, sub, widthFactor);
                    }
                    else
                    {
                        using var fbFont = TextFallbackResolver.CreateDerivedFont(skFont, tf);
                        runTotal += MeasurePathSpanWidthSingleFont(fbFont, sub, widthFactor);
                    }
                }
                return runTotal;
            }
        }

        return MeasurePathSpanWidthSingleFont(skFont, text, widthFactor);
    }

    private static float MeasurePathSpanWidthSingleFont(SKFont skFont, string text, float widthFactor)
    {
        var typeface = skFont.Typeface;
        if (!TrueTypeKerningCache.HasKerning(typeface) || text.Length <= 1)
        {
            return skFont.MeasureText(text) * widthFactor;
        }

        var glyphs = skFont.GetGlyphs(text);
        var widths = skFont.GetGlyphWidths(glyphs);
        float total = 0f;
        float emSize = skFont.Size;
        var kernMap = TrueTypeKerningCache.GetMap(typeface);
        for (int i = 0; i < glyphs.Length; i++)
        {
            if (i > 0)
            {
                total += kernMap.GetPixels(glyphs[i - 1], glyphs[i], emSize);
            }
            total += widths[i] * widthFactor;
        }

        return total;
    }

    private static float MeasurePathGlyphsWidth(
        SKTypeface? typeface,
        ushort[] glyphs,
        float[] widths,
        float emSize,
        float widthFactor,
        bool hasKerning)
    {
        var kernMap = hasKerning ? TrueTypeKerningCache.GetMap(typeface) : TrueTypeKerningCache.KerningMap.Empty;
        float total = 0f;
        for (int i = 0; i < glyphs.Length; i++)
        {
            if (hasKerning && i > 0)
            {
                total += kernMap.GetPixels(glyphs[i - 1], glyphs[i], emSize);
            }
            total += widths[i] * widthFactor;
        }

        return total;
    }

    private static float AppendSpacedTextPath(
        in PathLineContext ctx,
        string text,
        SKPoint origin,
        in GlyphCache cached)
    {
        if (ctx.Measure.AllowFallback && cached.Glyphs is null && !AsciiGlyphMetricsCache.IsPureAscii(text.AsSpan()))
        {
            var runs = TextFallbackResolver.SegmentFallbackRuns(ctx.SkFont, text.AsSpan());
            if (runs is not null)
            {
                float cx = origin.X;
                GlyphCache noCache = default;
                for (int r = 0; r < runs.Count; r++)
                {
                    var (start, length, tf) = runs[r];
                    string sub = text.Substring(start, length);
                    if (ReferenceEquals(tf, ctx.SkFont.Typeface))
                    {
                        cx += AppendSpacedTextPathSingleFont(ctx.SkFont, sub, new SKPoint(cx, origin.Y), ctx.WidthFactor, ctx.Target, in noCache);
                    }
                    else
                    {
                        using var fbFont = TextFallbackResolver.CreateDerivedFont(ctx.SkFont, tf);
                        cx += AppendSpacedTextPathSingleFont(fbFont, sub, new SKPoint(cx, origin.Y), ctx.WidthFactor, ctx.Target, in noCache);
                    }
                }
                return cx - origin.X;
            }
        }

        return AppendSpacedTextPathSingleFont(ctx.SkFont, text, origin, ctx.WidthFactor, ctx.Target, in cached);
    }

    private static float AppendSpacedTextPathSingleFont(
        SKFont skFont,
        string text,
        SKPoint origin,
        float widthFactor,
        in PathTarget target,
        in GlyphCache cached)
    {
        var typeface = skFont.Typeface;
        var kernMap = text.Length > 1 ? TrueTypeKerningCache.GetMap(typeface) : TrueTypeKerningCache.KerningMap.Empty;
        bool hasKerning = !kernMap.IsEmpty;
        if (!hasKerning && (MathF.Abs(widthFactor - 1f) < 0.001f || text.Length <= 1))
        {
            using var textPath = skFont.GetTextPath(text, origin);
            PathGeometryHelper.AppendSKPath(textPath, target.Points, target.Types, connectFirstFigure: false, 0f, 0f, target.PtsBuf);
            return skFont.MeasureText(text) * widthFactor;
        }

        var glyphs = cached.Glyphs ?? skFont.GetGlyphs(text);
        var widths = cached.Widths ?? skFont.GetGlyphWidths(glyphs);
        float cursorX = origin.X;
        float emSize = skFont.Size;
        for (int i = 0; i < glyphs.Length; i++)
        {
            if (hasKerning && i > 0)
            {
                cursorX += kernMap.GetPixels(glyphs[i - 1], glyphs[i], emSize);
            }

            using var gp = skFont.GetGlyphPath(glyphs[i]);
            if (gp is not null && !gp.IsEmpty)
            {
                PathGeometryHelper.AppendSKPath(gp, target.Points, target.Types, connectFirstFigure: false, cursorX, origin.Y, target.PtsBuf);
            }

            cursorX += widths[i] * widthFactor;
        }

        return cursorX - origin.X;
    }

    private enum GridFitAdvanceMode : byte
    {
        PureGdi,
        ClearTypeRoundEach,
        ClearTypeRoundSpace,
        FixedPitchHybrid,
        ClearTypeHybrid,
    }

    private static GridFitAdvanceMode ResolveGridFitAdvanceMode(
        bool useGridFit,
        bool isClearTypeHint,
        bool isFixedPitch,
        bool isBold,
        float exactPixelSize,
        float snappedPixelSize)
    {
        if (!useGridFit)
        {
            return GridFitAdvanceMode.PureGdi;
        }

        if (isFixedPitch)
        {
            return GridFitAdvanceMode.FixedPitchHybrid;
        }

        if (isClearTypeHint)
        {
            return !isBold && exactPixelSize > snappedPixelSize + 0.25f
                ? GridFitAdvanceMode.ClearTypeRoundSpace
                : GridFitAdvanceMode.ClearTypeRoundEach;
        }

        return GridFitAdvanceMode.PureGdi;
    }

    private static bool ContainsComplexScriptOrSymbol(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] >= 0x0370)
            {
                return true;
            }
        }

        return false;
    }

    private static void DrawLineWithDecorations(in LineDrawContext ctx, LayoutLine line, float x, float baselineY)
    {
        float[]? glyphXs = null;
        float renderedWidth = DrawLineText(in ctx, line, x, baselineY, ref glyphXs);
        DrawLineDecorations(in ctx, line, x, baselineY, renderedWidth, glyphXs);
    }

    private static float DrawLineText(in LineDrawContext ctx, LayoutLine line, float x, float baselineY, ref float[]? glyphXs)
    {
        if (line.Text.IndexOf('\t') >= 0)
        {
            return DrawTabbedLine(in ctx, line.Text, x, baselineY);
        }

        if (line.Text.Length > 0 && ctx.Measure.AllowFallback && !AsciiGlyphMetricsCache.IsPureAscii(line.Text.AsSpan())
            && TextFallbackResolver.SegmentFallbackRuns(ctx.SkFont, line.Text.AsSpan()) is { } fallbackRuns)
        {
            return DrawFallbackRuns(in ctx, line.Text, fallbackRuns, new SKPoint(x, baselineY));
        }

        if (ctx.UseGridFit && line.Text.Length > 0)
        {
            return DrawGridFitLine(in ctx, line, x, baselineY, ref glyphXs);
        }

        if ((ctx.ForceLinearAdvances || MathF.Abs(ctx.GridFit.DrawWidthFactor - 1f) > 0.001f)
            && line.Text.Length > 0 && IsSimpleLatin(line.Text))
        {
            return DrawLinearAdvancesLine(in ctx, line.Text, x, baselineY, out glyphXs);
        }

        DrawTextWithClearTypeFallback(ctx.Target, line.Text, new SKPoint(x, baselineY), ctx.SkFont);
        return ctx.SkFont.MeasureText(line.Text);
    }

    private static void DrawBlobWithClearTypeFallback(
        in DrawTarget target,
        SKTextBlob? blob,
        SKPoint origin,
        SKRect? precomputedBounds,
        SKFont skFont)
    {
        if (blob is not null && !ClearTypeTextBlender.TryDrawBlob(
                target.Canvas,
                blob,
                origin,
                precomputedBounds,
                skFont,
                target.Paint,
                in target.FastContext))
        {
            target.Canvas.DrawText(blob, origin.X, origin.Y, target.Paint);
        }
    }

    private static void DrawTextWithClearTypeFallback(in DrawTarget target, string text, SKPoint origin, SKFont skFont)
    {
        if (!ClearTypeTextBlender.TryDrawText(
                target.Canvas,
                text,
                origin,
                skFont,
                target.Paint,
                in target.FastContext))
        {
            target.Canvas.DrawText(text, origin.X, origin.Y, SKTextAlign.Left, skFont, target.Paint);
        }
    }

    private static float DrawGridFitLine(in LineDrawContext ctx, LayoutLine line, float x, float baselineY, ref float[]? glyphXs)
    {
        float snappedX = MathF.Floor(x + 0.5f);
        var origin = new SKPoint(snappedX, baselineY);
        bool canCacheBlob = ctx.CacheableRenderFont
            && line.HotkeyFlags is null
            && SkiaTextBlobCache.CanCache(line.Text);
        SkiaTextBlobCache.BlobKey blobKey = default;
        if (canCacheBlob)
        {
            blobKey = SkiaTextBlobCache.CreateKey(
                line.Text,
                (int)ctx.GridFit.AdvanceMode,
                ctx.GridFit.DrawWidthFactor,
                ctx.GridFit.ExactPixelSize);
            if (SkiaTextBlobCache.TryGet(ctx.SkFont, blobKey, out SkiaTextBlobCache.Entry? cached) && cached is not null)
            {
                DrawBlobWithClearTypeFallback(ctx.Target, cached.Blob, origin, cached.Bounds, ctx.SkFont);
                return cached.RenderedWidth;
            }
        }

        SKTextBlobBuilder builder = t_blobBuilder ??= new SKTextBlobBuilder();
        if (line.HotkeyFlags is null
            && line.Text.Length <= 128
            && AsciiGlyphMetricsCache.IsPureAscii(line.Text.AsSpan())
            && AsciiGlyphMetricsCache.GetOrCreate(ctx.GridFit.GdiMetricsFont, ctx.GridFit.LinearMetricsFont) is { } asciiCache)
        {
            int len = line.Text.Length;
            Span<ushort> glyphs = stackalloc ushort[len];
            Span<float> xs = stackalloc float[len];
            float renderedWidth = ComputeAsciiHybridPositions(asciiCache, line.Text.AsSpan(), 0f, ctx.GridFit, glyphs, xs);
            builder.AddHorizontalRun(glyphs, ctx.SkFont, xs, 0f);
            return DrawAndMaybeCacheGridFitBlob(in ctx, builder.Build(), origin, renderedWidth, canCacheBlob, blobKey);
        }

        ushort[] allGlyphs = ctx.SkFont.GetGlyphs(line.Text);
        if (canCacheBlob)
        {
            float[] relXs = ComputeHybridGlyphPositions(ctx.GridFit, line.Text, allGlyphs, 0f);
            builder.AddHorizontalRun(allGlyphs, ctx.SkFont, relXs.AsSpan(0, allGlyphs.Length), 0f);
            float relWidth = relXs[allGlyphs.Length] - relXs[0];
            return DrawAndMaybeCacheGridFitBlob(in ctx, builder.Build(), origin, relWidth, canCacheBlob: true, blobKey);
        }

        glyphXs = ComputeHybridGlyphPositions(ctx.GridFit, line.Text, allGlyphs, snappedX);
        builder.AddHorizontalRun(allGlyphs, ctx.SkFont, glyphXs.AsSpan(0, allGlyphs.Length), baselineY);
        using SKTextBlob? builtBlob = builder.Build();
        DrawBlobWithClearTypeFallback(ctx.Target, builtBlob, SKPoint.Empty, precomputedBounds: null, ctx.SkFont);
        return glyphXs[allGlyphs.Length] - glyphXs[0];
    }

    private static float DrawAndMaybeCacheGridFitBlob(
        in LineDrawContext ctx,
        SKTextBlob? builtBlob,
        SKPoint origin,
        float renderedWidth,
        bool canCacheBlob,
        SkiaTextBlobCache.BlobKey blobKey)
    {
        if (!canCacheBlob)
        {
            using (builtBlob)
            {
                DrawBlobWithClearTypeFallback(ctx.Target, builtBlob, origin, precomputedBounds: null, ctx.SkFont);
            }

            return renderedWidth;
        }

        SkiaTextBlobCache.Entry entry = SkiaTextBlobCache.StoreOrWrap(
            ctx.SkFont,
            blobKey,
            builtBlob,
            renderedWidth,
            out bool cachedInTable);
        try
        {
            DrawBlobWithClearTypeFallback(ctx.Target, entry.Blob, origin, entry.Bounds, ctx.SkFont);
            return entry.RenderedWidth;
        }
        finally
        {
            if (!cachedInTable)
            {
                entry.Blob?.Dispose();
            }
        }
    }

    private static float DrawLinearAdvancesLine(in LineDrawContext ctx, string text, float x, float baselineY, out float[] glyphXs)
    {
        ushort[] glyphs = ctx.SkFont.GetGlyphs(text);
        float[] linWidths = ctx.GridFit.LinearMetricsFont.GetGlyphWidths(glyphs);
        glyphXs = new float[glyphs.Length + 1];
        float cx = x;
        for (int i = 0; i < glyphs.Length; i++)
        {
            glyphXs[i] = cx;
            cx += linWidths[i] * ctx.GridFit.DrawWidthFactor;
        }

        glyphXs[glyphs.Length] = cx;
        SKTextBlobBuilder builder = t_blobBuilder ??= new SKTextBlobBuilder();
        builder.AddHorizontalRun(glyphs, ctx.SkFont, glyphXs.AsSpan(0, glyphs.Length), baselineY);
        using SKTextBlob? blob = builder.Build();
        DrawBlobWithClearTypeFallback(ctx.Target, blob, SKPoint.Empty, precomputedBounds: null, ctx.SkFont);
        return cx - x;
    }

    private static void DrawLineDecorations(
        in LineDrawContext ctx,
        LayoutLine line,
        float x,
        float baselineY,
        float renderedWidth,
        float[]? glyphXs)
    {
        if (!ctx.Font.Underline && line.HotkeyFlags is null && !ctx.Font.Strikeout)
        {
            return;
        }

        float underlineThickness = MathF.Max(1f, MathF.Round(ctx.Metrics.UnderlineThickness ?? (ctx.SkFont.Size * 0.08f)));
        float rawUnderlineOffset = ctx.Metrics.UnderlinePosition ?? MathF.Max(1f, ctx.SkFont.Size * 0.14f);
        float underlineY = underlineThickness >= 2f
            ? MathF.Floor(baselineY + rawUnderlineOffset)
            : MathF.Round(baselineY + rawUnderlineOffset);

        SKPaint paint = ctx.Target.Paint;
        bool prevAntialias = paint.IsAntialias;
        paint.IsAntialias = false;

        try
        {
            if (ctx.Font.Underline && renderedWidth > 0f)
            {
                ctx.Target.Canvas.DrawRect(MathF.Floor(x + 0.5f), underlineY, MathF.Round(renderedWidth), underlineThickness, paint);
            }
            else if (line.HotkeyFlags is not null)
            {
                DrawHotkeyUnderlines(in ctx, line, new SKPoint(x, underlineY), underlineThickness, glyphXs);
            }

            if (ctx.Font.Strikeout && renderedWidth > 0f)
            {
                float strikeY = MathF.Round(baselineY + (ctx.Metrics.StrikeoutPosition ?? (-ctx.SkFont.Size * 0.3f)));
                float strikeThickness = MathF.Max(1f, MathF.Round(ctx.Metrics.StrikeoutThickness ?? underlineThickness));
                ctx.Target.Canvas.DrawRect(MathF.Floor(x + 0.5f), strikeY, MathF.Round(renderedWidth), strikeThickness, paint);
            }
        }
        finally
        {
            paint.IsAntialias = prevAntialias;
        }
    }

    private static void DrawHotkeyUnderlines(
        in LineDrawContext ctx,
        LayoutLine line,
        SKPoint origin,
        float underlineThickness,
        float[]? glyphXs)
    {
        bool[] flags = line.HotkeyFlags!;
        int len = Math.Min(flags.Length, line.Text.Length);
        int k = 0;
        while (k < len)
        {
            if (!flags[k])
            {
                k++;
                continue;
            }

            int runStart = k;
            while (k < len && flags[k])
            {
                k++;
            }

            float startX;
            float endX;
            if (glyphXs is not null && k < glyphXs.Length)
            {
                startX = glyphXs[runStart];
                endX = glyphXs[k];
            }
            else
            {
                startX = origin.X + (runStart > 0 ? ctx.SkFont.MeasureText(line.Text.AsSpan(0, runStart)) : 0f);
                endX = origin.X + ctx.SkFont.MeasureText(line.Text.AsSpan(0, k));
            }

            float runW = MathF.Max(1f, MathF.Round(endX - startX));
            ctx.Target.Canvas.DrawRect(MathF.Floor(startX + 0.5f), origin.Y, runW, underlineThickness, ctx.Target.Paint);
        }
    }

    private static float DrawFallbackRuns(
        in LineDrawContext ctx,
        string text,
        List<(int Start, int Length, SKTypeface Typeface)> runs,
        SKPoint origin)
    {
        float cx = ctx.UseGridFit ? MathF.Floor(origin.X + 0.5f) : origin.X;
        float startX = cx;
        float widthScale = ctx.UseGridFit ? 1f : ctx.GridFit.DrawWidthFactor;

        for (int r = 0; r < runs.Count; r++)
        {
            var (start, length, tf) = runs[r];
            string sub = text.Substring(start, length);
            cx += DrawSingleFallbackRun(ctx.Target, ctx.SkFont, tf, sub, new SKPoint(cx, origin.Y), widthScale);
        }

        return cx - startX;
    }

    private static float DrawSingleFallbackRun(
        in DrawTarget target,
        SKFont primaryFont,
        SKTypeface runTypeface,
        string sub,
        SKPoint origin,
        float widthScale)
    {
        if (ReferenceEquals(runTypeface, primaryFont.Typeface))
        {
            DrawTextWithClearTypeFallback(in target, sub, origin, primaryFont);
            return primaryFont.MeasureText(sub) * widthScale;
        }

        using SKFont fbFont = TextFallbackResolver.CreateDerivedFont(primaryFont, runTypeface);
        DrawTextWithClearTypeFallback(in target, sub, origin, fbFont);
        return fbFont.MeasureText(sub) * widthScale;
    }

    private static float ComputeNextTabStop(float currentX, float firstTabOffset, float[]? tabStops, float defaultTabStep)
    {
        if (tabStops is { Length: > 0 })
        {
            float pos = firstTabOffset;
            float lastPositive = 0f;
            for (int i = 0; i < tabStops.Length; i++)
            {
                float step = tabStops[i];
                if (step > 0f)
                {
                    lastPositive = step;
                    pos += step;
                    if (pos > currentX + 0.01f)
                    {
                        return pos;
                    }
                }
            }

            if (lastPositive > 0f)
            {
                float extra = MathF.Floor((currentX - pos) / lastPositive) + 1f;
                return pos + extra * lastPositive;
            }
        }

        float fallback = MathF.Max(1f, defaultTabStep);
        return (MathF.Floor(currentX / fallback) + 1f) * fallback;
    }

    private static float DrawTabbedLine(in LineDrawContext ctx, string text, float x, float baselineY)
    {
        float cursorX = 0f;
        float defaultTab = ctx.SkFont.Size * 4f;
        int segStart = 0;
        SKTextBlobBuilder builder = t_blobBuilder ??= new SKTextBlobBuilder();
        Span<ushort> asciiGlyphsBuf = stackalloc ushort[128];
        Span<float> asciiXsBuf = stackalloc float[128];

        for (int k = 0; k <= text.Length; k++)
        {
            if (k != text.Length && text[k] != '\t')
            {
                continue;
            }

            if (k > segStart)
            {
                string seg = text.Substring(segStart, k - segStart);
                bool followedByTab = k < text.Length;
                cursorX += DrawTabSegment(in ctx, seg, new SKPoint(x + cursorX, baselineY), followedByTab, builder, asciiGlyphsBuf, asciiXsBuf);
            }

            if (k < text.Length)
            {
                cursorX = ComputeNextTabStop(cursorX, ctx.Measure.Tabs.FirstTabOffset, ctx.Measure.Tabs.TabStops, defaultTab);
            }

            segStart = k + 1;
        }

        return cursorX;
    }

    private static float DrawTabSegment(
        in LineDrawContext ctx,
        string seg,
        SKPoint origin,
        bool followedByTab,
        SKTextBlobBuilder builder,
        Span<ushort> asciiGlyphsBuf,
        Span<float> asciiXsBuf)
    {
        if (ctx.Measure.AllowFallback && !AsciiGlyphMetricsCache.IsPureAscii(seg.AsSpan())
            && TextFallbackResolver.SegmentFallbackRuns(ctx.SkFont, seg.AsSpan()) is { } fbRuns)
        {
            return DrawFallbackRuns(in ctx, seg, fbRuns, origin);
        }

        if (!ctx.UseGridFit)
        {
            DrawTextWithClearTypeFallback(ctx.Target, seg, origin, ctx.SkFont);
            return ctx.SkFont.MeasureText(seg) * ctx.GridFit.DrawWidthFactor;
        }

        float segTolerance = followedByTab ? 0f : ctx.GridFit.ExactPixelSize;
        var segGridFit = new GridFitSpec(
            ctx.GridFit.GdiMetricsFont,
            ctx.GridFit.LinearMetricsFont,
            ctx.GridFit.AdvanceMode,
            ctx.GridFit.DrawWidthFactor,
            segTolerance);
        float snappedX = MathF.Floor(origin.X + 0.5f);

        if (seg.Length <= 128
            && AsciiGlyphMetricsCache.IsPureAscii(seg.AsSpan())
            && AsciiGlyphMetricsCache.GetOrCreate(segGridFit.GdiMetricsFont, segGridFit.LinearMetricsFont) is { } asciiCache)
        {
            Span<ushort> glyphs = asciiGlyphsBuf[..seg.Length];
            Span<float> xs = asciiXsBuf[..seg.Length];
            float endX = ComputeAsciiHybridPositions(asciiCache, seg.AsSpan(), snappedX, in segGridFit, glyphs, xs);
            builder.AddHorizontalRun(glyphs, ctx.SkFont, xs, origin.Y);
            using SKTextBlob? blob = builder.Build();
            DrawBlobWithClearTypeFallback(ctx.Target, blob, SKPoint.Empty, precomputedBounds: null, ctx.SkFont);
            return endX - snappedX;
        }

        ushort[] allGlyphs = ctx.SkFont.GetGlyphs(seg);
        float[] allXs = ComputeHybridGlyphPositions(in segGridFit, seg, allGlyphs, snappedX);
        builder.AddHorizontalRun(allGlyphs, ctx.SkFont, allXs.AsSpan(0, allGlyphs.Length), origin.Y);
        using SKTextBlob? builtBlob = builder.Build();
        DrawBlobWithClearTypeFallback(ctx.Target, builtBlob, SKPoint.Empty, precomputedBounds: null, ctx.SkFont);
        return allXs[allGlyphs.Length] - allXs[0];
    }

    private static float MeasurePrefixWidth(
        in GridFitSpec spec,
        SKFont skFont,
        string lineText,
        int length,
        bool gridFitLine,
        bool useGridFit,
        in MeasureOptions measure)
    {
        if (length <= 0)
        {
            return 0f;
        }

        if (!gridFitLine)
        {
            string sub = length == lineText.Length ? lineText : lineText[..length];
            if (!useGridFit && MathF.Abs(spec.DrawWidthFactor - 1f) > 0.001f)
            {
                return MeasureScaledLinearWidth(spec.LinearMetricsFont, sub, spec.DrawWidthFactor, in measure);
            }

            var trailingMeasure = new MeasureOptions(measureTrailingSpaces: true, measure.AllowFallback, measure.Tabs);
            return MeasureSpanWidth(skFont, sub.AsSpan(), null, 0, in trailingMeasure);
        }

        if (lineText.IndexOf('\t') >= 0)
        {
            string prefix = length == lineText.Length ? lineText : lineText[..length];
            return MeasureGridFitWidth(in spec, prefix, in measure);
        }

        return MeasureGridFitPrefixNoTabs(in spec, skFont, lineText, length, in measure);
    }

    private static float MeasureGridFitPrefixNoTabs(
        in GridFitSpec spec,
        SKFont skFont,
        string lineText,
        int length,
        in MeasureOptions measure)
    {
        if (measure.AllowFallback && !AsciiGlyphMetricsCache.IsPureAscii(lineText.AsSpan())
            && TextFallbackResolver.SegmentFallbackRuns(skFont, lineText.AsSpan()) is not null)
        {
            string sub = length == lineText.Length ? lineText : lineText[..length];
            var trailingMeasure = new MeasureOptions(measureTrailingSpaces: true, allowFallback: true, measure.Tabs);
            return MeasureSpanWidth(skFont, sub.AsSpan(), null, 0, in trailingMeasure);
        }

        if (lineText.Length <= 256
            && AsciiGlyphMetricsCache.IsPureAscii(lineText.AsSpan())
            && AsciiGlyphMetricsCache.GetOrCreate(spec.GdiMetricsFont, spec.LinearMetricsFont) is { } asciiCache)
        {
            Span<ushort> glyphs = stackalloc ushort[lineText.Length];
            Span<float> xs = stackalloc float[lineText.Length];
            float endX = ComputeAsciiHybridPositions(asciiCache, lineText.AsSpan(), 0f, in spec, glyphs, xs);
            return length < lineText.Length ? xs[length] : endX;
        }

        ushort[] allGlyphs = spec.GdiMetricsFont.GetGlyphs(lineText);
        float[] allXs = ComputeHybridGlyphPositions(in spec, lineText, allGlyphs, 0f);
        return length < allXs.Length ? allXs[length] : allXs[^1];
    }

    private static float MeasureGridFitWidth(in GridFitSpec spec, string text, in MeasureOptions measure)
    {
        if (text.IndexOf('\t') >= 0)
        {
            return MeasureTabbedGridFitWidth(in spec, text, in measure);
        }

        if (measure.AllowFallback && !AsciiGlyphMetricsCache.IsPureAscii(text.AsSpan())
            && TextFallbackResolver.SegmentFallbackRuns(spec.GdiMetricsFont, text.AsSpan()) is not null)
        {
            var trailingMeasure = new MeasureOptions(measureTrailingSpaces: true, allowFallback: true, measure.Tabs);
            return MeasureSpanWidth(spec.GdiMetricsFont, text.AsSpan(), null, 0, in trailingMeasure);
        }

        if (AsciiGlyphMetricsCache.IsPureAscii(text.AsSpan())
            && AsciiGlyphMetricsCache.GetOrCreate(spec.GdiMetricsFont, spec.LinearMetricsFont) is { } asciiCache)
        {
            return MeasureAsciiHybridWidth(asciiCache, text.AsSpan(), in spec);
        }

        ushort[] glyphs = spec.GdiMetricsFont.GetGlyphs(text);
        float[] xs = ComputeHybridGlyphPositions(in spec, text, glyphs, 0f);
        return xs[glyphs.Length];
    }

    private static float MeasureTabbedGridFitWidth(in GridFitSpec spec, string text, in MeasureOptions measure)
    {
        float cursorX = 0f;
        float defaultTab = spec.GdiMetricsFont.Size * 4f;
        int segStart = 0;
        var segMeasure = new MeasureOptions(measureTrailingSpaces: true, measure.AllowFallback, new TabSpec(0f, null));

        for (int k = 0; k <= text.Length; k++)
        {
            if (k != text.Length && text[k] != '\t')
            {
                continue;
            }

            if (k > segStart)
            {
                float segTolerance = k < text.Length ? 0f : spec.ExactPixelSize;
                var segSpec = new GridFitSpec(spec.GdiMetricsFont, spec.LinearMetricsFont, spec.AdvanceMode, spec.DrawWidthFactor, segTolerance);
                cursorX += MeasureGridFitWidth(in segSpec, text.Substring(segStart, k - segStart), in segMeasure);
            }

            if (k < text.Length)
            {
                cursorX = ComputeNextTabStop(cursorX, measure.Tabs.FirstTabOffset, measure.Tabs.TabStops, defaultTab);
            }

            segStart = k + 1;
        }

        return cursorX;
    }

    private const float EllipsisExactToleranceSentinel = -2f;

    private static (int SpaceExtra, int CharExtra) ComputeReconciliationBudget(
        float idealTotal,
        float deviceTotal,
        float tolerancePx,
        int spaceCount,
        float baseSpaceWidth,
        bool allowZeroSpaceCharExtra)
    {
        bool isEllipsisExact = MathF.Abs(tolerancePx - EllipsisExactToleranceSentinel) < 1e-6f;
        if (tolerancePx < 0f && !isEllipsisExact)
        {
            return (0, 0);
        }

        // GDI+ allows up to tolerancePx (1.0 em normally, 0 for segments preceding a tab stop or ellipsis-trimmed lines)
        // of device-vs-ideal shrinkage before expanding spaces.
        float effectiveTolerance = isEllipsisExact ? 0f : tolerancePx;
        float excess = (idealTotal - deviceTotal) - effectiveTolerance;
        if (excess <= 0f)
        {
            return (0, 0);
        }

        int totalExtra = MathF.Abs(effectiveTolerance) < 1e-6f
            ? (int)MathF.Round(excess)
            : (int)MathF.Ceiling(excess);
        if (totalExtra <= 0)
        {
            return (0, 0);
        }

        if (spaceCount > 0)
        {
            int maxPerSpace = Math.Max(5, (int)MathF.Ceiling(baseSpaceWidth) + 1);
            int spaceExtra = Math.Min(totalExtra, spaceCount * maxPerSpace);
            return (spaceExtra, totalExtra - spaceExtra);
        }

        return isEllipsisExact && allowZeroSpaceCharExtra ? (0, totalExtra) : (0, 0);
    }

    private static bool IsPureOrClearTypeRoundMode(GridFitAdvanceMode mode)
        => mode is GridFitAdvanceMode.PureGdi or GridFitAdvanceMode.ClearTypeRoundEach or GridFitAdvanceMode.ClearTypeRoundSpace;

    private static float MeasureAsciiHybridWidth(AsciiGlyphMetricsCache cache, ReadOnlySpan<char> text, in GridFitSpec spec)
    {
        if (IsPureOrClearTypeRoundMode(spec.AdvanceMode))
        {
            return MeasureAsciiGridFitWidth(cache, text, in spec);
        }

        if (spec.AdvanceMode == GridFitAdvanceMode.FixedPitchHybrid)
        {
            return MeasureAsciiFixedPitchWidth(cache.LinearWidths, text, spec.DrawWidthFactor);
        }

        return MeasureAsciiClearTypeHybridWidth(cache, text, spec.DrawWidthFactor);
    }

    private static float MeasureAsciiGridFitWidth(AsciiGlyphMetricsCache cache, ReadOnlySpan<char> text, in GridFitSpec spec)
    {
        float cx = 0f;
        float idealX = 0f;
        float[] gdiWidths = cache.GdiWidths;
        float[] linWidths = cache.LinearWidths;
        bool roundEach = spec.AdvanceMode == GridFitAdvanceMode.ClearTypeRoundEach;
        bool roundSpaceOnly = spec.AdvanceMode == GridFitAdvanceMode.ClearTypeRoundSpace;
        int spaceCount = 0;
        float baseSpaceW = (roundEach || roundSpaceOnly) ? MathF.Floor(gdiWidths[' '] + 0.5f) : gdiWidths[' '];

        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            cx += roundEach || (roundSpaceOnly && ch == ' ')
                ? MathF.Floor(gdiWidths[ch] + 0.5f)
                : gdiWidths[ch];
            idealX += linWidths[ch];
            if (ch == ' ')
            {
                spaceCount++;
            }
        }

        var (spaceExtra, charExtra) = ComputeReconciliationBudget(
            idealX * spec.DrawWidthFactor,
            cx,
            spec.ExactPixelSize,
            spaceCount,
            baseSpaceW,
            spec.AdvanceMode == GridFitAdvanceMode.PureGdi);
        return cx + spaceExtra + charExtra;
    }

    private static float MeasureAsciiFixedPitchWidth(float[] linWidths, ReadOnlySpan<char> text, float drawWidthFactor)
    {
        float cx = 0f;
        float idealX = 0f;
        for (int i = 0; i < text.Length; i++)
        {
            idealX += linWidths[text[i]] * drawWidthFactor;
            cx = MathF.Floor(idealX + 0.5f);
        }

        return cx;
    }

    private static float MeasureAsciiClearTypeHybridWidth(AsciiGlyphMetricsCache cache, ReadOnlySpan<char> text, float drawWidthFactor)
    {
        const float Threshold = 1.5f;
        float cx = 0f;
        float idealX = 0f;
        float[] gdiWidths = cache.GdiWidths;
        float[] linWidths = cache.LinearWidths;

        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            idealX += linWidths[ch] * drawWidthFactor;
            cx = AdvanceClearTypeHybridCursor(cx, idealX, gdiWidths[ch], ch == ' ', Threshold);
        }

        return cx;
    }

    private static float AdvanceClearTypeHybridCursor(float cx, float idealX, float gdiWidth, bool isSpace, float threshold)
    {
        if (isSpace)
        {
            return MathF.Floor(idealX + 0.5f);
        }

        cx += gdiWidth;
        float err = idealX - cx;
        if (err >= threshold)
        {
            return cx + 1f;
        }

        if (err <= -threshold)
        {
            return cx - 1f;
        }

        return cx;
    }

    private static float ComputeAsciiHybridPositions(
        AsciiGlyphMetricsCache cache,
        ReadOnlySpan<char> text,
        float startX,
        in GridFitSpec spec,
        Span<ushort> glyphsOut,
        Span<float> xsOut)
    {
        if (IsPureOrClearTypeRoundMode(spec.AdvanceMode))
        {
            return ComputeAsciiGridFitPositions(cache, text, startX, in spec, glyphsOut, xsOut);
        }

        if (spec.AdvanceMode == GridFitAdvanceMode.FixedPitchHybrid)
        {
            return ComputeAsciiFixedPitchPositions(cache, text, startX, spec.DrawWidthFactor, glyphsOut, xsOut);
        }

        return ComputeAsciiClearTypeHybridPositions(cache, text, startX, spec.DrawWidthFactor, glyphsOut, xsOut);
    }

    private static float ComputeAsciiGridFitPositions(
        AsciiGlyphMetricsCache cache,
        ReadOnlySpan<char> text,
        float startX,
        in GridFitSpec spec,
        Span<ushort> glyphsOut,
        Span<float> xsOut)
    {
        float cx = startX;
        ushort[] cachedGlyphs = cache.Glyphs;
        float[] gdiWidths = cache.GdiWidths;
        float[] linWidths = cache.LinearWidths;
        bool roundEach = spec.AdvanceMode == GridFitAdvanceMode.ClearTypeRoundEach;
        bool roundSpaceOnly = spec.AdvanceMode == GridFitAdvanceMode.ClearTypeRoundSpace;
        float totDev = 0f;
        float totLin = 0f;
        int spaceCount = 0;
        float baseSpaceW = (roundEach || roundSpaceOnly) ? MathF.Floor(gdiWidths[' '] + 0.5f) : gdiWidths[' '];

        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            glyphsOut[i] = cachedGlyphs[ch];
            xsOut[i] = roundSpaceOnly ? MathF.Floor(cx + 0.5f) : cx;
            float gw = roundEach || (roundSpaceOnly && ch == ' ')
                ? MathF.Floor(gdiWidths[ch] + 0.5f)
                : gdiWidths[ch];
            cx += gw;
            totDev += gw;
            totLin += linWidths[ch];
            if (ch == ' ')
            {
                spaceCount++;
            }
        }

        var (spaceExtra, charExtra) = ComputeReconciliationBudget(
            totLin * spec.DrawWidthFactor,
            totDev,
            spec.ExactPixelSize,
            spaceCount,
            baseSpaceW,
            spec.AdvanceMode == GridFitAdvanceMode.PureGdi);
        if (spaceExtra == 0 && charExtra == 0)
        {
            return cx;
        }

        return cx + ApplyReconciliationShifts(xsOut, text, hasChars: true, spaceCount, spaceExtra, charExtra);
    }

    private static float ComputeAsciiFixedPitchPositions(
        AsciiGlyphMetricsCache cache,
        ReadOnlySpan<char> text,
        float startX,
        float drawWidthFactor,
        Span<ushort> glyphsOut,
        Span<float> xsOut)
    {
        float cx = startX;
        float idealX = startX;
        ushort[] cachedGlyphs = cache.Glyphs;
        float[] linWidths = cache.LinearWidths;

        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            glyphsOut[i] = cachedGlyphs[ch];
            xsOut[i] = cx;
            idealX += linWidths[ch] * drawWidthFactor;
            cx = MathF.Floor(idealX + 0.5f);
        }

        return cx;
    }

    private static float ComputeAsciiClearTypeHybridPositions(
        AsciiGlyphMetricsCache cache,
        ReadOnlySpan<char> text,
        float startX,
        float drawWidthFactor,
        Span<ushort> glyphsOut,
        Span<float> xsOut)
    {
        const float Threshold = 1.5f;
        float cx = startX;
        float idealX = startX;
        ushort[] cachedGlyphs = cache.Glyphs;
        float[] gdiWidths = cache.GdiWidths;
        float[] linWidths = cache.LinearWidths;

        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            glyphsOut[i] = cachedGlyphs[ch];
            xsOut[i] = cx;
            idealX += linWidths[ch] * drawWidthFactor;
            cx = AdvanceClearTypeHybridCursor(cx, idealX, gdiWidths[ch], ch == ' ', Threshold);
        }

        return cx;
    }

    private static float ApplyReconciliationShifts(
        Span<float> xs,
        ReadOnlySpan<char> text,
        bool hasChars,
        int spaceCount,
        int spaceExtra,
        int charExtra)
    {
        // GDI+ distributes reconciliation extra pixels with floor progression (deferring remainder to later spaces).
        float shift = 0f;
        int spIdx = 0;
        for (int i = 0; i < xs.Length; i++)
        {
            xs[i] += shift;
            if (spaceExtra > 0 && hasChars && text[i] == ' ')
            {
                int add = ((spIdx + 1) * spaceExtra) / spaceCount
                    - (spIdx * spaceExtra) / spaceCount;
                shift += add;
                spIdx++;
            }

            if (charExtra > 0 && i < charExtra)
            {
                shift += 1f;
            }
        }

        return shift;
    }

    private static float[] ComputeHybridGlyphPositions(in GridFitSpec spec, string text, ushort[] glyphs, float startX)
    {
        float[] gdiWidths = spec.GdiMetricsFont.GetGlyphWidths(glyphs);
        float[] linWidths = spec.LinearMetricsFont.GetGlyphWidths(glyphs);
        var xs = new float[glyphs.Length + 1];

        if (IsPureOrClearTypeRoundMode(spec.AdvanceMode))
        {
            ComputeGlyphGridFitPositions(in spec, text, gdiWidths, linWidths, startX, xs);
            return xs;
        }

        if (spec.AdvanceMode == GridFitAdvanceMode.FixedPitchHybrid)
        {
            ComputeGlyphFixedPitchPositions(linWidths, startX, spec.DrawWidthFactor, xs);
            return xs;
        }

        ComputeGlyphClearTypeHybridPositions(text, gdiWidths, linWidths, startX, spec.DrawWidthFactor, xs);
        return xs;
    }

    private static void ComputeGlyphGridFitPositions(
        in GridFitSpec spec,
        string text,
        float[] gdiWidths,
        float[] linWidths,
        float startX,
        float[] xs)
    {
        int count = gdiWidths.Length;
        bool hasChars = count == text.Length;
        bool roundEach = spec.AdvanceMode == GridFitAdvanceMode.ClearTypeRoundEach;
        bool roundSpaceOnly = spec.AdvanceMode == GridFitAdvanceMode.ClearTypeRoundSpace;
        float cx = startX;
        float totDev = 0f;
        float totLin = 0f;
        int spaceCount = 0;
        float baseSpaceW = 4f;

        for (int i = 0; i < count; i++)
        {
            xs[i] = roundSpaceOnly ? MathF.Floor(cx + 0.5f) : cx;
            bool isSpace = hasChars && text[i] == ' ';
            float gw = roundEach || (roundSpaceOnly && isSpace)
                ? MathF.Floor(gdiWidths[i] + 0.5f)
                : gdiWidths[i];
            cx += gw;
            totDev += gw;
            totLin += linWidths[i];
            if (isSpace)
            {
                baseSpaceW = gw;
                spaceCount++;
            }
        }

        xs[count] = cx;
        var (spaceExtra, charExtra) = ComputeReconciliationBudget(
            totLin * spec.DrawWidthFactor,
            totDev,
            spec.ExactPixelSize,
            spaceCount,
            baseSpaceW,
            spec.AdvanceMode == GridFitAdvanceMode.PureGdi);
        if (spaceExtra > 0 || charExtra > 0)
        {
            float shift = ApplyReconciliationShifts(xs.AsSpan(0, count), text.AsSpan(), hasChars, spaceCount, spaceExtra, charExtra);
            xs[count] = cx + shift;
        }
    }

    private static void ComputeGlyphFixedPitchPositions(float[] linWidths, float startX, float drawWidthFactor, float[] xs)
    {
        float cx = startX;
        float idealX = startX;
        for (int i = 0; i < linWidths.Length; i++)
        {
            xs[i] = cx;
            idealX += linWidths[i] * drawWidthFactor;
            cx = MathF.Floor(idealX + 0.5f);
        }

        xs[linWidths.Length] = cx;
    }

    private static void ComputeGlyphClearTypeHybridPositions(
        string text,
        float[] gdiWidths,
        float[] linWidths,
        float startX,
        float drawWidthFactor,
        float[] xs)
    {
        const float Threshold = 1.5f;
        int count = gdiWidths.Length;
        bool hasChars = count == text.Length;
        float cx = startX;
        float idealX = startX;

        for (int i = 0; i < count; i++)
        {
            xs[i] = cx;
            idealX += linWidths[i] * drawWidthFactor;
            cx = AdvanceClearTypeHybridCursor(cx, idealX, gdiWidths[i], hasChars && text[i] == ' ', Threshold);
        }

        xs[count] = cx;
    }

    private static float MeasureScaledLinearWidth(SKFont linearMetricsFont, string text, float drawWidthFactor, in MeasureOptions measure)
    {
        if (text.IndexOf('\t') >= 0)
        {
            float cursorX = 0f;
            float defaultTab = linearMetricsFont.Size * 4f;
            int segStart = 0;
            for (int k = 0; k <= text.Length; k++)
            {
                if (k == text.Length || text[k] == '\t')
                {
                    if (k > segStart)
                    {
                        cursorX += MeasureScaledLinearSpan(linearMetricsFont, text.AsSpan(segStart, k - segStart), drawWidthFactor, measure.AllowFallback);
                    }

                    if (k < text.Length)
                    {
                        cursorX = ComputeNextTabStop(cursorX, measure.Tabs.FirstTabOffset, measure.Tabs.TabStops, defaultTab);
                    }

                    segStart = k + 1;
                }
            }

            return cursorX;
        }

        return MeasureScaledLinearSpan(linearMetricsFont, text.AsSpan(), drawWidthFactor, measure.AllowFallback);
    }

    private static float MeasureScaledLinearSpan(SKFont linearMetricsFont, ReadOnlySpan<char> span, float drawWidthFactor, bool allowFallback)
    {
        if (span.IsEmpty)
        {
            return 0f;
        }

        if (allowFallback && !AsciiGlyphMetricsCache.IsPureAscii(span)
            && TextFallbackResolver.SegmentFallbackRuns(linearMetricsFont, span) is { } runs)
        {
            float total = 0f;
            for (int r = 0; r < runs.Count; r++)
            {
                var (start, length, tf) = runs[r];
                var sub = span.Slice(start, length);
                if (ReferenceEquals(tf, linearMetricsFont.Typeface))
                {
                    total += linearMetricsFont.MeasureText(sub) * drawWidthFactor;
                }
                else
                {
                    using var fbFont = TextFallbackResolver.CreateDerivedFont(linearMetricsFont, tf);
                    total += fbFont.MeasureText(sub) * drawWidthFactor;
                }
            }
            return total;
        }

        return linearMetricsFont.MeasureText(span) * drawWidthFactor;
    }

    private static bool ContainsRtlSpan(ReadOnlySpan<char> text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if ((c >= '\u0590' && c <= '\u08FF') || (c >= '\uFB1D' && c <= '\uFDFF') || (c >= '\uFE70' && c <= '\uFEFF'))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsSimpleLatin(string text) => IsSimpleLatinSpan(text.AsSpan());

    private static bool IsSimpleLatinSpan(ReadOnlySpan<char> text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c < 0x0250)
            {
                continue;
            }
            // Allow 1:1 non-complex scripts (Greek, Cyrillic, Latin Extended Additional,
            // General Punctuation such as em-dash/ellipsis, Currency such as Euro, Arrows/Math/Symbols).
            if ((c >= 0x0370 && c <= 0x052F)
                || (c >= 0x1E00 && c <= 0x20CF)
                || (c >= 0x2100 && c <= 0x22FF))
            {
                continue;
            }

            return false;
        }

        return true;
    }

    private static float ComputePrimaryStart(
        float origin,
        float span,
        float lineWidth,
        float horizontalInset,
        bool hasBound,
        StringAlignment alignment,
        bool isRtl)
    {
        var effective = alignment;
        if (isRtl)
        {
            effective = alignment switch
            {
                StringAlignment.Near => StringAlignment.Far,
                StringAlignment.Far => StringAlignment.Near,
                _ => StringAlignment.Center,
            };
        }

        if (hasBound)
        {
            return effective switch
            {
                StringAlignment.Center => origin + (span - lineWidth) * 0.5f,
                StringAlignment.Far => origin + span - horizontalInset - lineWidth,
                _ => origin + horizontalInset,
            };
        }

        return effective switch
        {
            StringAlignment.Center => origin - lineWidth * 0.5f,
            StringAlignment.Far => origin - horizontalInset - lineWidth,
            _ => origin + horizontalInset,
        };
    }

    private static float ComputeSecondaryStart(
        float origin,
        float span,
        float blockSize,
        bool hasBound,
        StringAlignment lineAlignment,
        bool reverseOrder)
    {
        var effective = lineAlignment;
        if (reverseOrder)
        {
            effective = lineAlignment switch
            {
                StringAlignment.Near => StringAlignment.Far,
                StringAlignment.Far => StringAlignment.Near,
                _ => StringAlignment.Center,
            };
        }

        if (hasBound)
        {
            return effective switch
            {
                StringAlignment.Center => origin + (span - blockSize) * 0.5f,
                StringAlignment.Far => origin + span - blockSize,
                _ => origin,
            };
        }

        return effective switch
        {
            StringAlignment.Center => origin - blockSize * 0.5f,
            StringAlignment.Far => origin - blockSize,
            _ => origin,
        };
    }

    private struct PreprocessState
    {
        public char[] Chars;
        public int[] Starts;
        public int[] Ends;
        public bool[]? Flags;
        public int OutLen;
        public bool HasAnyHotkey;
        public bool Remapped;
    }

    private static PreprocessedText PreprocessText(ReadOnlySpan<char> text, in LayoutOptions opts, string? originalString = null)
    {
        int len = text.Length;
        char digitZero = TextPreprocessHelper.ResolveDigitZero(opts.DigitLanguage, opts.DigitMethod);
        bool needsDigits = digitZero != '\0' && TextPreprocessHelper.ContainsAsciiDigit(text);
        bool hasFormatCtrl = TextPreprocessHelper.ContainsFormatControl(text);

        if (opts.HotkeyPrefix == HotkeyPrefix.None && !needsDigits && !hasFormatCtrl)
        {
            return CreateIdentityPreprocessedText(text, originalString);
        }

        var state = new PreprocessState
        {
            Chars = new char[len],
            Starts = new int[len],
            Ends = new int[len],
            Flags = opts.HotkeyPrefix == HotkeyPrefix.Show ? new bool[len] : null,
        };

        bool isRtlBase = opts.IsRtl && !opts.IsVertical;
        int i = 0;
        while (i < len)
        {
            char c = text[i];
            if (hasFormatCtrl && c >= '\u061C' && TextPreprocessHelper.IsFormatControlChar(c))
            {
                AppendFormatControlChar(ref state, c, i, opts.DisplayFormatControl);
                i++;
                continue;
            }

            if (opts.HotkeyPrefix != HotkeyPrefix.None && c == '&')
            {
                i = AppendHotkeySequence(ref state, text, i, digitZero, needsDigits, opts.DigitMethod, isRtlBase);
                continue;
            }

            char outChar = SubstituteDigitIfNeeded(text, i, c, digitZero, needsDigits, opts.DigitMethod, isRtlBase);
            AppendPreprocessedChar(ref state, outChar, i, i + 1);
            i++;
        }

        return FinalizePreprocessedText(in state, len);
    }

    private static PreprocessedText FinalizePreprocessedText(in PreprocessState state, int originalLen)
    {
        int outLen = state.OutLen;
        int[] trimmedStarts = outLen == originalLen ? state.Starts : state.Starts[..outLen];
        int[] trimmedEnds = outLen == originalLen ? state.Ends : state.Ends[..outLen];
        bool[]? trimmedFlags = null;
        if (state.HasAnyHotkey && state.Flags is not null)
        {
            trimmedFlags = outLen == originalLen ? state.Flags : state.Flags[..outLen];
        }

        return new PreprocessedText(new string(state.Chars, 0, outLen), trimmedFlags, trimmedStarts, trimmedEnds, state.Remapped);
    }

    private static PreprocessedText CreateIdentityPreprocessedText(ReadOnlySpan<char> text, string? originalString)
    {
        string str = originalString is not null && originalString.Length == text.Length
            ? originalString
            : text.ToString();
        return new PreprocessedText(str, null, [], [], hasRemappedSources: false);
    }

    private static void AppendPreprocessedChar(ref PreprocessState state, char ch, int srcStart, int srcEnd)
    {
        state.Chars[state.OutLen] = ch;
        state.Starts[state.OutLen] = srcStart;
        state.Ends[state.OutLen] = srcEnd;
        state.OutLen++;
    }

    private static void AppendFormatControlChar(ref PreprocessState state, char c, int index, bool displayFormatControl)
    {
        if (displayFormatControl)
        {
            AppendPreprocessedChar(ref state, TextPreprocessHelper.GetVisibleFormatControlGlyph(c), index, index + 1);
            return;
        }

        state.Remapped = true;
        if (state.OutLen > 0)
        {
            state.Ends[state.OutLen - 1] = index + 1;
        }
    }

    private static int AppendHotkeySequence(
        ref PreprocessState state,
        ReadOnlySpan<char> text,
        int index,
        char digitZero,
        bool needsDigits,
        StringDigitSubstitute digitMethod,
        bool isRtlBase)
    {
        state.Remapped = true;
        if (index + 1 >= text.Length)
        {
            if (state.OutLen > 0)
            {
                state.Ends[state.OutLen - 1] = text.Length;
            }

            return text.Length;
        }

        char next = text[index + 1];
        if (next is '&' or '\r' or '\n')
        {
            AppendPreprocessedChar(ref state, next, index, index + 2);
            return index + 2;
        }

        char mappedNext = SubstituteDigitIfNeeded(text, index + 1, next, digitZero, needsDigits, digitMethod, isRtlBase);
        if (state.Flags is not null)
        {
            state.Flags[state.OutLen] = true;
            state.HasAnyHotkey = true;
        }

        AppendPreprocessedChar(ref state, mappedNext, index, index + 2);
        return index + 2;
    }

    private static char SubstituteDigitIfNeeded(
        ReadOnlySpan<char> text,
        int index,
        char c,
        char digitZero,
        bool needsDigits,
        StringDigitSubstitute digitMethod,
        bool isRtlBase)
    {
        if (needsDigits && c >= '0' && c <= '9' && TextPreprocessHelper.ShouldSubstituteDigit(text, index, digitMethod, isRtlBase))
        {
            return (char)(digitZero + (c - '0'));
        }

        return c;
    }

    private static List<Paragraph> SplitParagraphs(PreprocessedText prep, int originalLength)
    {
        var result = new List<Paragraph>();
        string s = prep.Text;
        int len = s.Length;
        int start = 0;
        int i = 0;

        while (i < len)
        {
            char c = s[i];
            if (c is '\r' or '\n')
            {
                int breakEnd = (c == '\r' && i + 1 < len && s[i + 1] == '\n') ? i + 1 : i;
                int srcEnd = prep.GetSourceEnd(breakEnd);
                result.Add(new Paragraph(start, i - start, srcEnd));
                start = breakEnd + 1;
                i = start;
            }
            else
            {
                i++;
            }
        }

        if (start < len)
        {
            result.Add(new Paragraph(start, len - start, originalLength));
        }
        else if (result.Count == 0)
        {
            result.Add(new Paragraph(0, 0, originalLength));
        }

        return result;
    }

    private static bool WrapParagraph(
        PreprocessedText prep,
        Paragraph para,
        byte[]? paraBidiLevels,
        in WrapContext ctx,
        List<LayoutLine> output)
    {
        if (output.Count >= ctx.MaxLines)
        {
            return true;
        }

        if (para.Length == 0)
        {
            AddEmptyParagraphLine(prep, para, output);
            return false;
        }

        if (ctx.NoWrap || !ctx.HasPrimaryBound)
        {
            AddUnwrappedParagraphLine(prep, para, paraBidiLevels, in ctx, output);
            return false;
        }

        return WrapBoundedParagraph(prep, para, paraBidiLevels, in ctx, output);
    }

    private static void AddEmptyParagraphLine(PreprocessedText prep, Paragraph para, List<LayoutLine> output)
    {
        int srcStart = para.SourceEndIncludingBreak;
        if (para.Start < prep.Text.Length)
        {
            srcStart = para.Start > 0 ? prep.GetSourceEnd(para.Start - 1) : 0;
        }

        output.Add(new LayoutLine
        {
            Text = string.Empty,
            SourceStart = srcStart,
            SourceEnd = para.SourceEndIncludingBreak,
        });
    }

    private static void AddUnwrappedParagraphLine(
        PreprocessedText prep,
        Paragraph para,
        byte[]? paraBidiLevels,
        in WrapContext ctx,
        List<LayoutLine> output)
    {
        int paraSrcStart = para.Start > 0 ? prep.GetSourceEnd(para.Start - 1) : 0;
        string lineText = prep.Text.Substring(para.Start, para.Length);
        bool[]? lineFlags = SliceFlags(prep.HotkeyFlags, para.Start, para.Length);
        float drawW = MeasureLineWidth(ctx.SkFont, lineText, lineFlags, ctx.Measure);
        float measuredW = drawW * ctx.WidthFactor;
        var line = new LayoutLine
        {
            Text = lineText,
            HotkeyFlags = lineFlags,
            MeasuredWidth = measuredW,
            DrawWidth = drawW,
            SourceStart = paraSrcStart,
            SourceEnd = para.SourceEndIncludingBreak,
            BidiLevels = SliceBidiLevels(paraBidiLevels, 0, para.Length),
            CharSourceStarts = prep.HasRemappedSources ? SliceInts(prep.SourceStarts, para.Start, para.Length) : null,
            CharSourceEnds = prep.HasRemappedSources ? SliceInts(prep.SourceEnds, para.Start, para.Length) : null,
        };

        if (ctx.HasPrimaryBound && measuredW > ctx.MaxLineWidth && ctx.Trimming != StringTrimming.None)
        {
            line = TrimLine(line, in ctx, forceEllipsis: false);
        }

        output.Add(line);
    }

    private static bool WrapBoundedParagraph(
        PreprocessedText prep,
        Paragraph para,
        byte[]? paraBidiLevels,
        in WrapContext ctx,
        List<LayoutLine> output)
    {
        string s = prep.Text;
        int paraEnd = para.Start + para.Length;
        float maxRawWidth = ctx.MaxLineWidth / ctx.WidthFactor;
        int pos = para.Start;

        while (pos < paraEnd)
        {
            if (output.Count >= ctx.MaxLines)
            {
                return true;
            }

            bool isLastAllowedLine = output.Count == ctx.MaxLines - 1;
            int remLen = paraEnd - pos;
            ReadOnlySpan<char> remSpan = s.AsSpan(pos, remLen);
            int lineSrcStart = pos > 0 ? prep.GetSourceEnd(pos - 1) : 0;

            float remDrawW = MeasureSpanWidth(ctx.SkFont, remSpan, prep.HotkeyFlags, pos, ctx.Measure);
            if (remDrawW <= maxRawWidth)
            {
                var remSlice = new WrappedSlice
                {
                    Pos = pos,
                    Length = remLen,
                    DrawWidth = remDrawW,
                    SourceStart = lineSrcStart,
                    SourceEnd = para.SourceEndIncludingBreak,
                };
                output.Add(BuildWrappedLine(prep, para, paraBidiLevels, in ctx, in remSlice));
                return false;
            }

            int fitCount = FindFittingCharCount(ctx.SkFont, remSpan, prep.HotkeyFlags, pos, maxRawWidth, ctx.Measure);
            var (breakLen, nextPos) = ResolveWrapBreak(prep, pos, paraEnd, fitCount, isLastAllowedLine, in ctx);

            string textSlice = s.Substring(pos, breakLen);
            bool[]? flagsSlice = SliceFlags(prep.HotkeyFlags, pos, breakLen);
            float drawW = MeasureLineWidth(ctx.SkFont, textSlice, flagsSlice, ctx.Measure);
            int srcEnd = nextPos >= paraEnd ? para.SourceEndIncludingBreak : prep.GetSourceEnd(nextPos - 1);
            var wrappedSlice = new WrappedSlice
            {
                Pos = pos,
                Length = breakLen,
                DrawWidth = drawW,
                SourceStart = lineSrcStart,
                SourceEnd = srcEnd,
                Text = textSlice,
                HotkeyFlags = flagsSlice,
            };
            output.Add(BuildWrappedLine(prep, para, paraBidiLevels, in ctx, in wrappedSlice));

            pos = nextPos;
            if (isLastAllowedLine && pos < paraEnd)
            {
                return true;
            }
        }

        return false;
    }

    private readonly struct WrappedSlice
    {
        public int Pos { get; init; }
        public int Length { get; init; }
        public float DrawWidth { get; init; }
        public int SourceStart { get; init; }
        public int SourceEnd { get; init; }
        public string? Text { get; init; }
        public bool[]? HotkeyFlags { get; init; }
    }

    private static LayoutLine BuildWrappedLine(
        PreprocessedText prep,
        Paragraph para,
        byte[]? paraBidiLevels,
        in WrapContext ctx,
        in WrappedSlice slice)
        => new()
        {
            Text = slice.Text ?? prep.Text.Substring(slice.Pos, slice.Length),
            HotkeyFlags = slice.HotkeyFlags ?? SliceFlags(prep.HotkeyFlags, slice.Pos, slice.Length),
            MeasuredWidth = slice.DrawWidth * ctx.WidthFactor,
            DrawWidth = slice.DrawWidth,
            SourceStart = slice.SourceStart,
            SourceEnd = slice.SourceEnd,
            BidiLevels = SliceBidiLevels(paraBidiLevels, slice.Pos - para.Start, slice.Length),
            CharSourceStarts = prep.HasRemappedSources ? SliceInts(prep.SourceStarts, slice.Pos, slice.Length) : null,
            CharSourceEnds = prep.HasRemappedSources ? SliceInts(prep.SourceEnds, slice.Pos, slice.Length) : null,
        };

    private static (int BreakLen, int NextPos) ResolveWrapBreak(
        PreprocessedText prep,
        int pos,
        int paraEnd,
        int fitCount,
        bool isLastAllowedLine,
        in WrapContext ctx)
    {
        string s = prep.Text;
        bool[]? remFlags = prep.HotkeyFlags;
        int remLen = paraEnd - pos;

        if (isLastAllowedLine && ctx.Trimming == StringTrimming.Character)
        {
            return ResolveCharacterTrimBreak(s, remFlags, pos, paraEnd, fitCount, ctx.Measure.MeasureTrailingSpaces);
        }

        if (fitCount < remLen && IsBreakSpace(s[pos + fitCount]) && !IsProhibitedSpaceBreak(s, pos + fitCount, paraEnd))
        {
            return ResolveSpaceAtFitBreak(s, remFlags, pos, paraEnd, fitCount, ctx.Measure.MeasureTrailingSpaces);
        }

        return ResolveBackwardWordBreak(s, remFlags, pos, paraEnd, fitCount, ctx.Measure.MeasureTrailingSpaces);
    }

    private static (int BreakLen, int NextPos) ResolveCharacterTrimBreak(
        string s,
        bool[]? remFlags,
        int pos,
        int paraEnd,
        int fitCount,
        bool measureTrailingSpaces)
    {
        int breakLen = Math.Max(1, fitCount);
        int nextPos = pos + breakLen;
        if (nextPos < paraEnd && IsPlainSpace(s, remFlags, nextPos))
        {
            breakLen = TrimTrailingBreakSpaces(s, remFlags, pos, breakLen, measureTrailingSpaces);
            nextPos = SkipPlainSpaces(s, remFlags, nextPos, paraEnd);
        }

        return (breakLen, nextPos);
    }

    private static (int BreakLen, int NextPos) ResolveSpaceAtFitBreak(
        string s,
        bool[]? remFlags,
        int pos,
        int paraEnd,
        int fitCount,
        bool measureTrailingSpaces)
    {
        int spacePos = pos + fitCount;
        if (s[spacePos] == '\t')
        {
            int breakLen = TrimTrailingBreakSpaces(s, remFlags, pos, fitCount, measureTrailingSpaces);
            int nextPos = spacePos > pos ? spacePos : spacePos + 1;
            return (breakLen, nextPos);
        }

        if (remFlags is not null && remFlags[spacePos])
        {
            return (fitCount + 1, spacePos + 1);
        }

        int trimmedLen = TrimTrailingBreakSpaces(s, remFlags, pos, fitCount, measureTrailingSpaces);
        return (trimmedLen, SkipPlainSpaces(s, remFlags, spacePos + 1, paraEnd));
    }

    private static (int BreakLen, int NextPos) ResolveBackwardWordBreak(
        string s,
        bool[]? remFlags,
        int pos,
        int paraEnd,
        int fitCount,
        bool measureTrailingSpaces)
    {
        int lastBreak = FindBackwardBreakPoint(s, pos, fitCount, paraEnd, out bool isHyphenBreak, out bool isTabBreak);
        if (lastBreak <= pos)
        {
            int fallbackLen = Math.Max(1, fitCount);
            return (fallbackLen, pos + fallbackLen);
        }

        if (isTabBreak)
        {
            int tabLen = TrimTrailingBreakSpaces(s, remFlags, pos, lastBreak - pos, measureTrailingSpaces);
            return (tabLen, lastBreak);
        }

        if (isHyphenBreak || (remFlags is not null && remFlags[lastBreak]))
        {
            return (lastBreak - pos + 1, lastBreak + 1);
        }

        int wordLen = TrimTrailingBreakSpaces(s, remFlags, pos, lastBreak - pos, measureTrailingSpaces);
        return (wordLen, SkipPlainSpaces(s, remFlags, lastBreak + 1, paraEnd));
    }

    private static int FindBackwardBreakPoint(
        string s,
        int pos,
        int fitCount,
        int paraEnd,
        out bool isHyphenBreak,
        out bool isTabBreak)
    {
        isHyphenBreak = false;
        isTabBreak = false;

        for (int i = pos + fitCount - 1; i > pos; i--)
        {
            if (s[i] == '\t')
            {
                isTabBreak = true;
                return i;
            }

            if (s[i] == ' ' && !IsProhibitedSpaceBreak(s, i, paraEnd))
            {
                return i;
            }

            if (s[i] == '-' && !IsBreakSpace(s[i - 1]))
            {
                isHyphenBreak = true;
                return i;
            }
        }

        return -1;
    }

    private static bool IsPlainSpace(string s, bool[]? remFlags, int index)
        => s[index] == ' ' && (remFlags is null || !remFlags[index]);

    private static int SkipPlainSpaces(string s, bool[]? remFlags, int startPos, int paraEnd)
    {
        int nextPos = startPos;
        while (nextPos < paraEnd && IsPlainSpace(s, remFlags, nextPos))
        {
            nextPos++;
        }

        return nextPos;
    }

    private static int[]? SliceInts(int[]? data, int offset, int length)
    {
        if (data is null || length <= 0 || offset < 0 || offset + length > data.Length)
        {
            return null;
        }

        var slice = new int[length];
        Array.Copy(data, offset, slice, 0, length);
        return slice;
    }

    /// <summary>
    /// UAX #14 LB13: GDI+ / Uniscribe does not break after a space when immediately followed by
    /// non-starting punctuation such as '.', ',', ':', ';', '!', '?', ')', ']', or '}'.
    /// </summary>
    private static bool IsProhibitedSpaceBreak(string s, int spaceIndex, int paraEnd)
    {
        if (s[spaceIndex] != ' ')
        {
            return false;
        }

        int j = spaceIndex + 1;
        while (j < paraEnd && s[j] == ' ')
        {
            j++;
        }

        if (j >= paraEnd)
        {
            return false;
        }

        return s[j] is '.' or ',' or ':' or ';' or '!' or '?' or ')' or ']' or '}';
    }

    private static byte[]? SliceBidiLevels(byte[]? paraLevels, int offset, int length)
    {
        if (paraLevels is null || length <= 0 || offset < 0 || offset + length > paraLevels.Length)
        {
            return null;
        }

        var slice = new byte[length];
        Array.Copy(paraLevels, offset, slice, 0, length);
        return slice;
    }

    private static LayoutLine TrimLine(LayoutLine line, in WrapContext ctx, bool forceEllipsis)
    {
        if (ctx.Trimming == StringTrimming.None || (!forceEllipsis && line.MeasuredWidth <= ctx.MaxLineWidth))
        {
            return line;
        }

        string s = line.Text;
        if (s.Length == 0)
        {
            return line;
        }

        float maxRawWidth = ctx.MaxLineWidth / ctx.WidthFactor;
        bool useEllipsis = IsEllipsisTrimming(ctx.Trimming);
        string ellipsisStr = useEllipsis && ctx.SkFont.GetGlyph('\u2026') != 0 ? UnicodeEllipsis : Ellipsis;
        float ellipsisW = useEllipsis ? ctx.SkFont.MeasureText(ellipsisStr) : 0f;

        if (ctx.Trimming == StringTrimming.EllipsisPath)
        {
            return TrimEllipsisPath(line, in ctx, maxRawWidth, ellipsisStr, ellipsisW);
        }

        float targetWidth = useEllipsis ? MathF.Max(0f, maxRawWidth - ellipsisW) : maxRawWidth;
        int fitCount = FindFittingCharCount(ctx.SkFont, s.AsSpan(), line.HotkeyFlags, 0, targetWidth, ctx.Measure);
        fitCount = AdjustFitCountForWordAndSpaces(s, fitCount, ctx.Trimming, ctx.Measure.MeasureTrailingSpaces, out int fittedWithTrailingSpace);

        string trimmedText = BuildTrimmedText(s, fitCount, useEllipsis, ellipsisStr, ellipsisW, maxRawWidth);
        bool[]? trimmedFlags = BuildTrimmedHotkeyFlags(line.HotkeyFlags, fitCount, trimmedText.Length);
        int trimmedSourceEnd = ComputeTrimmedSourceEnd(line, fitCount, fittedWithTrailingSpace);
        float trimmedDrawW = MeasureLineWidth(ctx.SkFont, trimmedText, trimmedFlags, ctx.Measure);
        return new LayoutLine
        {
            Text = trimmedText,
            HotkeyFlags = trimmedFlags,
            MeasuredWidth = trimmedDrawW * ctx.WidthFactor,
            DrawWidth = trimmedDrawW,
            SourceStart = line.SourceStart,
            SourceEnd = trimmedSourceEnd,
            IsEllipsisTrimmed = useEllipsis && trimmedText.Length > 0,
        };
    }

    private static int AdjustFitCountForWordAndSpaces(
        string s,
        int fitCount,
        StringTrimming trimming,
        bool measureTrailingSpaces,
        out int fittedWithTrailingSpace)
    {
        if (trimming is StringTrimming.Word or StringTrimming.EllipsisWord)
        {
            int wordFit = FindWordBoundary(s, fitCount);
            if (wordFit > 0)
            {
                fitCount = wordFit;
            }
        }

        fittedWithTrailingSpace = fitCount;
        while (fittedWithTrailingSpace < s.Length && IsBreakSpace(s[fittedWithTrailingSpace]))
        {
            fittedWithTrailingSpace++;
        }

        while (fitCount > 0 && IsBreakSpace(s[fitCount - 1]) && !measureTrailingSpaces)
        {
            fitCount--;
        }

        return fitCount;
    }

    private static string BuildTrimmedText(
        string s,
        int fitCount,
        bool useEllipsis,
        string ellipsisStr,
        float ellipsisW,
        float maxRawWidth)
    {
        if (!useEllipsis)
        {
            return s[..fitCount];
        }

        if (fitCount > 0)
        {
            return s[..fitCount] + ellipsisStr;
        }

        return ellipsisW <= maxRawWidth ? ellipsisStr : string.Empty;
    }

    private static bool[]? BuildTrimmedHotkeyFlags(bool[]? hotkeyFlags, int fitCount, int trimmedLength)
    {
        if (hotkeyFlags is null || fitCount <= 0)
        {
            return null;
        }

        var trimmedFlags = new bool[trimmedLength];
        Array.Copy(hotkeyFlags, 0, trimmedFlags, 0, Math.Min(fitCount, hotkeyFlags.Length));
        return trimmedFlags;
    }

    private static int ComputeTrimmedSourceEnd(LayoutLine line, int fitCount, int fittedWithTrailingSpace)
    {
        if (fitCount == 0)
        {
            return line.SourceStart;
        }

        if (line.CharSourceEnds is not null && fittedWithTrailingSpace <= line.CharSourceEnds.Length)
        {
            return line.CharSourceEnds[Math.Max(0, fittedWithTrailingSpace - 1)];
        }

        return Math.Min(line.SourceEnd, line.SourceStart + fittedWithTrailingSpace);
    }

    private static LayoutLine TrimEllipsisPath(
        LayoutLine line,
        in WrapContext ctx,
        float maxRawWidth,
        string ellipsisStr,
        float ellipsisW)
    {
        string s = line.Text;
        var trailingMeasure = new MeasureOptions(measureTrailingSpaces: true, ctx.Measure.AllowFallback, new TabSpec(0f, null));
        int sepIdx = s.LastIndexOfAny(['\\', '/']);
        if (sepIdx >= 0 && sepIdx < s.Length - 1)
        {
            string tail = s[sepIdx..];
            float tailW = MeasureSpanWidth(ctx.SkFont, tail.AsSpan(), null, 0, in trailingMeasure);
            float availPrefix = maxRawWidth - ellipsisW - tailW;
            if (availPrefix >= 0f)
            {
                int prefixLen = FindFittingCharCount(ctx.SkFont, s.AsSpan(0, sepIdx), null, 0, availPrefix, ctx.Measure);
                string combined = s[..prefixLen] + ellipsisStr + tail;
                float combinedDrawW = MeasureSpanWidth(ctx.SkFont, combined.AsSpan(), null, 0, in trailingMeasure);
                return new LayoutLine
                {
                    Text = combined,
                    MeasuredWidth = combinedDrawW * ctx.WidthFactor,
                    DrawWidth = combinedDrawW,
                    SourceStart = line.SourceStart,
                    SourceEnd = line.SourceEnd,
                    IsEllipsisTrimmed = true,
                };
            }
        }

        float avail = MathF.Max(0f, maxRawWidth - ellipsisW);
        int leftLen = FindFittingCharCount(ctx.SkFont, s.AsSpan(), null, 0, avail * 0.5f, ctx.Measure);
        string leftPart = s[..leftLen];
        float remW = MathF.Max(0f, avail - MeasureSpanWidth(ctx.SkFont, leftPart.AsSpan(), null, 0, in trailingMeasure));
        int rightLen = 0;
        while (leftLen + rightLen < s.Length &&
               MeasureSpanWidth(ctx.SkFont, s.AsSpan(s.Length - rightLen - 1, rightLen + 1), null, 0, in trailingMeasure) <= remW)
        {
            rightLen++;
        }

        string text = leftPart + ellipsisStr + (rightLen > 0 ? s[^rightLen..] : string.Empty);
        float drawW = MeasureSpanWidth(ctx.SkFont, text.AsSpan(), null, 0, in trailingMeasure);
        return new LayoutLine
        {
            Text = text,
            MeasuredWidth = drawW * ctx.WidthFactor,
            DrawWidth = drawW,
            SourceStart = line.SourceStart,
            SourceEnd = line.SourceEnd,
            IsEllipsisTrimmed = true,
        };
    }

    private static int FindWordBoundary(string s, int fitCount)
    {
        if (fitCount >= s.Length)
        {
            return s.Length;
        }

        if (fitCount > 0 && IsBreakSpace(s[fitCount]))
        {
            return fitCount;
        }

        for (int i = fitCount - 1; i > 0; i--)
        {
            if (IsBreakSpace(s[i]))
            {
                return i;
            }

            if (s[i] == '-')
            {
                return i + 1;
            }
        }

        return 0;
    }

    private static int FindFittingCharCount(
        SKFont skFont,
        ReadOnlySpan<char> span,
        bool[]? hotkeyFlags,
        int baseOffset,
        float maxLineWidth,
        in MeasureOptions measure)
    {
        int lo = 0;
        int hi = span.Length;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) >> 1;
            float w = MeasureSpanWidth(skFont, span[..mid], hotkeyFlags, baseOffset, in measure);
            if (w <= maxLineWidth)
            {
                lo = mid;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return lo;
    }

    private static float MeasureLineWidth(SKFont skFont, string text, bool[]? hotkeyFlags, in MeasureOptions measure)
        => MeasureSpanWidth(skFont, text.AsSpan(), hotkeyFlags, 0, in measure);

    private static float MeasureSpanWidth(
        SKFont skFont,
        ReadOnlySpan<char> span,
        bool[]? hotkeyFlags,
        int baseOffset,
        in MeasureOptions measure)
    {
        int len = TrimTrailingSpanLength(span, hotkeyFlags, baseOffset, measure.MeasureTrailingSpaces);
        if (len <= 0)
        {
            return 0f;
        }

        ReadOnlySpan<char> trimmed = span[..len];
        if (trimmed.IndexOf('\t') < 0)
        {
            return MeasureSingleSegmentWithFallback(skFont, trimmed, measure.AllowFallback);
        }

        return MeasureTabbedSpanWidth(skFont, trimmed, in measure);
    }

    private static int TrimTrailingSpanLength(ReadOnlySpan<char> span, bool[]? hotkeyFlags, int baseOffset, bool measureTrailingSpaces)
    {
        int len = span.Length;
        if (measureTrailingSpaces)
        {
            return len;
        }

        while (len > 0 && IsBreakSpace(span[len - 1]) && (hotkeyFlags is null || !hotkeyFlags[baseOffset + len - 1]))
        {
            len--;
        }

        return len;
    }

    private static float MeasureTabbedSpanWidth(SKFont skFont, ReadOnlySpan<char> trimmed, in MeasureOptions measure)
    {
        float cursorX = 0f;
        float defaultTab = skFont.Size * 4f;
        int segStart = 0;
        for (int k = 0; k <= trimmed.Length; k++)
        {
            if (k != trimmed.Length && trimmed[k] != '\t')
            {
                continue;
            }

            if (k > segStart)
            {
                cursorX += MeasureSingleSegmentWithFallback(skFont, trimmed.Slice(segStart, k - segStart), measure.AllowFallback);
            }

            if (k < trimmed.Length)
            {
                cursorX = ComputeNextTabStop(cursorX, measure.Tabs.FirstTabOffset, measure.Tabs.TabStops, defaultTab);
            }

            segStart = k + 1;
        }

        return cursorX;
    }

    private static float MeasureSingleSegmentWithFallback(SKFont skFont, ReadOnlySpan<char> seg, bool allowFallback)
    {
        if (allowFallback && !AsciiGlyphMetricsCache.IsPureAscii(seg)
            && TextFallbackResolver.SegmentFallbackRuns(skFont, seg) is { } runs)
        {
            float total = 0f;
            for (int r = 0; r < runs.Count; r++)
            {
                var (start, length, tf) = runs[r];
                var sub = seg.Slice(start, length);
                if (ReferenceEquals(tf, skFont.Typeface))
                {
                    total += skFont.MeasureText(sub);
                }
                else
                {
                    using var fbFont = TextFallbackResolver.CreateDerivedFont(skFont, tf);
                    total += fbFont.MeasureText(sub);
                }
            }
            return total;
        }

        return skFont.MeasureText(seg);
    }

    private static int TrimTrailingBreakSpaces(
        string s,
        bool[]? hotkeyFlags,
        int start,
        int length,
        bool measureTrailingSpaces)
    {
        if (measureTrailingSpaces)
        {
            return length;
        }

        while (length > 0 && IsBreakSpace(s[start + length - 1]) && (hotkeyFlags is null || !hotkeyFlags[start + length - 1]))
        {
            length--;
        }

        return length;
    }

    private static bool[]? SliceFlags(bool[]? flags, int start, int length)
    {
        if (flags is null || length == 0)
        {
            return null;
        }

        bool any = false;
        for (int i = 0; i < length; i++)
        {
            if (flags[start + i])
            {
                any = true;
                break;
            }
        }

        if (!any)
        {
            return null;
        }

        var slice = new bool[length];
        Array.Copy(flags, start, slice, 0, length);
        return slice;
    }

    private static bool IsBreakSpace(char c) => c is ' ' or '\t';

    private static bool IsEllipsisTrimming(StringTrimming trimming)
        => trimming is StringTrimming.EllipsisCharacter or StringTrimming.EllipsisWord or StringTrimming.EllipsisPath;

    private static bool IsStrongRtl(char c)
        => (c >= '\u0590' && c <= '\u08FF')
           || (c >= '\uFB1D' && c <= '\uFDFF')
           || (c >= '\uFE70' && c <= '\uFEFF');

    private enum BidiClass : byte
    {
        L,
        R,
        EN,
        N,
    }

    private static BidiClass ClassifyBidi(char c)
    {
        if (IsStrongRtl(c))
        {
            return BidiClass.R;
        }

        if (c >= '0' && c <= '9')
        {
            return BidiClass.EN;
        }

        if (char.IsLetter(c))
        {
            return BidiClass.L;
        }

        return BidiClass.N;
    }

    /// <summary>
    /// Resolves UAX #9 paragraph-level BiDi embedding levels (W7/N1/N2/I1/I2) BEFORE line wrapping.
    /// </summary>
    private static byte[] ResolveBidiParagraphLevels(ReadOnlySpan<char> para, bool rtlBase)
    {
        int n = para.Length;
        if (n == 0)
        {
            return [];
        }

        var classes = new BidiClass[n];
        for (int i = 0; i < n; i++)
        {
            classes[i] = ClassifyBidi(para[i]);
        }

        BidiClass baseDir = rtlBase ? BidiClass.R : BidiClass.L;
        ApplyBidiRuleW7(classes, baseDir);
        ResolveBidiNeutralRuns(classes, baseDir);
        return AssignBidiEmbeddingLevels(classes, rtlBase);
    }

    private static void ApplyBidiRuleW7(BidiClass[] classes, BidiClass baseDir)
    {
        // UAX #9 W7: EN preceded by strong L becomes L (applies in both LTR and RTL paragraphs).
        BidiClass lastStrong = baseDir;
        for (int i = 0; i < classes.Length; i++)
        {
            if (classes[i] is BidiClass.L or BidiClass.R)
            {
                lastStrong = classes[i];
            }
            else if (classes[i] == BidiClass.EN && lastStrong == BidiClass.L)
            {
                classes[i] = BidiClass.L;
            }
        }
    }

    private static void ResolveBidiNeutralRuns(BidiClass[] classes, BidiClass baseDir)
    {
        // UAX #9 N1 & N2: Resolve neutrals across the full paragraph; EN acts as R for neutral resolution.
        int n = classes.Length;
        int idx = 0;
        while (idx < n)
        {
            if (classes[idx] != BidiClass.N)
            {
                idx++;
                continue;
            }

            int runStart = idx;
            while (idx < n && classes[idx] == BidiClass.N)
            {
                idx++;
            }

            BidiClass prev = GetNeutralBoundaryClass(classes, runStart - 1, baseDir);
            BidiClass next = GetNeutralBoundaryClass(classes, idx, baseDir);
            BidiClass resolved = prev == next ? prev : baseDir;
            for (int j = runStart; j < idx; j++)
            {
                classes[j] = resolved;
            }
        }
    }

    private static BidiClass GetNeutralBoundaryClass(BidiClass[] classes, int index, BidiClass baseDir)
    {
        if (index < 0 || index >= classes.Length)
        {
            return baseDir;
        }

        BidiClass cls = classes[index];
        return cls == BidiClass.EN ? BidiClass.R : cls;
    }

    private static byte[] AssignBidiEmbeddingLevels(BidiClass[] classes, bool rtlBase)
    {
        // UAX #9 I1 & I2: Assign embedding levels.
        var levels = new byte[classes.Length];
        for (int i = 0; i < classes.Length; i++)
        {
            levels[i] = ComputeBidiEmbeddingLevel(classes[i], rtlBase);
        }

        return levels;
    }

    private static byte ComputeBidiEmbeddingLevel(BidiClass bidiClass, bool rtlBase)
    {
        if (rtlBase)
        {
            return bidiClass == BidiClass.R ? (byte)1 : (byte)2;
        }

        if (bidiClass == BidiClass.L)
        {
            return 0;
        }

        return bidiClass == BidiClass.R ? (byte)1 : (byte)2;
    }

    private readonly struct BidiReorderBuffers
    {
        public BidiReorderBuffers(char[] chars, byte[] levels, int[] srcStarts, int[] srcEnds, bool[]? flags)
        {
            Chars = chars;
            Levels = levels;
            SrcStarts = srcStarts;
            SrcEnds = srcEnds;
            Flags = flags;
        }

        public char[] Chars { get; }
        public byte[] Levels { get; }
        public int[] SrcStarts { get; }
        public int[] SrcEnds { get; }
        public bool[]? Flags { get; }
    }

    /// <summary>
    /// Reorders a single wrapped logical line into visual order per Unicode UAX #9 (L1/L2) using paragraph-resolved levels.
    /// </summary>
    private static (string Text, bool[]? HotkeyFlags, int[]? SourceStarts, int[]? SourceEnds) ReorderBidiLineWithLevels(
        LayoutLine line,
        bool rtlBase)
    {
        string text = line.Text;
        int n = text.Length;
        if (n == 0)
        {
            return (text, line.HotkeyFlags, line.CharSourceStarts, line.CharSourceEnds);
        }

        byte[] lineLevels = line.BidiLevels!;
        if (n == 1)
        {
            return ReorderSingleCharBidiLine(line, lineLevels[0]);
        }

        byte baseLevel = rtlBase ? (byte)1 : (byte)0;
        var levels = (byte[])lineLevels.Clone();
        ResetTrailingWhitespaceLevels(text, levels, baseLevel);
        byte maxLevel = FindMaxBidiLevel(levels, baseLevel);

        char[] chars = text.ToCharArray();
        MirrorOddLevelBrackets(chars, levels);

        bool[]? flagsCopy = line.HotkeyFlags is not null ? (bool[])line.HotkeyFlags.Clone() : null;
        InitBidiSourceArrays(line, n, out int[] srcStarts, out int[] srcEnds);
        var buffers = new BidiReorderBuffers(chars, levels, srcStarts, srcEnds, flagsCopy);

        for (byte level = maxLevel; level >= 1; level--)
        {
            ReverseBidiRunsAtLevel(in buffers, level);
        }

        return (new string(chars), flagsCopy, srcStarts, srcEnds);
    }

    private static (string Text, bool[]? HotkeyFlags, int[]? SourceStarts, int[]? SourceEnds) ReorderSingleCharBidiLine(
        LayoutLine line,
        byte level)
    {
        if ((level & 1) != 0)
        {
            char mirrored = MirrorBracket(line.Text[0]);
            if (mirrored != line.Text[0])
            {
                return (mirrored.ToString(), line.HotkeyFlags, line.CharSourceStarts, line.CharSourceEnds);
            }
        }

        return (line.Text, line.HotkeyFlags, line.CharSourceStarts, line.CharSourceEnds);
    }

    private static void ResetTrailingWhitespaceLevels(string text, byte[] levels, byte baseLevel)
    {
        for (int i = text.Length - 1; i >= 0 && IsBreakSpace(text[i]); i--)
        {
            levels[i] = baseLevel;
        }
    }

    private static byte FindMaxBidiLevel(byte[] levels, byte baseLevel)
    {
        byte maxLevel = baseLevel;
        for (int i = 0; i < levels.Length; i++)
        {
            if (levels[i] > maxLevel)
            {
                maxLevel = levels[i];
            }
        }

        return maxLevel;
    }

    private static void MirrorOddLevelBrackets(char[] chars, byte[] levels)
    {
        for (int i = 0; i < chars.Length; i++)
        {
            if ((levels[i] & 1) != 0)
            {
                chars[i] = MirrorBracket(chars[i]);
            }
        }
    }

    private static void InitBidiSourceArrays(LayoutLine line, int n, out int[] srcStarts, out int[] srcEnds)
    {
        srcStarts = new int[n];
        srcEnds = new int[n];
        if (line.CharSourceStarts is not null && line.CharSourceEnds is not null
            && line.CharSourceStarts.Length >= n && line.CharSourceEnds.Length >= n)
        {
            Array.Copy(line.CharSourceStarts, srcStarts, n);
            Array.Copy(line.CharSourceEnds, srcEnds, n);
            return;
        }

        for (int i = 0; i < n; i++)
        {
            srcStarts[i] = line.SourceStart + i;
            srcEnds[i] = line.SourceStart + i + 1;
        }
    }

    private static void ReverseBidiRunsAtLevel(in BidiReorderBuffers buffers, byte level)
    {
        int n = buffers.Levels.Length;
        int i = 0;
        while (i < n)
        {
            if (buffers.Levels[i] < level)
            {
                i++;
                continue;
            }

            int start = i;
            while (i < n && buffers.Levels[i] >= level)
            {
                i++;
            }

            ReverseBidiRange(in buffers, start, i - 1);
        }
    }

    private static void ReverseBidiRange(in BidiReorderBuffers buffers, int lo, int hi)
    {
        while (lo < hi)
        {
            (buffers.Chars[lo], buffers.Chars[hi]) = (buffers.Chars[hi], buffers.Chars[lo]);
            (buffers.Levels[lo], buffers.Levels[hi]) = (buffers.Levels[hi], buffers.Levels[lo]);
            (buffers.SrcStarts[lo], buffers.SrcStarts[hi]) = (buffers.SrcStarts[hi], buffers.SrcStarts[lo]);
            (buffers.SrcEnds[lo], buffers.SrcEnds[hi]) = (buffers.SrcEnds[hi], buffers.SrcEnds[lo]);
            if (buffers.Flags is not null)
            {
                (buffers.Flags[lo], buffers.Flags[hi]) = (buffers.Flags[hi], buffers.Flags[lo]);
            }

            lo++;
            hi--;
        }
    }

    private static char MirrorBracket(char c) => c switch
    {
        '(' => ')',
        ')' => '(',
        '[' => ']',
        ']' => '[',
        '{' => '}',
        '}' => '{',
        '<' => '>',
        '>' => '<',
        _ => c,
    };
}
