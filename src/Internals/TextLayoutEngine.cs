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
        public LayoutLine(
            string text,
            bool[]? hotkeyFlags,
            float measuredWidth,
            float drawWidth,
            int sourceStart,
            int sourceEnd,
            byte[]? bidiLevels = null,
            int[]? charSourceStarts = null,
            int[]? charSourceEnds = null,
            bool isEllipsisTrimmed = false)
        {
            Text = text;
            HotkeyFlags = hotkeyFlags;
            MeasuredWidth = measuredWidth;
            DrawWidth = drawWidth;
            SourceStart = sourceStart;
            SourceEnd = sourceEnd;
            BidiLevels = bidiLevels;
            CharSourceStarts = charSourceStarts;
            CharSourceEnds = charSourceEnds;
            IsEllipsisTrimmed = isEllipsisTrimmed;
        }

        public string Text { get; }
        public bool[]? HotkeyFlags { get; }
        public float MeasuredWidth { get; }
        public float DrawWidth { get; }
        public int SourceStart { get; }
        public int SourceEnd { get; }
        public byte[]? BidiLevels { get; }
        public int[]? CharSourceStarts { get; }
        public int[]? CharSourceEnds { get; }
        public bool IsEllipsisTrimmed { get; }
    }

    internal readonly struct LayoutResult
    {
        public LayoutResult(
            List<LayoutLine> lines,
            SizeF measuredSize,
            int charactersFitted,
            int linesFilled,
            float lineHeight,
            float horizontalInset,
            float verticalPad,
            bool isVertical,
            bool isRtl,
            bool hasPrimaryBound,
            bool hasSecondaryBound,
            bool usedFullTextLayout)
        {
            Lines = lines;
            MeasuredSize = measuredSize;
            CharactersFitted = charactersFitted;
            LinesFilled = linesFilled;
            LineHeight = lineHeight;
            HorizontalInset = horizontalInset;
            VerticalPad = verticalPad;
            IsVertical = isVertical;
            IsRtl = isRtl;
            HasPrimaryBound = hasPrimaryBound;
            HasSecondaryBound = hasSecondaryBound;
            UsedFullTextLayout = usedFullTextLayout;
        }

        public List<LayoutLine> Lines { get; }
        public SizeF MeasuredSize { get; }
        public int CharactersFitted { get; }
        public int LinesFilled { get; }
        public float LineHeight { get; }
        public float HorizontalInset { get; }
        public float VerticalPad { get; }
        public bool IsVertical { get; }
        public bool IsRtl { get; }
        public bool HasPrimaryBound { get; }
        public bool HasSecondaryBound { get; }
        public bool UsedFullTextLayout { get; }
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
        float dpiY = SkiaExtensions.DefaultDpi)
    {
        var skFont = font.GetSKFont(dpiY);
        float lineHeight = font.GetHeight(dpiY);
        var flags = format?.FormatFlags ?? 0;
        var trimming = format?.Trimming ?? StringTrimming.Character;
        var hotkeyPrefix = format?.HotkeyPrefix ?? HotkeyPrefix.None;
        bool isTypographic = format?.IsGenericTypographic ?? false;
        bool isVertical = (flags & StringFormatFlags.DirectionVertical) != 0;
        bool isRtl = (flags & StringFormatFlags.DirectionRightToLeft) != 0;
        bool noWrap = (flags & StringFormatFlags.NoWrap) != 0;
        bool lineLimit = (flags & StringFormatFlags.LineLimit) != 0;
        bool measureTrailingSpaces = (flags & StringFormatFlags.MeasureTrailingSpaces) != 0;
        bool displayFormatControl = (flags & StringFormatFlags.DisplayFormatControl) != 0;
        bool allowFallback = (flags & StringFormatFlags.NoFontFallback) == 0;
        var digitMethod = format?.DigitSubstitutionMethod ?? StringDigitSubstitute.User;
        int digitLanguage = format?.DigitSubstitutionLanguage ?? 0;

        float horizontalInset = isTypographic ? 0f : skFont.Size / GenericHorizontalInsetDivisor;
        float verticalPad = isTypographic ? 0f : skFont.Size / GenericVerticalPadDivisor;
        float widthFactor = isTypographic ? 1f : GenericDefaultWidthFactor;
        float firstTabOffset = format?.FirstTabOffsetInternal ?? 0f;
        float[]? tabStops = format?.TabStopsInternal;

        float primaryArea = isVertical ? layoutArea.Height : layoutArea.Width;
        float secondaryArea = isVertical ? layoutArea.Width : layoutArea.Height;
        bool hasPrimaryBound = primaryArea > 0f && !float.IsInfinity(primaryArea) && !float.IsNaN(primaryArea);
        bool hasSecondaryBound = secondaryArea > 0f && !float.IsInfinity(secondaryArea) && !float.IsNaN(secondaryArea);

        if (text.IsEmpty)
        {
            return new LayoutResult(
                [],
                SizeF.Empty,
                0,
                0,
                lineHeight,
                horizontalInset,
                verticalPad,
                isVertical,
                isRtl,
                hasPrimaryBound,
                hasSecondaryBound,
                usedFullTextLayout: false);
        }

        float maxLineWidth = hasPrimaryBound
            ? MathF.Max(0f, primaryArea - 2f * horizontalInset)
            : float.PositiveInfinity;

        var prep = PreprocessText(text, hotkeyPrefix, displayFormatControl, digitLanguage, digitMethod, isRtl && !isVertical);
        var paragraphs = SplitParagraphs(prep, text.Length);

        int maxLines = int.MaxValue;
        if (hasSecondaryBound && lineHeight > 0f)
        {
            // Without LineLimit, GDI+ only starts a partial last line when at least ~25% of
            // lineHeight remains inside secondaryArea (otherwise it trims the previous line).
            maxLines = lineLimit
                ? (int)MathF.Floor((secondaryArea + 0.01f) / lineHeight)
                : Math.Max(1, (int)MathF.Floor((secondaryArea + lineHeight * 0.75f) / lineHeight));
            if (maxLines < 0)
            {
                maxLines = 0;
            }
        }

        bool truncatedVertically = false;
        var lines = new List<LayoutLine>(paragraphs.Count);
        for (int pIdx = 0; pIdx < paragraphs.Count; pIdx++)
        {
            var para = paragraphs[pIdx];
            if (lines.Count >= maxLines)
            {
                truncatedVertically = true;
                break;
            }

            // UAX #9: Resolve paragraph-level embedding levels BEFORE line wrapping so
            // weak/neutral punctuation in the middle of a paragraph stays attached to surrounding LTR runs.
            byte[]? paraBidiLevels = null;
            if (para.Length > 0)
            {
                bool paraNeedsBidi = isVertical
                    ? ContainsRtlSpan(prep.Text.AsSpan(para.Start, para.Length))
                    : (isRtl || ContainsRtlSpan(prep.Text.AsSpan(para.Start, para.Length)));
                if (paraNeedsBidi)
                {
                    paraBidiLevels = ResolveBidiParagraphLevels(prep.Text.AsSpan(para.Start, para.Length), isRtl && !isVertical);
                }
            }

            bool paraTruncated = WrapParagraph(
                prep,
                para,
                paraBidiLevels,
                skFont,
                maxLineWidth,
                widthFactor,
                hasPrimaryBound,
                noWrap,
                measureTrailingSpaces,
                allowFallback,
                trimming,
                firstTabOffset,
                tabStops,
                maxLines,
                lines);

            if (paraTruncated)
            {
                truncatedVertically = true;
                break;
            }
        }

        // Apply ellipsis on last line if truncated vertically and ellipsis trimming is active.
        if (truncatedVertically && lines.Count > 0 && hasPrimaryBound && IsEllipsisTrimming(trimming))
        {
            int lastIdx = lines.Count - 1;
            var last = lines[lastIdx];
            lines[lastIdx] = TrimLine(last, skFont, maxLineWidth, widthFactor, trimming, forceEllipsis: true, measureTrailingSpaces, allowFallback, firstTabOffset, tabStops);
        }

        // Apply UAX #9 L1/L2 visual reordering per line using the paragraph-resolved embedding levels.
        // In GDI+, DirectionVertical | DirectionRightToLeft reverses column order rather than Latin line characters.
        for (int i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (line.BidiLevels is not null)
            {
                var (reorderedText, reorderedFlags, reorderedSrcStarts, reorderedSrcEnds) = ReorderBidiLineWithLevels(
                    line.Text,
                    line.HotkeyFlags,
                    line.BidiLevels,
                    line.CharSourceStarts,
                    line.CharSourceEnds,
                    line.SourceStart,
                    isRtl && !isVertical);
                float drawW = MeasureLineWidth(skFont, reorderedText, reorderedFlags, measureTrailingSpaces, allowFallback, firstTabOffset, tabStops);
                lines[i] = new LayoutLine(reorderedText, reorderedFlags, drawW * widthFactor, drawW, line.SourceStart, line.SourceEnd, null, reorderedSrcStarts, reorderedSrcEnds, line.IsEllipsisTrimmed);
            }
        }

        // Compute measured dimensions and fitted counts.
        int linesFilled = lines.Count;
        int charactersFitted = linesFilled > 0
            ? (truncatedVertically || (noWrap && linesFilled == 1 && lines[0].SourceEnd < text.Length)
                ? lines[^1].SourceEnd
                : text.Length)
            : 0;

        float maxMeasuredPrimary = 0f;
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].MeasuredWidth > maxMeasuredPrimary)
            {
                maxMeasuredPrimary = lines[i].MeasuredWidth;
            }
        }

        float totalPrimary = linesFilled > 0
            ? maxMeasuredPrimary + 2f * horizontalInset
            : 0f;
        if (hasPrimaryBound && totalPrimary > primaryArea)
        {
            totalPrimary = primaryArea;
        }

        bool usedFullTextLayout = lines.Count > 1
            || isRtl
            || truncatedVertically
            || text.IndexOf('\t') >= 0
            || (hotkeyPrefix != HotkeyPrefix.None && text.IndexOf('&') >= 0)
            || (hasPrimaryBound && lines.Count == 1 && (lines[0].MeasuredWidth > maxLineWidth || lines[0].Text.Length != prep.Text.Length || lines[0].IsEllipsisTrimmed));

        float totalSecondary = 0f;
        if (linesFilled > 0)
        {
            float contentHeight;
            if (linesFilled == 1 && !usedFullTextLayout)
            {
                var fontMetrics = font.GetSKFontMetrics(dpiY);
                contentHeight = -fontMetrics.Ascent + fontMetrics.Descent;
            }
            else
            {
                contentHeight = linesFilled * lineHeight;
            }

            totalSecondary = contentHeight + verticalPad;
        }
        if (hasSecondaryBound && !lineLimit && totalSecondary > secondaryArea)
        {
            totalSecondary = secondaryArea;
        }

        SizeF measuredSize = isVertical
            ? new SizeF(totalSecondary, totalPrimary)
            : new SizeF(totalPrimary, totalSecondary);

        return new LayoutResult(
            lines,
            measuredSize,
            charactersFitted,
            linesFilled,
            lineHeight,
            horizontalInset,
            verticalPad,
            isVertical,
            isRtl,
            hasPrimaryBound,
            hasSecondaryBound,
            usedFullTextLayout);
    }

    public static void Draw(
        SKCanvas canvas,
        ReadOnlySpan<char> text,
        Font font,
        SKPaint paint,
        RectangleF layoutRectangle,
        StringFormat? format,
        TextRenderingHint textRenderingHint = TextRenderingHint.SystemDefault,
        float dpiY = SkiaExtensions.DefaultDpi,
        SKSurface? surface = null,
        int textContrast = 4)
    {
        if (text.IsEmpty)
        {
            return;
        }

        var exactSkFont = font.GetSKFont(dpiY);
        var canvasMatrix = canvas.TotalMatrix;
        bool isRotatedOrSheared = canvasMatrix.SkewX != 0f || canvasMatrix.SkewY != 0f;
        // On Windows (ClearType enabled by default), GDI+ TextRenderingHint.SystemDefault renders identically
        // to ClearTypeGridFit even on 32bpp ARGB/PArgb off-screen Bitmaps.
        var effectiveHint = textRenderingHint == TextRenderingHint.SystemDefault
            ? TextRenderingHint.ClearTypeGridFit
            : textRenderingHint;
        bool useGridFit = !isRotatedOrSheared && effectiveHint is
            TextRenderingHint.SystemDefault or
            TextRenderingHint.ClearTypeGridFit or
            TextRenderingHint.AntiAliasGridFit or
            TextRenderingHint.SingleBitPerPixelGridFit;
        bool isClearTypeHint = effectiveHint is TextRenderingHint.ClearTypeGridFit or TextRenderingHint.SystemDefault;
        bool isGridFitHint = effectiveHint is
            TextRenderingHint.SystemDefault or
            TextRenderingHint.ClearTypeGridFit or
            TextRenderingHint.AntiAliasGridFit or
            TextRenderingHint.SingleBitPerPixelGridFit;
        bool isNonGridFitRaster = !isRotatedOrSheared && effectiveHint is TextRenderingHint.AntiAlias or TextRenderingHint.SingleBitPerPixel;
        bool useSnappedRaster = useGridFit || isNonGridFitRaster;
        var gdiMetricsFont = useGridFit
            ? (isClearTypeHint ? font.GetClearTypeMetricsSKFont(dpiY) : font.GetGdiMetricsSKFont(dpiY))
            : exactSkFont;
        var linearMetricsFont = font.GetLinearMetricsSKFont(dpiY);
        float targetRasterSize = useSnappedRaster
            ? MathF.Max(1f, MathF.Ceiling(exactSkFont.Size - 0.5f))
            : exactSkFont.Size;
        var targetEdging = effectiveHint switch
        {
            TextRenderingHint.SingleBitPerPixel or TextRenderingHint.SingleBitPerPixelGridFit => SKFontEdging.Alias,
            TextRenderingHint.ClearTypeGridFit or TextRenderingHint.SystemDefault => SKFontEdging.SubpixelAntialias,
            TextRenderingHint.AntiAliasGridFit when !isRotatedOrSheared
                => TrueTypeGaspCache.ShouldUseGrayscaleAntialias(exactSkFont.Typeface, targetRasterSize)
                    ? SKFontEdging.Antialias
                    : SKFontEdging.Alias,
            _ => SKFontEdging.Antialias,
        };
        bool targetSubpixel = effectiveHint == TextRenderingHint.AntiAlias && !isRotatedOrSheared;
        bool targetUnhintedSnapped = effectiveHint == TextRenderingHint.SingleBitPerPixel && !isRotatedOrSheared;

        var skFont = font.TryGetImmutableRenderSKFont(dpiY, useSnappedRaster, isRotatedOrSheared, targetEdging, targetSubpixel, targetUnhintedSnapped);
        bool restoreSkFontProps = false;
        SKFontEdging previousEdging = default;
        bool previousSubpixel = false;
        SKFontHinting previousHinting = default;
        if (skFont is null)
        {
            skFont = useSnappedRaster
                ? font.GetGridFitSKFont(dpiY)
                : (isRotatedOrSheared ? linearMetricsFont : exactSkFont);
            previousEdging = skFont.Edging;
            previousSubpixel = skFont.Subpixel;
            previousHinting = skFont.Hinting;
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
            restoreSkFontProps = true;
        }
        var metrics = font.GetSKFontMetrics(dpiY);
        var flags = format?.FormatFlags ?? 0;
        var alignment = format?.Alignment ?? StringAlignment.Near;
        var lineAlignment = format?.LineAlignment ?? StringAlignment.Near;
        var hotkeyPrefix = format?.HotkeyPrefix ?? HotkeyPrefix.None;
        bool isTypographic = format?.IsGenericTypographic ?? false;
        bool fitBlackBox = (flags & StringFormatFlags.FitBlackBox) == 0;
        bool displayFormatControl = (flags & StringFormatFlags.DisplayFormatControl) != 0;
        bool allowFallback = (flags & StringFormatFlags.NoFontFallback) == 0;
        var digitMethod = format?.DigitSubstitutionMethod ?? StringDigitSubstitute.User;
        int digitLanguage = format?.DigitSubstitutionLanguage ?? 0;
        char digitZero = TextPreprocessHelper.ResolveDigitZero(digitLanguage, digitMethod);
        float pixelSize = exactSkFont.Size;
        float ascent = -metrics.Ascent;
        bool isFixedPitch = skFont.Typeface?.IsFixedPitch ?? false;
        GridFitAdvanceMode advanceMode = ResolveGridFitAdvanceMode(useGridFit, isClearTypeHint, isFixedPitch, font.Bold, pixelSize, skFont.Size);
        float idealWidthFactor = isTypographic ? 1f : GenericDefaultWidthFactor;
        float drawWidthFactor = useGridFit
            ? (advanceMode switch
            {
                GridFitAdvanceMode.ClearTypeHybrid => !isTypographic && pixelSize > 0f ? MathF.Max(1f, skFont.Size / pixelSize) : 1f,
                GridFitAdvanceMode.FixedPitchHybrid => idealWidthFactor,
                _ => idealWidthFactor,
            })
            : (!isGridFitHint && !isTypographic ? GenericDefaultWidthFactor : 1f);
        float fastBaselineOffset = useGridFit && pixelSize > 0f
            ? TrueTypeVdmxCache.GetGridFitAscent(exactSkFont.Typeface, pixelSize, ascent)
            : ascent;

        // Zero-layout fast path for unbounded, single-line, left-aligned text without hotkeys, tabs,
        // digit substitution, format control characters, or missing-glyph fallback.
        bool hasFastBounds = (layoutRectangle.Width > 0f && !float.IsInfinity(layoutRectangle.Width) && !float.IsNaN(layoutRectangle.Width))
            || (layoutRectangle.Height > 0f && !float.IsInfinity(layoutRectangle.Height) && !float.IsNaN(layoutRectangle.Height));
        if (!hasFastBounds
            && (flags & (StringFormatFlags.DirectionVertical | StringFormatFlags.DirectionRightToLeft)) == 0
            && alignment == StringAlignment.Near
            && lineAlignment == StringAlignment.Near
            && hotkeyPrefix == HotkeyPrefix.None
            && !displayFormatControl
            && (digitZero == '\0' || !TextPreprocessHelper.ContainsAsciiDigit(text))
            && text.IndexOfAny('\r', '\n', '\t') < 0
            && !ContainsRtlSpan(text)
            && !TextPreprocessHelper.ContainsFormatControl(text))
        {
            try
            {
                float fastInset = isTypographic ? 0f : pixelSize / GenericHorizontalInsetDivisor;
                float fastX = layoutRectangle.Left + fastInset;
                if (fitBlackBox && text.Length > 0)
                {
                    fastX = ApplyFitBlackBoxLeft(skFont, text[0], fastX, layoutRectangle.Left);
                }
                float fastBaselineY = useGridFit
                    ? MathF.Round(layoutRectangle.Top + fastBaselineOffset)
                    : layoutRectangle.Top + fastBaselineOffset;
                bool fastGridFit = useGridFit && IsSimpleLatinSpan(text);
                string fastStr = text.ToString();
                var fastLine = new LayoutLine(fastStr, null, 0f, 0f, 0, fastStr.Length);
                DrawLineWithDecorations(canvas, surface, textContrast, gdiMetricsFont, linearMetricsFont, skFont, metrics, font, paint, fastLine, fastX, fastBaselineY, fastGridFit, advanceMode, drawWidthFactor, pixelSize, allowFallback, 0f, null);
                return;
            }
            finally
            {
                if (restoreSkFontProps)
                {
                    skFont.Edging = previousEdging;
                    skFont.Subpixel = previousSubpixel;
                    skFont.Hinting = previousHinting;
                }
            }
        }

        var layout = Layout(text, font, layoutRectangle.Size, format, dpiY);
        if (layout.Lines.Count == 0)
        {
            if (restoreSkFontProps)
            {
                skFont.Edging = previousEdging;
                skFont.Subpixel = previousSubpixel;
                skFont.Hinting = previousHinting;
            }
            return;
        }

        bool noClip = (flags & StringFormatFlags.NoClip) != 0;
        float firstTabOffset = format?.FirstTabOffsetInternal ?? 0f;
        float[]? tabStops = format?.TabStopsInternal;
        float lineHeight = layout.LineHeight;
        // GDI+ FastTextImager uses VDMX hinted ascent and single-line metric height (+ verticalPad)
        // for Near, Center, and Far alignment; FullTextImager uses ideal ascent and lines * lineHeight (+ verticalPad).
        bool useFastVdmxBaseline = useGridFit && !layout.UsedFullTextLayout && !layout.IsVertical;
        float baselineOffset = useFastVdmxBaseline ? fastBaselineOffset : ascent;
        float blockSecondarySize = layout.IsVertical
            ? layout.Lines.Count * lineHeight + (lineAlignment == StringAlignment.Far ? layout.VerticalPad : 0f)
            : ((!layout.UsedFullTextLayout && layout.Lines.Count == 1
                ? (-metrics.Ascent + metrics.Descent)
                : layout.Lines.Count * lineHeight) + layout.VerticalPad);

        bool shouldClip = !noClip && (layout.HasPrimaryBound || layout.HasSecondaryBound);
        if (shouldClip)
        {
            float clipLeft = layout.IsVertical
                ? (layout.HasSecondaryBound ? layoutRectangle.Left : float.NegativeInfinity)
                : (layout.HasPrimaryBound ? layoutRectangle.Left : float.NegativeInfinity);
            float clipRight = layout.IsVertical
                ? (layout.HasSecondaryBound ? layoutRectangle.Right : float.PositiveInfinity)
                : (layout.HasPrimaryBound ? layoutRectangle.Right : float.PositiveInfinity);
            float clipTop = layout.IsVertical
                ? (layout.HasPrimaryBound ? layoutRectangle.Top : float.NegativeInfinity)
                : (layout.HasSecondaryBound ? layoutRectangle.Top : float.NegativeInfinity);
            float clipBottom = layout.IsVertical
                ? (layout.HasPrimaryBound ? layoutRectangle.Bottom : float.PositiveInfinity)
                : (layout.HasSecondaryBound ? layoutRectangle.Bottom : float.PositiveInfinity);

            // Clamp infinities to large finite clip bounds for Skia.
            const float Huge = 1e6f;
            if (float.IsInfinity(clipLeft))
            {
                clipLeft = -Huge;
            }

            if (float.IsInfinity(clipRight))
            {
                clipRight = Huge;
            }

            if (float.IsInfinity(clipTop))
            {
                clipTop = -Huge;
            }

            if (float.IsInfinity(clipBottom))
            {
                clipBottom = Huge;
            }

            canvas.Save();
            canvas.ClipRect(new SKRect(clipLeft, clipTop, clipRight, clipBottom));
        }

        try
        {
            if (!layout.IsVertical)
            {
                float blockTop = ComputeSecondaryStart(
                    layoutRectangle.Top,
                    layoutRectangle.Height,
                    blockSecondarySize,
                    layout.HasSecondaryBound,
                    lineAlignment,
                    reverseOrder: false);

                for (int i = 0; i < layout.Lines.Count; i++)
                {
                    var line = layout.Lines[i];
                    if (line.Text.Length == 0)
                    {
                        continue;
                    }

                    bool gridFitLine = useGridFit && IsSimpleLatin(line.Text);
                    bool useUniscribeHybrid = layout.UsedFullTextLayout
                        && !line.IsEllipsisTrimmed
                        && (layout.IsRtl || (line.Text.IndexOf(' ') >= 0 && ContainsComplexScriptOrSymbol(line.Text)));
                    GridFitAdvanceMode lineAdvanceMode = advanceMode;
                    float lineDrawWidthFactor = drawWidthFactor;
                    if (gridFitLine && useUniscribeHybrid && advanceMode == GridFitAdvanceMode.PureGdi)
                    {
                        lineAdvanceMode = GridFitAdvanceMode.ClearTypeHybrid;
                        lineDrawWidthFactor = idealWidthFactor;
                    }
                    float lineTolerancePx = line.IsEllipsisTrimmed ? EllipsisExactToleranceSentinel : pixelSize;
                    bool needsLineWidth = layout.IsRtl || alignment != StringAlignment.Near;
                    float effectiveDrawWidth = needsLineWidth
                        ? (gridFitLine
                            ? MeasureGridFitWidth(gdiMetricsFont, linearMetricsFont, line.Text, lineAdvanceMode, lineDrawWidthFactor, lineTolerancePx, allowFallback, firstTabOffset, tabStops)
                            : (!useGridFit && MathF.Abs(drawWidthFactor - 1f) > 0.001f
                                ? MeasureScaledLinearWidth(linearMetricsFont, line.Text, drawWidthFactor, allowFallback, firstTabOffset, tabStops)
                                : line.DrawWidth))
                        : 0f;

                    float lineX = ComputePrimaryStart(
                        layoutRectangle.Left,
                        layoutRectangle.Width,
                        effectiveDrawWidth,
                        layout.HorizontalInset,
                        layout.HasPrimaryBound,
                        alignment,
                        layout.IsRtl);
                    if (fitBlackBox && alignment == StringAlignment.Near && !layout.IsRtl)
                    {
                        lineX = ApplyFitBlackBoxLeft(skFont, line.Text[0], lineX, layoutRectangle.Left);
                    }
                    float rawBaselineY = blockTop + i * lineHeight + baselineOffset;
                    float baselineY = useGridFit && !layout.IsVertical
                        ? MathF.Round(rawBaselineY)
                        : rawBaselineY;
                    DrawLineWithDecorations(canvas, surface, textContrast, gdiMetricsFont, linearMetricsFont, skFont, metrics, font, paint, line, lineX, baselineY, gridFitLine, lineAdvanceMode, lineDrawWidthFactor, lineTolerancePx, allowFallback, firstTabOffset, tabStops);
                }
            }
            else
            {
                float blockLeft = ComputeSecondaryStart(
                    layoutRectangle.Left,
                    layoutRectangle.Width,
                    blockSecondarySize,
                    layout.HasSecondaryBound,
                    lineAlignment,
                    reverseOrder: layout.IsRtl);

                int count = layout.Lines.Count;
                for (int i = 0; i < count; i++)
                {
                    var line = layout.Lines[i];
                    if (line.Text.Length == 0)
                    {
                        continue;
                    }

                    float colX = layout.IsRtl
                        ? blockLeft + (count - 1 - i) * lineHeight
                        : blockLeft + i * lineHeight;

                    bool gridFitVert = useGridFit && IsSimpleLatin(line.Text);
                    float vertDrawWidth = line.DrawWidth;
                    float lineOffset = ComputePrimaryStart(
                        0f,
                        layoutRectangle.Height,
                        vertDrawWidth,
                        layout.HorizontalInset,
                        layout.HasPrimaryBound,
                        alignment,
                        isRtl: false);

                    // GDI+ DirectionVertical places LTR columns at colX + descent + verticalPad and RTL columns
                    // anchored from the column's right edge at colX + lineHeight - ascent.
                    // Vertical columns advance along the 90° axis with exact unhinted linear widths while
                    // rasterizing hinted glyphs at snapped ppem.
                    float vertBaselineX = layout.IsRtl
                        ? colX + lineHeight - ascent
                        : colX + metrics.Descent + layout.VerticalPad;
                    var vertDrawFont = gridFitVert ? skFont : linearMetricsFont;
                    canvas.Save();
                    canvas.Translate(vertBaselineX, layoutRectangle.Top);
                    canvas.RotateDegrees(90f);
                    DrawLineWithDecorations(canvas, surface, textContrast, gdiMetricsFont, linearMetricsFont, vertDrawFont, metrics, font, paint, line, lineOffset, baselineY: 0f, useGridFit: false, GridFitAdvanceMode.PureGdi, drawWidthFactor: 1f, pixelSize, allowFallback, firstTabOffset, tabStops, forceLinearAdvances: gridFitVert);
                    canvas.Restore();
                }
            }
        }
        finally
        {
            if (restoreSkFontProps)
            {
                skFont.Edging = previousEdging;
                skFont.Subpixel = previousSubpixel;
                skFont.Hinting = previousHinting;
            }
            if (shouldClip)
            {
                canvas.Restore();
            }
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
        if (text.IsEmpty)
        {
            return [];
        }

        var ranges = format?.GetMeasurableCharacterRangesInternal();
        if (ranges is null || ranges.Length == 0)
        {
            return [];
        }

        var layout = Layout(text, font, layoutRectangle.Size, format, dpiY);
        var exactSkFont = font.GetSKFont(dpiY);
        bool useGridFit = textRenderingHint is
            TextRenderingHint.SystemDefault or
            TextRenderingHint.ClearTypeGridFit or
            TextRenderingHint.AntiAliasGridFit or
            TextRenderingHint.SingleBitPerPixelGridFit;
        var skFont = useGridFit
            ? font.GetGridFitSKFont(dpiY)
            : (textRenderingHint == TextRenderingHint.AntiAlias ? font.GetLinearMetricsSKFont(dpiY) : exactSkFont);
        bool isClearTypeHint = textRenderingHint is TextRenderingHint.ClearTypeGridFit or TextRenderingHint.SystemDefault;
        var gdiMetricsFont = useGridFit
            ? (isClearTypeHint ? font.GetClearTypeMetricsSKFont(dpiY) : font.GetGdiMetricsSKFont(dpiY))
            : exactSkFont;
        var linearMetricsFont = font.GetLinearMetricsSKFont(dpiY);
        var flags = format?.FormatFlags ?? 0;
        var alignment = format?.Alignment ?? StringAlignment.Near;
        var lineAlignment = format?.LineAlignment ?? StringAlignment.Near;
        bool isTypographic = format?.IsGenericTypographic ?? false;
        bool noClip = (flags & StringFormatFlags.NoClip) != 0;
        bool fitBlackBox = (flags & StringFormatFlags.FitBlackBox) == 0;
        bool allowFallback = (flags & StringFormatFlags.NoFontFallback) == 0;
        bool isFixedPitch = skFont.Typeface?.IsFixedPitch ?? false;
        float pixelSize = exactSkFont.Size;
        float idealWidthFactor = isTypographic ? 1f : GenericDefaultWidthFactor;
        GridFitAdvanceMode advanceMode = ResolveGridFitAdvanceMode(useGridFit, isClearTypeHint, isFixedPitch, font.Bold, pixelSize, skFont.Size);
        float drawWidthFactor = useGridFit
            ? (advanceMode switch
            {
                GridFitAdvanceMode.ClearTypeHybrid => !isTypographic && pixelSize > 0f ? MathF.Max(1f, skFont.Size / pixelSize) : 1f,
                GridFitAdvanceMode.FixedPitchHybrid => idealWidthFactor,
                _ => idealWidthFactor,
            })
            : idealWidthFactor;
        float firstTabOffset = format?.FirstTabOffsetInternal ?? 0f;
        float[]? tabStops = format?.TabStopsInternal;
        var metrics = font.GetSKFontMetrics(dpiY);
        float lineHeight = layout.LineHeight;
        float blockSecondarySize = layout.IsVertical
            ? layout.Lines.Count * lineHeight + (lineAlignment == StringAlignment.Far ? layout.VerticalPad : 0f)
            : ((!layout.UsedFullTextLayout && layout.Lines.Count == 1
                ? (-metrics.Ascent + metrics.Descent)
                : layout.Lines.Count * lineHeight) + layout.VerticalPad);

        float blockStart = layout.IsVertical
            ? ComputeSecondaryStart(
                layoutRectangle.Left,
                layoutRectangle.Width,
                blockSecondarySize,
                layout.HasSecondaryBound,
                lineAlignment,
                reverseOrder: layout.IsRtl)
            : ComputeSecondaryStart(
                layoutRectangle.Top,
                layoutRectangle.Height,
                blockSecondarySize,
                layout.HasSecondaryBound,
                lineAlignment,
                reverseOrder: false);

        bool shouldClipRegion = !noClip && layoutRectangle.Width > 0f && layoutRectangle.Height > 0f;
        int lineCount = layout.Lines.Count;
        var results = new Region[ranges.Length];
        for (int r = 0; r < ranges.Length; r++)
        {
            var region = new Region();
            region.MakeEmpty();
            int rangeStart = Math.Clamp(ranges[r].First, 0, text.Length);
            int rangeEnd = Math.Clamp(rangeStart + ranges[r].Length, rangeStart, text.Length);

            if (rangeEnd > rangeStart)
            {
                for (int i = 0; i < lineCount; i++)
                {
                    var line = layout.Lines[i];
                    if (line.Text.Length == 0)
                    {
                        continue;
                    }

                    bool gridFitLine = useGridFit && IsSimpleLatin(line.Text);
                    bool useUniscribeHybrid = !layout.IsVertical
                        && layout.UsedFullTextLayout
                        && !line.IsEllipsisTrimmed
                        && (layout.IsRtl || (line.Text.IndexOf(' ') >= 0 && ContainsComplexScriptOrSymbol(line.Text)));
                    GridFitAdvanceMode lineAdvanceMode = layout.IsVertical
                        ? GridFitAdvanceMode.PureGdi
                        : (gridFitLine && useUniscribeHybrid && advanceMode == GridFitAdvanceMode.PureGdi
                            ? GridFitAdvanceMode.ClearTypeHybrid
                            : advanceMode);
                    float lineDrawWidthFactor = layout.IsVertical ? 1f : drawWidthFactor;
                    bool effectiveGridFit = !layout.IsVertical && gridFitLine;

                    float effectiveDrawWidth = effectiveGridFit
                        ? MeasureGridFitWidth(gdiMetricsFont, linearMetricsFont, line.Text, lineAdvanceMode, lineDrawWidthFactor, pixelSize, allowFallback, firstTabOffset, tabStops)
                        : (!useGridFit && MathF.Abs(lineDrawWidthFactor - 1f) > 0.001f
                            ? MeasureScaledLinearWidth(linearMetricsFont, line.Text, lineDrawWidthFactor, allowFallback, firstTabOffset, tabStops)
                            : line.DrawWidth);

                    float primaryOrigin = layout.IsVertical ? layoutRectangle.Top : layoutRectangle.Left;
                    float primarySpan = layout.IsVertical ? layoutRectangle.Height : layoutRectangle.Width;
                    float linePrimaryStart = ComputePrimaryStart(
                        primaryOrigin,
                        primarySpan,
                        effectiveDrawWidth,
                        layout.HorizontalInset,
                        layout.HasPrimaryBound,
                        alignment,
                        !layout.IsVertical && layout.IsRtl);
                    if (!layout.IsVertical && fitBlackBox && alignment == StringAlignment.Near && !layout.IsRtl)
                    {
                        linePrimaryStart = ApplyFitBlackBoxLeft(skFont, line.Text[0], linePrimaryStart, layoutRectangle.Left);
                    }

                    float secStart = layout.IsVertical
                        ? (layout.IsRtl ? blockStart + (lineCount - 1 - i) * lineHeight : blockStart + i * lineHeight)
                        : blockStart + i * lineHeight;
                    float secThickness = i == lineCount - 1
                        ? (-metrics.Ascent + metrics.Descent)
                        : lineHeight;

                    // Collect contiguous visual character spans belonging to [rangeStart, rangeEnd).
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
                            ? MeasurePrefixWidth(gdiMetricsFont, linearMetricsFont, skFont, line.Text, spanStart, effectiveGridFit, useGridFit, lineAdvanceMode, lineDrawWidthFactor, pixelSize, allowFallback, firstTabOffset, tabStops)
                            : 0f;
                        float p1 = MeasurePrefixWidth(gdiMetricsFont, linearMetricsFont, skFont, line.Text, visIdx, effectiveGridFit, useGridFit, lineAdvanceMode, lineDrawWidthFactor, pixelSize, allowFallback, firstTabOffset, tabStops);
                        if (p1 <= p0)
                        {
                            continue;
                        }

                        if (!layout.IsVertical)
                        {
                            float rx0 = MathF.Round(linePrimaryStart + p0);
                            float rx1 = MathF.Round(linePrimaryStart + p1);
                            float ry0 = MathF.Ceiling(secStart - 0.001f);
                            float ry1 = i < lineCount - 1
                                ? MathF.Ceiling(blockStart + (i + 1) * lineHeight - 0.001f)
                                : MathF.Round(secStart + secThickness);
                            if (rx1 > rx0 && ry1 > ry0)
                            {
                                region.Union(new RectangleF(rx0, ry0, rx1 - rx0, ry1 - ry0));
                            }
                        }
                        else
                        {
                            float rx0 = MathF.Round(secStart);
                            float rx1 = MathF.Round(secStart + secThickness);
                            float ry0 = MathF.Round(linePrimaryStart + p0);
                            float ry1 = MathF.Round(linePrimaryStart + p1);
                            if (rx1 > rx0 && ry1 > ry0)
                            {
                                region.Union(new RectangleF(rx0, ry0, rx1 - rx0, ry1 - ry0));
                            }
                        }
                    }
                }
            }

            if (shouldClipRegion)
            {
                region.Intersect(layoutRectangle);
            }

            results[r] = region;
        }

        return results;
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
        var layout = Layout(text.AsSpan(), font, layoutRectangle.Size, format);
        if (layout.Lines.Count == 0)
        {
            return;
        }

        var skFont = font.GetSKFont();
        var metrics = font.GetSKFontMetrics();
        var flags = format?.FormatFlags ?? 0;
        var alignment = format?.Alignment ?? StringAlignment.Near;
        var lineAlignment = format?.LineAlignment ?? StringAlignment.Near;
        bool isTypographic = format?.IsGenericTypographic ?? false;
        bool fitBlackBox = (flags & StringFormatFlags.FitBlackBox) == 0;
        bool allowFallback = (flags & StringFormatFlags.NoFontFallback) == 0;
        float firstTabOffset = format?.FirstTabOffsetInternal ?? 0f;
        float[]? tabStops = format?.TabStopsInternal;
        float pathWidthFactor = isTypographic ? 1f : GenericDefaultWidthFactor;

        float lineHeight = layout.LineHeight;
        float baselineOffset = -metrics.Ascent;
        float blockSecondarySize = layout.Lines.Count * lineHeight + (lineAlignment != StringAlignment.Near ? layout.VerticalPad : 0f);

        float underlineThickness = MathF.Max(1f, metrics.UnderlineThickness ?? (skFont.Size * 0.08f));
        float underlineOffset = metrics.UnderlinePosition ?? MathF.Max(1f, skFont.Size * 0.14f);
        float strikeOffset = metrics.StrikeoutPosition ?? (-skFont.Size * 0.3f);
        float strikeThickness = MathF.Max(1f, metrics.StrikeoutThickness ?? underlineThickness);

        var ptsBuf = new SKPoint[4];
        bool typefaceHasKerning = TrueTypeKerningCache.HasKerning(skFont.Typeface);

        if (!layout.IsVertical)
        {
            float blockTop = ComputeSecondaryStart(
                layoutRectangle.Top,
                layoutRectangle.Height,
                blockSecondarySize,
                layout.HasSecondaryBound,
                lineAlignment,
                reverseOrder: false);

            for (int i = 0; i < layout.Lines.Count; i++)
            {
                var line = layout.Lines[i];
                if (line.Text.Length == 0)
                {
                    continue;
                }

                bool hasTabs = line.Text.IndexOf('\t') >= 0;
                ushort[]? cachedGlyphs = null;
                float[]? cachedWidths = null;
                float lineDrawW;
                bool needsFallback = allowFallback && !AsciiGlyphMetricsCache.IsPureAscii(line.Text.AsSpan())
                    && TextFallbackResolver.SegmentFallbackRuns(skFont, line.Text.AsSpan()) is not null;

                if (!hasTabs && !needsFallback && (typefaceHasKerning || MathF.Abs(pathWidthFactor - 1f) >= 0.001f) && line.Text.Length > 1)
                {
                    cachedGlyphs = skFont.GetGlyphs(line.Text);
                    cachedWidths = skFont.GetGlyphWidths(cachedGlyphs);
                    lineDrawW = MeasurePathGlyphsWidth(skFont.Typeface, cachedGlyphs, cachedWidths, skFont.Size, pathWidthFactor, typefaceHasKerning);
                }
                else
                {
                    lineDrawW = MeasurePathLineWidth(skFont, line.Text, pathWidthFactor, allowFallback, firstTabOffset, tabStops);
                }

                // GDI+ AddString computes kerning over the full paragraph before wrapping, so a character-wrapped
                // line still carries the kern pair against the first glyph of the continuation line in its advance.
                if (i + 1 < layout.Lines.Count
                    && layout.Lines[i + 1].Text.Length > 0
                    && line.SourceEnd == layout.Lines[i + 1].SourceStart
                    && !char.IsWhiteSpace(line.Text[^1])
                    && !char.IsWhiteSpace(layout.Lines[i + 1].Text[0])
                    && typefaceHasKerning)
                {
                    ushort lastG = cachedGlyphs is { Length: > 0 } ? cachedGlyphs[^1] : skFont.GetGlyph(line.Text[^1]);
                    ushort nextG = skFont.GetGlyph(layout.Lines[i + 1].Text[0]);
                    lineDrawW += TrueTypeKerningCache.GetKerningPixels(skFont.Typeface, lastG, nextG, skFont.Size);
                }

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
                    lineX = ApplyFitBlackBoxLeft(skFont, line.Text[0], lineX, layoutRectangle.Left);
                }
                float baselineY = blockTop + i * lineHeight + baselineOffset;

                float renderedWidth = AppendLineToPath(
                    skFont, line.Text, lineX, baselineY, pathWidthFactor, allowFallback,
                    firstTabOffset, tabStops, points, types, ptsBuf, cachedGlyphs, cachedWidths,
                    isVertical: false, vertOriginX: 0f, vertOriginY: 0f);

                AppendPathDecorations(
                    skFont, font, line, lineX, baselineY, renderedWidth, pathWidthFactor, allowFallback,
                    firstTabOffset, tabStops, underlineOffset, underlineThickness, strikeOffset, strikeThickness,
                    points, types, isVertical: false, vertOriginX: 0f, vertOriginY: 0f);
            }
        }
        else
        {
            float blockLeft = ComputeSecondaryStart(
                layoutRectangle.Left,
                layoutRectangle.Width,
                blockSecondarySize,
                layout.HasSecondaryBound,
                lineAlignment,
                reverseOrder: layout.IsRtl);

            int count = layout.Lines.Count;
            for (int i = 0; i < count; i++)
            {
                var line = layout.Lines[i];
                if (line.Text.Length == 0)
                {
                    continue;
                }

                float colX = layout.IsRtl
                    ? blockLeft + (count - 1 - i) * lineHeight
                    : blockLeft + i * lineHeight;
                float vertBaselineX = layout.IsRtl
                    ? colX + lineHeight - baselineOffset
                    : colX + metrics.Descent + layout.VerticalPad;
                float lineDrawW = MeasurePathLineWidth(skFont, line.Text, pathWidthFactor, allowFallback, firstTabOffset, tabStops);
                float lineOffset = ComputePrimaryStart(
                    0f,
                    layoutRectangle.Height,
                    lineDrawW,
                    layout.HorizontalInset,
                    layout.HasPrimaryBound,
                    alignment,
                    isRtl: false);

                float renderedWidth = AppendLineToPath(
                    skFont, line.Text, lineOffset, 0f, pathWidthFactor, allowFallback,
                    firstTabOffset, tabStops, points, types, ptsBuf, null, null,
                    isVertical: true, vertOriginX: vertBaselineX, vertOriginY: layoutRectangle.Top);

                AppendPathDecorations(
                    skFont, font, line, lineOffset, 0f, renderedWidth, pathWidthFactor, allowFallback,
                    firstTabOffset, tabStops, underlineOffset, underlineThickness, strikeOffset, strikeThickness,
                    points, types, isVertical: true, vertOriginX: vertBaselineX, vertOriginY: layoutRectangle.Top);
            }
        }
    }

    private static float AppendLineToPath(
        SKFont skFont,
        string lineText,
        float lineX,
        float baselineY,
        float pathWidthFactor,
        bool allowFallback,
        float firstTabOffset,
        float[]? tabStops,
        List<PointF> points,
        List<byte> types,
        SKPoint[] ptsBuf,
        ushort[]? cachedGlyphs,
        float[]? cachedWidths,
        bool isVertical,
        float vertOriginX,
        float vertOriginY)
    {
        int startPointIndex = points.Count;
        float renderedWidth;
        if (lineText.IndexOf('\t') < 0)
        {
            renderedWidth = AppendSpacedTextPath(skFont, lineText, lineX, baselineY, pathWidthFactor, allowFallback, points, types, ptsBuf, cachedGlyphs, cachedWidths);
        }
        else
        {
            float cursorX = 0f;
            float defaultTab = skFont.Size * 4f;
            int segStart = 0;
            for (int k = 0; k <= lineText.Length; k++)
            {
                if (k == lineText.Length || lineText[k] == '\t')
                {
                    if (k > segStart)
                    {
                        string seg = lineText.Substring(segStart, k - segStart);
                        cursorX += AppendSpacedTextPath(skFont, seg, lineX + cursorX, baselineY, pathWidthFactor, allowFallback, points, types, ptsBuf, null, null);
                    }
                    if (k < lineText.Length)
                    {
                        cursorX = ComputeNextTabStop(cursorX, firstTabOffset, tabStops, defaultTab);
                    }
                    segStart = k + 1;
                }
            }
            renderedWidth = cursorX;
        }

        if (isVertical)
        {
            RotatePointsClockwise90(points, startPointIndex, vertOriginX, vertOriginY);
        }

        return renderedWidth;
    }

    private static void AppendPathDecorations(
        SKFont skFont,
        Font font,
        LayoutLine line,
        float lineX,
        float baselineY,
        float renderedWidth,
        float pathWidthFactor,
        bool allowFallback,
        float firstTabOffset,
        float[]? tabStops,
        float underlineOffset,
        float underlineThickness,
        float strikeOffset,
        float strikeThickness,
        List<PointF> points,
        List<byte> types,
        bool isVertical,
        float vertOriginX,
        float vertOriginY)
    {
        if (!font.Underline && !font.Strikeout && line.HotkeyFlags is null)
        {
            return;
        }

        int startPointIndex = points.Count;
        if (font.Underline && renderedWidth > 0f)
        {
            AppendClosedRectContour(points, types, lineX, baselineY + underlineOffset, renderedWidth, underlineThickness);
        }
        else if (line.HotkeyFlags is not null)
        {
            var flags = line.HotkeyFlags;
            int len = Math.Min(flags.Length, line.Text.Length);
            int k = 0;
            while (k < len)
            {
                if (!flags[k]) { k++; continue; }
                int runStart = k;
                while (k < len && flags[k])
                {
                    k++;
                }

                float x0 = runStart > 0
                    ? MeasurePathLineWidth(skFont, line.Text[..runStart], pathWidthFactor, allowFallback, firstTabOffset, tabStops)
                    : 0f;
                float x1 = MeasurePathLineWidth(skFont, line.Text[..k], pathWidthFactor, allowFallback, firstTabOffset, tabStops);
                if (x1 > x0)
                {
                    AppendClosedRectContour(points, types, lineX + x0, baselineY + underlineOffset, x1 - x0, underlineThickness);
                }
            }
        }

        if (font.Strikeout && renderedWidth > 0f)
        {
            AppendClosedRectContour(points, types, lineX, baselineY + strikeOffset, renderedWidth, strikeThickness);
        }

        if (isVertical && points.Count > startPointIndex)
        {
            RotatePointsClockwise90(points, startPointIndex, vertOriginX, vertOriginY);
        }
    }

    private static void AppendClosedRectContour(List<PointF> points, List<byte> types, float x, float y, float w, float h)
    {
        points.Add(new PointF(x, y));
        types.Add(PathGeometryHelper.TypeStart);
        points.Add(new PointF(x + w, y));
        types.Add(PathGeometryHelper.TypeLine);
        points.Add(new PointF(x + w, y + h));
        types.Add(PathGeometryHelper.TypeLine);
        points.Add(new PointF(x, y + h));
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

    private static float MeasurePathLineWidth(SKFont skFont, string text, float widthFactor, bool allowFallback, float firstTabOffset, float[]? tabStops)
    {
        if (text.IndexOf('\t') < 0)
        {
            return MeasurePathSpanWidth(skFont, text, widthFactor, allowFallback);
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
                    cursorX += MeasurePathSpanWidth(skFont, text.Substring(segStart, k - segStart), widthFactor, allowFallback);
                }
                if (k < text.Length)
                {
                    cursorX = ComputeNextTabStop(cursorX, firstTabOffset, tabStops, defaultTab);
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
        SKFont skFont,
        string text,
        float x,
        float baselineY,
        float widthFactor,
        bool allowFallback,
        List<PointF> points,
        List<byte> types,
        SKPoint[] ptsBuf,
        ushort[]? precomputedGlyphs,
        float[]? precomputedWidths)
    {
        if (allowFallback && precomputedGlyphs is null && !AsciiGlyphMetricsCache.IsPureAscii(text.AsSpan()))
        {
            var runs = TextFallbackResolver.SegmentFallbackRuns(skFont, text.AsSpan());
            if (runs is not null)
            {
                float cx = x;
                for (int r = 0; r < runs.Count; r++)
                {
                    var (start, length, tf) = runs[r];
                    string sub = text.Substring(start, length);
                    if (ReferenceEquals(tf, skFont.Typeface))
                    {
                        cx += AppendSpacedTextPathSingleFont(skFont, sub, cx, baselineY, widthFactor, points, types, ptsBuf, null, null);
                    }
                    else
                    {
                        using var fbFont = TextFallbackResolver.CreateDerivedFont(skFont, tf);
                        cx += AppendSpacedTextPathSingleFont(fbFont, sub, cx, baselineY, widthFactor, points, types, ptsBuf, null, null);
                    }
                }
                return cx - x;
            }
        }

        return AppendSpacedTextPathSingleFont(skFont, text, x, baselineY, widthFactor, points, types, ptsBuf, precomputedGlyphs, precomputedWidths);
    }

    private static float AppendSpacedTextPathSingleFont(
        SKFont skFont,
        string text,
        float x,
        float baselineY,
        float widthFactor,
        List<PointF> points,
        List<byte> types,
        SKPoint[] ptsBuf,
        ushort[]? precomputedGlyphs,
        float[]? precomputedWidths)
    {
        var typeface = skFont.Typeface;
        var kernMap = text.Length > 1 ? TrueTypeKerningCache.GetMap(typeface) : TrueTypeKerningCache.KerningMap.Empty;
        bool hasKerning = !kernMap.IsEmpty;
        if (!hasKerning && (MathF.Abs(widthFactor - 1f) < 0.001f || text.Length <= 1))
        {
            using var textPath = skFont.GetTextPath(text, new SKPoint(x, baselineY));
            PathGeometryHelper.AppendSKPath(textPath, points, types, connectFirstFigure: false, 0f, 0f, ptsBuf);
            return skFont.MeasureText(text) * widthFactor;
        }

        var glyphs = precomputedGlyphs ?? skFont.GetGlyphs(text);
        var widths = precomputedWidths ?? skFont.GetGlyphWidths(glyphs);
        float cursorX = x;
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
                PathGeometryHelper.AppendSKPath(gp, points, types, connectFirstFigure: false, cursorX, baselineY, ptsBuf);
            }

            cursorX += widths[i] * widthFactor;
        }

        return cursorX - x;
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

    private static void DrawLineWithDecorations(
        SKCanvas canvas,
        SKSurface? surface,
        int textContrast,
        SKFont gdiMetricsFont,
        SKFont linearMetricsFont,
        SKFont skFont,
        SKFontMetrics metrics,
        Font font,
        SKPaint paint,
        LayoutLine line,
        float x,
        float baselineY,
        bool useGridFit,
        GridFitAdvanceMode advanceMode,
        float drawWidthFactor,
        float exactPixelSize,
        bool allowFallback,
        float firstTabOffset,
        float[]? tabStops,
        bool forceLinearAdvances = false)
    {
        float renderedWidth;
        float[]? glyphXs = null;
        bool hasTabs = line.Text.IndexOf('\t') >= 0;

        if (hasTabs)
        {
            renderedWidth = DrawTabbedLine(canvas, surface, textContrast, gdiMetricsFont, linearMetricsFont, skFont, paint, line.Text, x, baselineY, useGridFit, advanceMode, drawWidthFactor, exactPixelSize, allowFallback, firstTabOffset, tabStops);
        }
        else if (line.Text.Length > 0 && allowFallback && !AsciiGlyphMetricsCache.IsPureAscii(line.Text.AsSpan())
            && TextFallbackResolver.SegmentFallbackRuns(skFont, line.Text.AsSpan()) is { } fallbackRuns)
        {
            renderedWidth = DrawFallbackRuns(canvas, surface, textContrast, skFont, paint, line.Text, fallbackRuns, x, baselineY, useGridFit, drawWidthFactor);
        }
        else if (useGridFit && line.Text.Length > 0)
        {
            float snappedX = MathF.Floor(x + 0.5f);
            var builder = t_blobBuilder ??= new SKTextBlobBuilder();
            if (line.HotkeyFlags is null
                && line.Text.Length <= 128
                && AsciiGlyphMetricsCache.IsPureAscii(line.Text.AsSpan())
                && AsciiGlyphMetricsCache.GetOrCreate(gdiMetricsFont, linearMetricsFont) is { } asciiCache)
            {
                int len = line.Text.Length;
                Span<ushort> glyphs = stackalloc ushort[len];
                Span<float> xs = stackalloc float[len];
                renderedWidth = ComputeAsciiHybridPositions(asciiCache, line.Text.AsSpan(), snappedX, advanceMode, drawWidthFactor, exactPixelSize, glyphs, xs) - snappedX;
                builder.AddHorizontalRun(glyphs, skFont, xs, baselineY);
                using var blob = builder.Build();
                if (blob is not null && !ClearTypeTextBlender.TryDrawBlob(canvas, surface, blob, skFont, paint, textContrast))
                {
                    canvas.DrawText(blob, 0f, 0f, paint);
                }
            }
            else
            {
                var glyphs = skFont.GetGlyphs(line.Text);
                glyphXs = ComputeHybridGlyphPositions(gdiMetricsFont, linearMetricsFont, line.Text, glyphs, snappedX, advanceMode, drawWidthFactor, exactPixelSize);
                renderedWidth = glyphXs[glyphs.Length] - glyphXs[0];
                builder.AddHorizontalRun(glyphs, skFont, glyphXs.AsSpan(0, glyphs.Length), baselineY);
                using var blob = builder.Build();
                if (blob is not null && !ClearTypeTextBlender.TryDrawBlob(canvas, surface, blob, skFont, paint, textContrast))
                {
                    canvas.DrawText(blob, 0f, 0f, paint);
                }
            }
        }
        else if ((forceLinearAdvances || MathF.Abs(drawWidthFactor - 1f) > 0.001f) && line.Text.Length > 0 && IsSimpleLatin(line.Text))
        {
            var glyphs = skFont.GetGlyphs(line.Text);
            var linWidths = linearMetricsFont.GetGlyphWidths(glyphs);
            glyphXs = new float[glyphs.Length + 1];
            float cx = x;
            for (int i = 0; i < glyphs.Length; i++)
            {
                glyphXs[i] = cx;
                cx += linWidths[i] * drawWidthFactor;
            }
            glyphXs[glyphs.Length] = cx;
            renderedWidth = cx - x;

            var builder = t_blobBuilder ??= new SKTextBlobBuilder();
            builder.AddHorizontalRun(glyphs, skFont, glyphXs.AsSpan(0, glyphs.Length), baselineY);
            using var blob = builder.Build();
            if (blob is not null && !ClearTypeTextBlender.TryDrawBlob(canvas, surface, blob, skFont, paint, textContrast))
            {
                canvas.DrawText(blob, 0f, 0f, paint);
            }
        }
        else
        {
            if (!ClearTypeTextBlender.TryDrawText(canvas, surface, line.Text, x, baselineY, skFont, paint, textContrast))
            {
                canvas.DrawText(line.Text, x, baselineY, SKTextAlign.Left, skFont, paint);
            }
            renderedWidth = skFont.MeasureText(line.Text);
        }

        float underlineThickness = MathF.Max(1f, MathF.Round(metrics.UnderlineThickness ?? (skFont.Size * 0.08f)));
        float rawUnderlineOffset = metrics.UnderlinePosition ?? MathF.Max(1f, skFont.Size * 0.14f);
        float underlineY = underlineThickness >= 2f
            ? MathF.Floor(baselineY + rawUnderlineOffset)
            : MathF.Round(baselineY + rawUnderlineOffset);

        bool prevAntialias = paint.IsAntialias;
        if (font.Underline || line.HotkeyFlags is not null || font.Strikeout)
        {
            paint.IsAntialias = false;
        }

        try
        {
            if (font.Underline && renderedWidth > 0f)
            {
                canvas.DrawRect(MathF.Floor(x + 0.5f), underlineY, MathF.Round(renderedWidth), underlineThickness, paint);
            }
            else if (line.HotkeyFlags is not null)
            {
                var flags = line.HotkeyFlags;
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
                        startX = x + (runStart > 0 ? skFont.MeasureText(line.Text.AsSpan(0, runStart)) : 0f);
                        endX = x + skFont.MeasureText(line.Text.AsSpan(0, k));
                    }

                    float runW = MathF.Max(1f, MathF.Round(endX - startX));
                    canvas.DrawRect(MathF.Floor(startX + 0.5f), underlineY, runW, underlineThickness, paint);
                }
            }

            if (font.Strikeout && renderedWidth > 0f)
            {
                float strikeY = MathF.Round(baselineY + (metrics.StrikeoutPosition ?? (-skFont.Size * 0.3f)));
                float strikeThickness = MathF.Max(1f, MathF.Round(metrics.StrikeoutThickness ?? underlineThickness));
                canvas.DrawRect(MathF.Floor(x + 0.5f), strikeY, MathF.Round(renderedWidth), strikeThickness, paint);
            }
        }
        finally
        {
            paint.IsAntialias = prevAntialias;
        }
    }

    private static float DrawFallbackRuns(
        SKCanvas canvas,
        SKSurface? surface,
        int textContrast,
        SKFont primaryFont,
        SKPaint paint,
        string text,
        List<(int Start, int Length, SKTypeface Typeface)> runs,
        float x,
        float baselineY,
        bool useGridFit,
        float drawWidthFactor)
    {
        float cx = useGridFit ? MathF.Floor(x + 0.5f) : x;
        float startX = cx;
        for (int r = 0; r < runs.Count; r++)
        {
            var (start, length, tf) = runs[r];
            string sub = text.Substring(start, length);
            if (ReferenceEquals(tf, primaryFont.Typeface))
            {
                if (!ClearTypeTextBlender.TryDrawText(canvas, surface, sub, cx, baselineY, primaryFont, paint, textContrast))
                {
                    canvas.DrawText(sub, cx, baselineY, SKTextAlign.Left, primaryFont, paint);
                }
                cx += primaryFont.MeasureText(sub) * (!useGridFit ? drawWidthFactor : 1f);
            }
            else
            {
                using var fbFont = TextFallbackResolver.CreateDerivedFont(primaryFont, tf);
                if (!ClearTypeTextBlender.TryDrawText(canvas, surface, sub, cx, baselineY, fbFont, paint, textContrast))
                {
                    canvas.DrawText(sub, cx, baselineY, SKTextAlign.Left, fbFont, paint);
                }
                cx += fbFont.MeasureText(sub) * (!useGridFit ? drawWidthFactor : 1f);
            }
        }

        return cx - startX;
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

    private static float DrawTabbedLine(
        SKCanvas canvas,
        SKSurface? surface,
        int textContrast,
        SKFont gdiMetricsFont,
        SKFont linearMetricsFont,
        SKFont skFont,
        SKPaint paint,
        string text,
        float x,
        float baselineY,
        bool useGridFit,
        GridFitAdvanceMode advanceMode,
        float drawWidthFactor,
        float exactPixelSize,
        bool allowFallback,
        float firstTabOffset,
        float[]? tabStops)
    {
        float cursorX = 0f;
        float defaultTab = skFont.Size * 4f;
        int segStart = 0;
        var builder = t_blobBuilder ??= new SKTextBlobBuilder();
        Span<ushort> asciiGlyphsBuf = stackalloc ushort[128];
        Span<float> asciiXsBuf = stackalloc float[128];
        for (int k = 0; k <= text.Length; k++)
        {
            if (k == text.Length || text[k] == '\t')
            {
                if (k > segStart)
                {
                    string seg = text.Substring(segStart, k - segStart);
                    float drawX = x + cursorX;
                    if (allowFallback && !AsciiGlyphMetricsCache.IsPureAscii(seg.AsSpan())
                        && TextFallbackResolver.SegmentFallbackRuns(skFont, seg.AsSpan()) is { } fbRuns)
                    {
                        cursorX += DrawFallbackRuns(canvas, surface, textContrast, skFont, paint, seg, fbRuns, drawX, baselineY, useGridFit, drawWidthFactor);
                    }
                    else if (useGridFit)
                    {
                        bool followedByTab = k < text.Length;
                        float segTolerance = followedByTab ? 0f : exactPixelSize;
                        float snappedX = MathF.Floor(drawX + 0.5f);
                        if (seg.Length <= 128
                            && AsciiGlyphMetricsCache.IsPureAscii(seg.AsSpan())
                            && AsciiGlyphMetricsCache.GetOrCreate(gdiMetricsFont, linearMetricsFont) is { } asciiCache)
                        {
                            var glyphs = asciiGlyphsBuf[..seg.Length];
                            var xs = asciiXsBuf[..seg.Length];
                            float endX = ComputeAsciiHybridPositions(asciiCache, seg.AsSpan(), snappedX, advanceMode, drawWidthFactor, segTolerance, glyphs, xs);
                            builder.AddHorizontalRun(glyphs, skFont, xs, baselineY);
                            using var blob = builder.Build();
                            if (blob is not null && !ClearTypeTextBlender.TryDrawBlob(canvas, surface, blob, skFont, paint, textContrast))
                            {
                                canvas.DrawText(blob, 0f, 0f, paint);
                            }
                            cursorX += endX - snappedX;
                        }
                        else
                        {
                            var glyphs = skFont.GetGlyphs(seg);
                            var xs = ComputeHybridGlyphPositions(gdiMetricsFont, linearMetricsFont, seg, glyphs, snappedX, advanceMode, drawWidthFactor, segTolerance);
                            builder.AddHorizontalRun(glyphs, skFont, xs.AsSpan(0, glyphs.Length), baselineY);
                            using var blob = builder.Build();
                            if (blob is not null && !ClearTypeTextBlender.TryDrawBlob(canvas, surface, blob, skFont, paint, textContrast))
                            {
                                canvas.DrawText(blob, 0f, 0f, paint);
                            }
                            cursorX += xs[glyphs.Length] - xs[0];
                        }
                    }
                    else
                    {
                        if (!ClearTypeTextBlender.TryDrawText(canvas, surface, seg, drawX, baselineY, skFont, paint, textContrast))
                        {
                            canvas.DrawText(seg, drawX, baselineY, SKTextAlign.Left, skFont, paint);
                        }
                        cursorX += skFont.MeasureText(seg) * drawWidthFactor;
                    }
                }

                if (k < text.Length)
                {
                    cursorX = ComputeNextTabStop(cursorX, firstTabOffset, tabStops, defaultTab);
                }

                segStart = k + 1;
            }
        }

        return cursorX;
    }

    private static float MeasurePrefixWidth(
        SKFont gdiMetricsFont,
        SKFont linearMetricsFont,
        SKFont skFont,
        string lineText,
        int length,
        bool gridFitLine,
        bool useGridFit,
        GridFitAdvanceMode advanceMode,
        float drawWidthFactor,
        float exactPixelSize,
        bool allowFallback,
        float firstTabOffset,
        float[]? tabStops)
    {
        if (length <= 0)
        {
            return 0f;
        }

        if (!gridFitLine)
        {
            string sub = length == lineText.Length ? lineText : lineText[..length];
            if (!useGridFit && MathF.Abs(drawWidthFactor - 1f) > 0.001f)
            {
                return MeasureScaledLinearWidth(linearMetricsFont, sub, drawWidthFactor, allowFallback, firstTabOffset, tabStops);
            }
            return MeasureSpanWidth(skFont, sub.AsSpan(), null, 0, measureTrailingSpaces: true, allowFallback, firstTabOffset, tabStops);
        }

        if (lineText.IndexOf('\t') < 0)
        {
            if (allowFallback && !AsciiGlyphMetricsCache.IsPureAscii(lineText.AsSpan())
                && TextFallbackResolver.SegmentFallbackRuns(skFont, lineText.AsSpan()) is not null)
            {
                string sub = length == lineText.Length ? lineText : lineText[..length];
                return MeasureSpanWidth(skFont, sub.AsSpan(), null, 0, measureTrailingSpaces: true, allowFallback: true, firstTabOffset, tabStops);
            }

            if (lineText.Length <= 256
                && AsciiGlyphMetricsCache.IsPureAscii(lineText.AsSpan())
                && AsciiGlyphMetricsCache.GetOrCreate(gdiMetricsFont, linearMetricsFont) is { } asciiCache)
            {
                Span<ushort> glyphs = stackalloc ushort[lineText.Length];
                Span<float> xs = stackalloc float[lineText.Length];
                float endX = ComputeAsciiHybridPositions(asciiCache, lineText.AsSpan(), 0f, advanceMode, drawWidthFactor, exactPixelSize, glyphs, xs);
                return length < lineText.Length ? xs[length] : endX;
            }

            var allGlyphs = gdiMetricsFont.GetGlyphs(lineText);
            var allXs = ComputeHybridGlyphPositions(gdiMetricsFont, linearMetricsFont, lineText, allGlyphs, 0f, advanceMode, drawWidthFactor, exactPixelSize);
            return length < allXs.Length ? allXs[length] : allXs[^1];
        }

        string prefix = length == lineText.Length ? lineText : lineText[..length];
        return MeasureGridFitWidth(gdiMetricsFont, linearMetricsFont, prefix, advanceMode, drawWidthFactor, exactPixelSize, allowFallback, firstTabOffset, tabStops);
    }

    private static float MeasureGridFitWidth(
        SKFont gdiMetricsFont,
        SKFont linearMetricsFont,
        string text,
        GridFitAdvanceMode advanceMode,
        float drawWidthFactor,
        float exactPixelSize,
        bool allowFallback = true,
        float firstTabOffset = 0f,
        float[]? tabStops = null)
    {
        if (text.IndexOf('\t') >= 0)
        {
            float cursorX = 0f;
            float defaultTab = gdiMetricsFont.Size * 4f;
            int segStart = 0;
            for (int k = 0; k <= text.Length; k++)
            {
                if (k == text.Length || text[k] == '\t')
                {
                    if (k > segStart)
                    {
                        float segTolerance = k < text.Length ? 0f : exactPixelSize;
                        cursorX += MeasureGridFitWidth(gdiMetricsFont, linearMetricsFont, text.Substring(segStart, k - segStart), advanceMode, drawWidthFactor, segTolerance, allowFallback);
                    }
                    if (k < text.Length)
                    {
                        cursorX = ComputeNextTabStop(cursorX, firstTabOffset, tabStops, defaultTab);
                    }
                    segStart = k + 1;
                }
            }
            return cursorX;
        }

        if (allowFallback && !AsciiGlyphMetricsCache.IsPureAscii(text.AsSpan())
            && TextFallbackResolver.SegmentFallbackRuns(gdiMetricsFont, text.AsSpan()) is not null)
        {
            return MeasureSpanWidth(gdiMetricsFont, text.AsSpan(), null, 0, measureTrailingSpaces: true, allowFallback: true, firstTabOffset, tabStops);
        }

        if (AsciiGlyphMetricsCache.IsPureAscii(text.AsSpan())
            && AsciiGlyphMetricsCache.GetOrCreate(gdiMetricsFont, linearMetricsFont) is { } asciiCache)
        {
            return MeasureAsciiHybridWidth(asciiCache, text.AsSpan(), advanceMode, drawWidthFactor, exactPixelSize);
        }

        var glyphs = gdiMetricsFont.GetGlyphs(text);
        var xs = ComputeHybridGlyphPositions(gdiMetricsFont, linearMetricsFont, text, glyphs, 0f, advanceMode, drawWidthFactor, exactPixelSize);
        return xs[glyphs.Length];
    }

    private const float EllipsisExactToleranceSentinel = -2f;

    private static void ComputeReconciliationBudget(
        float idealTotal,
        float deviceTotal,
        float tolerancePx,
        int spaceCount,
        float baseSpaceWidth,
        bool allowZeroSpaceCharExtra,
        out int spaceExtra,
        out int charExtra)
    {
        spaceExtra = 0;
        charExtra = 0;
        bool isEllipsisExact = tolerancePx == EllipsisExactToleranceSentinel;
        if (tolerancePx < 0f && !isEllipsisExact)
        {
            return;
        }

        // GDI+ allows up to tolerancePx (1.0 em normally, 0 for segments preceding a tab stop or ellipsis-trimmed lines)
        // of device-vs-ideal shrinkage before expanding spaces.
        float effectiveTolerance = isEllipsisExact ? 0f : tolerancePx;
        float excess = (idealTotal - deviceTotal) - effectiveTolerance;
        if (excess <= 0f)
        {
            return;
        }

        int totalExtra = effectiveTolerance == 0f
            ? (int)MathF.Round(excess)
            : (int)MathF.Ceiling(excess);
        if (totalExtra <= 0)
        {
            return;
        }

        if (spaceCount > 0)
        {
            int maxPerSpace = Math.Max(5, (int)MathF.Ceiling(baseSpaceWidth) + 1);
            spaceExtra = Math.Min(totalExtra, spaceCount * maxPerSpace);
            charExtra = totalExtra - spaceExtra;
        }
        else if (isEllipsisExact && allowZeroSpaceCharExtra)
        {
            charExtra = totalExtra;
        }
    }

    private static float MeasureAsciiHybridWidth(
        AsciiGlyphMetricsCache cache,
        ReadOnlySpan<char> text,
        GridFitAdvanceMode advanceMode,
        float drawWidthFactor,
        float exactPixelSize)
    {
        float cx = 0f;
        float idealX = 0f;
        var gdiWidths = cache.GdiWidths;
        var linWidths = cache.LinearWidths;

        if (advanceMode is GridFitAdvanceMode.PureGdi or GridFitAdvanceMode.ClearTypeRoundEach or GridFitAdvanceMode.ClearTypeRoundSpace)
        {
            bool roundEach = advanceMode == GridFitAdvanceMode.ClearTypeRoundEach;
            bool roundSpaceOnly = advanceMode == GridFitAdvanceMode.ClearTypeRoundSpace;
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

            ComputeReconciliationBudget(idealX * drawWidthFactor, cx, exactPixelSize, spaceCount, baseSpaceW, advanceMode == GridFitAdvanceMode.PureGdi, out int spaceExtra, out int charExtra);
            return cx + spaceExtra + charExtra;
        }

        if (advanceMode == GridFitAdvanceMode.FixedPitchHybrid)
        {
            for (int i = 0; i < text.Length; i++)
            {
                idealX += linWidths[text[i]] * drawWidthFactor;
                cx = MathF.Floor(idealX + 0.5f);
            }
            return cx;
        }

        const float Threshold = 1.5f;
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            idealX += linWidths[ch] * drawWidthFactor;
            if (ch == ' ')
            {
                cx = MathF.Floor(idealX + 0.5f);
            }
            else
            {
                cx += gdiWidths[ch];
                float err = idealX - cx;
                if (err >= Threshold)
                {
                    cx += 1f;
                }
                else if (err <= -Threshold)
                {
                    cx -= 1f;
                }
            }
        }

        return cx;
    }

    private static float ComputeAsciiHybridPositions(
        AsciiGlyphMetricsCache cache,
        ReadOnlySpan<char> text,
        float startX,
        GridFitAdvanceMode advanceMode,
        float drawWidthFactor,
        float exactPixelSize,
        Span<ushort> glyphsOut,
        Span<float> xsOut)
    {
        float cx = startX;
        float idealX = startX;
        var cachedGlyphs = cache.Glyphs;
        var gdiWidths = cache.GdiWidths;
        var linWidths = cache.LinearWidths;

        if (advanceMode is GridFitAdvanceMode.PureGdi or GridFitAdvanceMode.ClearTypeRoundEach or GridFitAdvanceMode.ClearTypeRoundSpace)
        {
            bool roundEach = advanceMode == GridFitAdvanceMode.ClearTypeRoundEach;
            bool roundSpaceOnly = advanceMode == GridFitAdvanceMode.ClearTypeRoundSpace;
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

            ComputeReconciliationBudget(totLin * drawWidthFactor, totDev, exactPixelSize, spaceCount, baseSpaceW, advanceMode == GridFitAdvanceMode.PureGdi, out int spaceExtra, out int charExtra);
            if (spaceExtra == 0 && charExtra == 0)
            {
                return cx;
            }

            // GDI+ distributes reconciliation extra pixels with floor progression (deferring remainder to later spaces).
            float shift = 0f;
            int spIdx = 0;
            for (int i = 0; i < text.Length; i++)
            {
                xsOut[i] += shift;
                if (spaceExtra > 0 && text[i] == ' ')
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

            return cx + shift;
        }

        if (advanceMode == GridFitAdvanceMode.FixedPitchHybrid)
        {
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

        const float Threshold = 1.5f;
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            glyphsOut[i] = cachedGlyphs[ch];
            xsOut[i] = cx;
            idealX += linWidths[ch] * drawWidthFactor;
            if (ch == ' ')
            {
                cx = MathF.Floor(idealX + 0.5f);
            }
            else
            {
                cx += gdiWidths[ch];
                float err = idealX - cx;
                if (err >= Threshold)
                {
                    cx += 1f;
                }
                else if (err <= -Threshold)
                {
                    cx -= 1f;
                }
            }
        }

        return cx;
    }

    private static float[] ComputeHybridGlyphPositions(
        SKFont gdiMetricsFont,
        SKFont linearMetricsFont,
        string text,
        ushort[] glyphs,
        float startX,
        GridFitAdvanceMode advanceMode,
        float drawWidthFactor,
        float exactPixelSize)
    {
        var gdiWidths = gdiMetricsFont.GetGlyphWidths(glyphs);
        var linWidths = linearMetricsFont.GetGlyphWidths(glyphs);
        var xs = new float[glyphs.Length + 1];
        float cx = startX;
        float idealX = startX;
        bool hasChars = glyphs.Length == text.Length;

        if (advanceMode is GridFitAdvanceMode.PureGdi or GridFitAdvanceMode.ClearTypeRoundEach or GridFitAdvanceMode.ClearTypeRoundSpace)
        {
            bool roundEach = advanceMode == GridFitAdvanceMode.ClearTypeRoundEach;
            bool roundSpaceOnly = advanceMode == GridFitAdvanceMode.ClearTypeRoundSpace;
            float totDev = 0f;
            float totLin = 0f;
            int spaceCount = 0;
            float baseSpaceW = 4f;

            for (int i = 0; i < glyphs.Length; i++)
            {
                xs[i] = roundSpaceOnly ? MathF.Floor(cx + 0.5f) : cx;
                float gw = roundEach || (roundSpaceOnly && hasChars && text[i] == ' ')
                    ? MathF.Floor(gdiWidths[i] + 0.5f)
                    : gdiWidths[i];
                cx += gw;
                totDev += gw;
                totLin += linWidths[i];
                if (hasChars && text[i] == ' ')
                {
                    baseSpaceW = gw;
                    spaceCount++;
                }
            }
            xs[glyphs.Length] = cx;

            ComputeReconciliationBudget(totLin * drawWidthFactor, totDev, exactPixelSize, spaceCount, baseSpaceW, advanceMode == GridFitAdvanceMode.PureGdi, out int spaceExtra, out int charExtra);
            if (spaceExtra > 0 || charExtra > 0)
            {
                float shift = 0f;
                int spIdx = 0;
                for (int i = 0; i < glyphs.Length; i++)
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
                xs[glyphs.Length] = cx + shift;
            }
            return xs;
        }

        if (advanceMode == GridFitAdvanceMode.FixedPitchHybrid)
        {
            for (int i = 0; i < glyphs.Length; i++)
            {
                xs[i] = cx;
                idealX += linWidths[i] * drawWidthFactor;
                cx = MathF.Floor(idealX + 0.5f);
            }
            xs[glyphs.Length] = cx;
            return xs;
        }

        const float Threshold = 1.5f;
        for (int i = 0; i < glyphs.Length; i++)
        {
            xs[i] = cx;
            idealX += linWidths[i] * drawWidthFactor;
            if (hasChars && text[i] == ' ')
            {
                cx = MathF.Floor(idealX + 0.5f);
            }
            else
            {
                cx += gdiWidths[i];
                float err = idealX - cx;
                if (err >= Threshold)
                {
                    cx += 1f;
                }
                else if (err <= -Threshold)
                {
                    cx -= 1f;
                }
            }
        }

        xs[glyphs.Length] = cx;
        return xs;
    }

    private static float MeasureScaledLinearWidth(
        SKFont linearMetricsFont,
        string text,
        float drawWidthFactor,
        bool allowFallback = true,
        float firstTabOffset = 0f,
        float[]? tabStops = null)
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
                        cursorX += MeasureScaledLinearSpan(linearMetricsFont, text.AsSpan(segStart, k - segStart), drawWidthFactor, allowFallback);
                    }
                    if (k < text.Length)
                    {
                        cursorX = ComputeNextTabStop(cursorX, firstTabOffset, tabStops, defaultTab);
                    }
                    segStart = k + 1;
                }
            }
            return cursorX;
        }

        return MeasureScaledLinearSpan(linearMetricsFont, text.AsSpan(), drawWidthFactor, allowFallback);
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

    private static PreprocessedText PreprocessText(
        ReadOnlySpan<char> text,
        HotkeyPrefix hotkeyPrefix,
        bool displayFormatControl,
        int digitLanguage,
        StringDigitSubstitute digitMethod,
        bool isRtlBase)
    {
        int len = text.Length;
        char digitZero = TextPreprocessHelper.ResolveDigitZero(digitLanguage, digitMethod);
        bool needsDigits = digitZero != '\0' && TextPreprocessHelper.ContainsAsciiDigit(text);
        bool hasFormatCtrl = TextPreprocessHelper.ContainsFormatControl(text);

        if (hotkeyPrefix == HotkeyPrefix.None && !needsDigits && !hasFormatCtrl)
        {
            var starts = new int[len];
            var ends = new int[len];
            for (int i = 0; i < len; i++)
            {
                starts[i] = i;
                ends[i] = i + 1;
            }

            return new PreprocessedText(text.ToString(), null, starts, ends, hasRemappedSources: false);
        }

        var chars = new char[len];
        var startsBuf = new int[len];
        var endsBuf = new int[len];
        bool[]? flags = hotkeyPrefix == HotkeyPrefix.Show ? new bool[len] : null;
        bool hasAnyHotkey = false;
        bool remapped = false;
        int outLen = 0;

        for (int i = 0; i < len; i++)
        {
            char c = text[i];

            if (hasFormatCtrl && c >= '\u061C' && TextPreprocessHelper.IsFormatControlChar(c))
            {
                if (displayFormatControl)
                {
                    chars[outLen] = TextPreprocessHelper.GetVisibleFormatControlGlyph(c);
                    startsBuf[outLen] = i;
                    endsBuf[outLen] = i + 1;
                    outLen++;
                }
                else
                {
                    remapped = true;
                    if (outLen > 0)
                    {
                        endsBuf[outLen - 1] = i + 1;
                    }
                }
                continue;
            }

            if (hotkeyPrefix != HotkeyPrefix.None && c == '&')
            {
                remapped = true;
                if (i + 1 < len)
                {
                    char next = text[i + 1];
                    if (next == '&')
                    {
                        chars[outLen] = '&';
                        startsBuf[outLen] = i;
                        endsBuf[outLen] = i + 2;
                        outLen++;
                        i++;
                    }
                    else if (next is '\r' or '\n')
                    {
                        chars[outLen] = next;
                        startsBuf[outLen] = i;
                        endsBuf[outLen] = i + 2;
                        outLen++;
                        i++;
                    }
                    else
                    {
                        char mappedNext = next;
                        if (needsDigits && mappedNext >= '0' && mappedNext <= '9'
                            && TextPreprocessHelper.ShouldSubstituteDigit(text, i + 1, digitMethod, isRtlBase))
                        {
                            mappedNext = (char)(digitZero + (mappedNext - '0'));
                        }
                        chars[outLen] = mappedNext;
                        if (flags is not null)
                        {
                            flags[outLen] = true;
                            hasAnyHotkey = true;
                        }

                        startsBuf[outLen] = i;
                        endsBuf[outLen] = i + 2;
                        outLen++;
                        i++;
                    }
                }
                else if (outLen > 0)
                {
                    endsBuf[outLen - 1] = len;
                }
                continue;
            }

            if (needsDigits && c >= '0' && c <= '9'
                && TextPreprocessHelper.ShouldSubstituteDigit(text, i, digitMethod, isRtlBase))
            {
                c = (char)(digitZero + (c - '0'));
            }

            chars[outLen] = c;
            startsBuf[outLen] = i;
            endsBuf[outLen] = i + 1;
            outLen++;
        }

        var trimmedStarts = outLen == len ? startsBuf : startsBuf[..outLen];
        var trimmedEnds = outLen == len ? endsBuf : endsBuf[..outLen];
        bool[]? trimmedFlags = hasAnyHotkey && flags is not null
            ? (outLen == len ? flags : flags[..outLen])
            : null;
        return new PreprocessedText(new string(chars, 0, outLen), trimmedFlags, trimmedStarts, trimmedEnds, remapped);
    }

    private static List<Paragraph> SplitParagraphs(PreprocessedText prep, int originalLength)
    {
        var result = new List<Paragraph>();
        string s = prep.Text;
        int len = s.Length;
        int start = 0;

        for (int i = 0; i < len; i++)
        {
            char c = s[i];
            if (c is '\r' or '\n')
            {
                int breakEnd = i;
                if (c == '\r' && i + 1 < len && s[i + 1] == '\n')
                {
                    breakEnd = i + 1;
                }

                int srcEnd = prep.SourceEnds[breakEnd];
                result.Add(new Paragraph(start, i - start, srcEnd));
                i = breakEnd;
                start = breakEnd + 1;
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
        SKFont skFont,
        float maxLineWidth,
        float widthFactor,
        bool hasPrimaryBound,
        bool noWrap,
        bool measureTrailingSpaces,
        bool allowFallback,
        StringTrimming trimming,
        float firstTabOffset,
        float[]? tabStops,
        int maxLines,
        List<LayoutLine> output)
    {
        if (output.Count >= maxLines)
        {
            return true;
        }

        if (para.Length == 0)
        {
            int srcStart = para.Start < prep.SourceEnds.Length ? (para.Start > 0 ? prep.SourceEnds[para.Start - 1] : 0) : para.SourceEndIncludingBreak;
            output.Add(new LayoutLine(string.Empty, null, 0f, 0f, srcStart, para.SourceEndIncludingBreak));
            return false;
        }

        string s = prep.Text;
        int paraEnd = para.Start + para.Length;
        float maxRawWidth = hasPrimaryBound ? maxLineWidth / widthFactor : float.PositiveInfinity;
        int paraSrcStart = para.Start > 0 ? prep.SourceEnds[para.Start - 1] : 0;

        if (noWrap || !hasPrimaryBound)
        {
            var lineText = s.Substring(para.Start, para.Length);
            var lineFlags = SliceFlags(prep.HotkeyFlags, para.Start, para.Length);
            var lineLevels = SliceBidiLevels(paraBidiLevels, 0, para.Length);
            var lineSrcStarts = prep.HasRemappedSources ? SliceInts(prep.SourceStarts, para.Start, para.Length) : null;
            var lineSrcEnds = prep.HasRemappedSources ? SliceInts(prep.SourceEnds, para.Start, para.Length) : null;
            float drawW = MeasureLineWidth(skFont, lineText, lineFlags, measureTrailingSpaces, allowFallback, firstTabOffset, tabStops);
            float measuredW = drawW * widthFactor;
            var line = new LayoutLine(lineText, lineFlags, measuredW, drawW, paraSrcStart, para.SourceEndIncludingBreak, lineLevels, lineSrcStarts, lineSrcEnds);

            if (hasPrimaryBound && measuredW > maxLineWidth && trimming != StringTrimming.None)
            {
                line = TrimLine(line, skFont, maxLineWidth, widthFactor, trimming, forceEllipsis: false, measureTrailingSpaces, allowFallback, firstTabOffset, tabStops);
            }

            output.Add(line);
            return false;
        }

        int pos = para.Start;
        while (pos < paraEnd)
        {
            if (output.Count >= maxLines)
            {
                return true;
            }

            bool isLastAllowedLine = output.Count == maxLines - 1;
            int remLen = paraEnd - pos;
            var remSpan = s.AsSpan(pos, remLen);
            var remFlags = prep.HotkeyFlags;
            int lineSrcStart = pos > 0 ? prep.SourceEnds[pos - 1] : 0;

            float remDrawW = MeasureSpanWidth(skFont, remSpan, remFlags, pos, measureTrailingSpaces, allowFallback, firstTabOffset, tabStops);
            if (remDrawW <= maxRawWidth)
            {
                var lineText = remSpan.ToString();
                var lineFlags = SliceFlags(remFlags, pos, remLen);
                var lineLevels = SliceBidiLevels(paraBidiLevels, pos - para.Start, remLen);
                var lineSrcStarts = prep.HasRemappedSources ? SliceInts(prep.SourceStarts, pos, remLen) : null;
                var lineSrcEnds = prep.HasRemappedSources ? SliceInts(prep.SourceEnds, pos, remLen) : null;
                output.Add(new LayoutLine(lineText, lineFlags, remDrawW * widthFactor, remDrawW, lineSrcStart, para.SourceEndIncludingBreak, lineLevels, lineSrcStarts, lineSrcEnds));
                return false;
            }

            int fitCount = FindFittingCharCount(skFont, remSpan, remFlags, pos, maxRawWidth, measureTrailingSpaces, allowFallback, firstTabOffset, tabStops);
            int breakLen;
            int nextPos;

            if (isLastAllowedLine && trimming == StringTrimming.Character)
            {
                breakLen = Math.Max(1, fitCount);
                nextPos = pos + breakLen;
                if (nextPos < paraEnd && s[nextPos] == ' ' && (remFlags is null || !remFlags[nextPos]))
                {
                    breakLen = TrimTrailingBreakSpaces(s, remFlags, pos, breakLen, measureTrailingSpaces);
                    while (nextPos < paraEnd && s[nextPos] == ' ' && (remFlags is null || !remFlags[nextPos]))
                    {
                        nextPos++;
                    }
                }
            }
            else if (fitCount < remLen && IsBreakSpace(s[pos + fitCount]) && !IsProhibitedSpaceBreak(s, pos + fitCount, paraEnd))
            {
                int spacePos = pos + fitCount;
                if (s[spacePos] == '\t')
                {
                    breakLen = TrimTrailingBreakSpaces(s, remFlags, pos, fitCount, measureTrailingSpaces);
                    nextPos = spacePos > pos ? spacePos : spacePos + 1;
                }
                else if (remFlags is not null && remFlags[spacePos])
                {
                    breakLen = fitCount + 1;
                    nextPos = spacePos + 1;
                }
                else
                {
                    breakLen = TrimTrailingBreakSpaces(s, remFlags, pos, fitCount, measureTrailingSpaces);
                    nextPos = spacePos + 1;
                    while (nextPos < paraEnd && s[nextPos] == ' ' && (remFlags is null || !remFlags[nextPos]))
                    {
                        nextPos++;
                    }
                }
            }
            else
            {
                int lastSpace = -1;
                bool isHyphenBreak = false;
                bool isTabBreak = false;
                for (int i = pos + fitCount - 1; i > pos; i--)
                {
                    if (s[i] == '\t')
                    {
                        lastSpace = i;
                        isTabBreak = true;
                        break;
                    }

                    if (s[i] == ' ' && !IsProhibitedSpaceBreak(s, i, paraEnd))
                    {
                        lastSpace = i;
                        break;
                    }

                    if (s[i] == '-' && i > pos && !IsBreakSpace(s[i - 1]))
                    {
                        lastSpace = i;
                        isHyphenBreak = true;
                        break;
                    }
                }

                if (lastSpace > pos)
                {
                    if (isTabBreak)
                    {
                        breakLen = TrimTrailingBreakSpaces(s, remFlags, pos, lastSpace - pos, measureTrailingSpaces);
                        nextPos = lastSpace;
                    }
                    else if (isHyphenBreak)
                    {
                        breakLen = lastSpace - pos + 1;
                        nextPos = lastSpace + 1;
                    }
                    else if (remFlags is not null && remFlags[lastSpace])
                    {
                        breakLen = lastSpace - pos + 1;
                        nextPos = lastSpace + 1;
                    }
                    else
                    {
                        breakLen = TrimTrailingBreakSpaces(s, remFlags, pos, lastSpace - pos, measureTrailingSpaces);
                        nextPos = lastSpace + 1;
                        while (nextPos < paraEnd && s[nextPos] == ' ' && (remFlags is null || !remFlags[nextPos]))
                        {
                            nextPos++;
                        }
                    }
                }
                else
                {
                    breakLen = Math.Max(1, fitCount);
                    nextPos = pos + breakLen;
                }
            }

            var textSlice = s.Substring(pos, breakLen);
            var flagsSlice = SliceFlags(remFlags, pos, breakLen);
            var levelsSlice = SliceBidiLevels(paraBidiLevels, pos - para.Start, breakLen);
            var srcStartsSlice = prep.HasRemappedSources ? SliceInts(prep.SourceStarts, pos, breakLen) : null;
            var srcEndsSlice = prep.HasRemappedSources ? SliceInts(prep.SourceEnds, pos, breakLen) : null;
            float drawW = MeasureLineWidth(skFont, textSlice, flagsSlice, measureTrailingSpaces, allowFallback, firstTabOffset, tabStops);
            int srcEnd = nextPos >= paraEnd
                ? para.SourceEndIncludingBreak
                : prep.SourceEnds[nextPos - 1];

            output.Add(new LayoutLine(textSlice, flagsSlice, drawW * widthFactor, drawW, lineSrcStart, srcEnd, levelsSlice, srcStartsSlice, srcEndsSlice));
            pos = nextPos;
            if (isLastAllowedLine && pos < paraEnd)
            {
                return true;
            }
        }

        return false;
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

    private static LayoutLine TrimLine(
        LayoutLine line,
        SKFont skFont,
        float maxLineWidth,
        float widthFactor,
        StringTrimming trimming,
        bool forceEllipsis,
        bool measureTrailingSpaces,
        bool allowFallback,
        float firstTabOffset,
        float[]? tabStops)
    {
        if (trimming == StringTrimming.None)
        {
            return line;
        }

        if (!forceEllipsis && line.MeasuredWidth <= maxLineWidth)
        {
            return line;
        }

        string s = line.Text;
        if (s.Length == 0)
        {
            return line;
        }

        float maxRawWidth = maxLineWidth / widthFactor;
        bool useEllipsis = IsEllipsisTrimming(trimming);
        string ellipsisStr = useEllipsis && skFont.GetGlyph('\u2026') != 0 ? UnicodeEllipsis : Ellipsis;
        float ellipsisW = useEllipsis ? skFont.MeasureText(ellipsisStr) : 0f;

        if (trimming == StringTrimming.EllipsisPath)
        {
            return TrimEllipsisPath(line, skFont, maxRawWidth, widthFactor, ellipsisStr, ellipsisW, measureTrailingSpaces, allowFallback, firstTabOffset, tabStops);
        }

        float targetWidth = useEllipsis ? MathF.Max(0f, maxRawWidth - ellipsisW) : maxRawWidth;
        int fitCount = FindFittingCharCount(skFont, s.AsSpan(), line.HotkeyFlags, 0, targetWidth, measureTrailingSpaces, allowFallback, firstTabOffset, tabStops);

        if (trimming is StringTrimming.Word or StringTrimming.EllipsisWord)
        {
            int wordFit = FindWordBoundary(s, fitCount);
            if (wordFit > 0)
            {
                fitCount = wordFit;
            }
        }

        int fittedWithTrailingSpace = fitCount;
        while (fittedWithTrailingSpace < s.Length && IsBreakSpace(s[fittedWithTrailingSpace]))
        {
            fittedWithTrailingSpace++;
        }

        // Trim trailing whitespace before appending ellipsis.
        while (fitCount > 0 && IsBreakSpace(s[fitCount - 1]) && !measureTrailingSpaces)
        {
            fitCount--;
        }

        string trimmedText = useEllipsis
            ? (fitCount > 0 ? s[..fitCount] + ellipsisStr : (ellipsisW <= maxRawWidth ? ellipsisStr : string.Empty))
            : s[..fitCount];

        bool[]? trimmedFlags = null;
        if (line.HotkeyFlags is not null && fitCount > 0)
        {
            trimmedFlags = new bool[trimmedText.Length];
            Array.Copy(line.HotkeyFlags, 0, trimmedFlags, 0, Math.Min(fitCount, line.HotkeyFlags.Length));
        }

        int trimmedSourceEnd = fitCount == 0
            ? line.SourceStart
            : (line.CharSourceEnds is not null && fittedWithTrailingSpace <= line.CharSourceEnds.Length
                ? line.CharSourceEnds[Math.Max(0, fittedWithTrailingSpace - 1)]
                : Math.Min(line.SourceEnd, line.SourceStart + fittedWithTrailingSpace));

        float trimmedDrawW = MeasureLineWidth(skFont, trimmedText, trimmedFlags, measureTrailingSpaces, allowFallback, firstTabOffset, tabStops);
        return new LayoutLine(trimmedText, trimmedFlags, trimmedDrawW * widthFactor, trimmedDrawW, line.SourceStart, trimmedSourceEnd, isEllipsisTrimmed: useEllipsis && trimmedText.Length > 0);
    }

    private static LayoutLine TrimEllipsisPath(
        LayoutLine line,
        SKFont skFont,
        float maxRawWidth,
        float widthFactor,
        string ellipsisStr,
        float ellipsisW,
        bool measureTrailingSpaces,
        bool allowFallback,
        float firstTabOffset,
        float[]? tabStops)
    {
        string s = line.Text;
        int sepIdx = s.LastIndexOfAny(['\\', '/']);
        if (sepIdx >= 0 && sepIdx < s.Length - 1)
        {
            string tail = s[sepIdx..];
            float tailW = MeasureSpanWidth(skFont, tail.AsSpan(), null, 0, measureTrailingSpaces: true, allowFallback);
            float availPrefix = maxRawWidth - ellipsisW - tailW;
            if (availPrefix >= 0f)
            {
                int prefixLen = FindFittingCharCount(skFont, s.AsSpan(0, sepIdx), null, 0, availPrefix, measureTrailingSpaces, allowFallback, firstTabOffset, tabStops);
                string combined = s[..prefixLen] + ellipsisStr + tail;
                float combinedDrawW = MeasureSpanWidth(skFont, combined.AsSpan(), null, 0, measureTrailingSpaces: true, allowFallback);
                return new LayoutLine(combined, null, combinedDrawW * widthFactor, combinedDrawW, line.SourceStart, line.SourceEnd, isEllipsisTrimmed: true);
            }
        }

        float avail = MathF.Max(0f, maxRawWidth - ellipsisW);
        int leftLen = FindFittingCharCount(skFont, s.AsSpan(), null, 0, avail * 0.5f, measureTrailingSpaces, allowFallback, firstTabOffset, tabStops);
        string leftPart = s[..leftLen];
        float remW = MathF.Max(0f, avail - MeasureSpanWidth(skFont, leftPart.AsSpan(), null, 0, measureTrailingSpaces: true, allowFallback));
        int rightLen = 0;
        while (leftLen + rightLen < s.Length &&
               MeasureSpanWidth(skFont, s.AsSpan(s.Length - rightLen - 1, rightLen + 1), null, 0, measureTrailingSpaces: true, allowFallback) <= remW)
        {
            rightLen++;
        }

        string text = leftPart + ellipsisStr + (rightLen > 0 ? s[^rightLen..] : string.Empty);
        float drawW = MeasureSpanWidth(skFont, text.AsSpan(), null, 0, measureTrailingSpaces: true, allowFallback);
        return new LayoutLine(text, null, drawW * widthFactor, drawW, line.SourceStart, line.SourceEnd, isEllipsisTrimmed: true);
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
        bool measureTrailingSpaces,
        bool allowFallback,
        float firstTabOffset = 0f,
        float[]? tabStops = null)
    {
        int lo = 0;
        int hi = span.Length;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) >> 1;
            float w = MeasureSpanWidth(skFont, span[..mid], hotkeyFlags, baseOffset, measureTrailingSpaces, allowFallback, firstTabOffset, tabStops);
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

    private static float MeasureLineWidth(
        SKFont skFont,
        string text,
        bool[]? hotkeyFlags,
        bool measureTrailingSpaces,
        bool allowFallback = true,
        float firstTabOffset = 0f,
        float[]? tabStops = null)
        => MeasureSpanWidth(skFont, text.AsSpan(), hotkeyFlags, 0, measureTrailingSpaces, allowFallback, firstTabOffset, tabStops);

    private static float MeasureSpanWidth(
        SKFont skFont,
        ReadOnlySpan<char> span,
        bool[]? hotkeyFlags,
        int baseOffset,
        bool measureTrailingSpaces,
        bool allowFallback = true,
        float firstTabOffset = 0f,
        float[]? tabStops = null)
    {
        int len = span.Length;
        if (!measureTrailingSpaces)
        {
            while (len > 0 && IsBreakSpace(span[len - 1]) && (hotkeyFlags is null || !hotkeyFlags[baseOffset + len - 1]))
            {
                len--;
            }
        }

        if (len <= 0)
        {
            return 0f;
        }

        var trimmed = span[..len];
        if (trimmed.IndexOf('\t') < 0)
        {
            return MeasureSingleSegmentWithFallback(skFont, trimmed, allowFallback);
        }

        float cursorX = 0f;
        float defaultTab = skFont.Size * 4f;
        int segStart = 0;
        for (int k = 0; k <= trimmed.Length; k++)
        {
            if (k == trimmed.Length || trimmed[k] == '\t')
            {
                if (k > segStart)
                {
                    cursorX += MeasureSingleSegmentWithFallback(skFont, trimmed.Slice(segStart, k - segStart), allowFallback);
                }
                if (k < trimmed.Length)
                {
                    cursorX = ComputeNextTabStop(cursorX, firstTabOffset, tabStops, defaultTab);
                }
                segStart = k + 1;
            }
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

    private static bool ContainsRtlCharacters(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (IsStrongRtl(text[i]))
            {
                return true;
            }
        }

        return false;
    }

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
        var levels = new byte[n];
        if (n == 0)
        {
            return levels;
        }

        var classes = new BidiClass[n];
        for (int i = 0; i < n; i++)
        {
            classes[i] = ClassifyBidi(para[i]);
        }

        // UAX #9 W7: EN preceded by strong L becomes L (applies in both LTR and RTL paragraphs).
        BidiClass baseDir = rtlBase ? BidiClass.R : BidiClass.L;
        BidiClass lastStrong = baseDir;
        for (int i = 0; i < n; i++)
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

        // UAX #9 N1 & N2: Resolve neutrals across the full paragraph; EN acts as R for neutral resolution.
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

            BidiClass prev = runStart > 0
                ? (classes[runStart - 1] == BidiClass.EN ? BidiClass.R : classes[runStart - 1])
                : baseDir;
            BidiClass next = idx < n
                ? (classes[idx] == BidiClass.EN ? BidiClass.R : classes[idx])
                : baseDir;

            BidiClass resolved = prev == next ? prev : baseDir;
            for (int j = runStart; j < idx; j++)
            {
                classes[j] = resolved;
            }
        }

        // UAX #9 I1 & I2: Assign embedding levels.
        for (int i = 0; i < n; i++)
        {
            levels[i] = rtlBase
                ? (classes[i] == BidiClass.R ? (byte)1 : (byte)2)
                : (classes[i] == BidiClass.L ? (byte)0 : (classes[i] == BidiClass.R ? (byte)1 : (byte)2));
        }

        return levels;
    }

    /// <summary>
    /// Reorders a single wrapped logical line into visual order per Unicode UAX #9 (L1/L2) using paragraph-resolved levels.
    /// </summary>
    private static (string Text, bool[]? HotkeyFlags, int[]? SourceStarts, int[]? SourceEnds) ReorderBidiLineWithLevels(
        string line,
        bool[]? hotkeyFlags,
        byte[] lineLevels,
        int[]? charSourceStarts,
        int[]? charSourceEnds,
        int lineSourceStart,
        bool rtlBase)
    {
        int n = line.Length;
        if (n == 0)
        {
            return (line, hotkeyFlags, charSourceStarts, charSourceEnds);
        }

        if (n == 1)
        {
            if ((lineLevels[0] & 1) != 0)
            {
                char mirrored = MirrorBracket(line[0]);
                if (mirrored != line[0])
                {
                    return (mirrored.ToString(), hotkeyFlags, charSourceStarts, charSourceEnds);
                }
            }

            return (line, hotkeyFlags, charSourceStarts, charSourceEnds);
        }

        byte baseLevel = rtlBase ? (byte)1 : (byte)0;
        var levels = (byte[])lineLevels.Clone();

        for (int i = n - 1; i >= 0 && (line[i] == ' ' || line[i] == '\t'); i--)
        {
            levels[i] = baseLevel;
        }

        byte maxLevel = baseLevel;
        for (int i = 0; i < n; i++)
        {
            if (levels[i] > maxLevel)
            {
                maxLevel = levels[i];
            }
        }

        var chars = line.ToCharArray();
        for (int i = 0; i < n; i++)
        {
            if ((levels[i] & 1) != 0)
            {
                chars[i] = MirrorBracket(chars[i]);
            }
        }

        bool[]? flagsCopy = hotkeyFlags is not null ? (bool[])hotkeyFlags.Clone() : null;
        var srcStarts = new int[n];
        var srcEnds = new int[n];
        if (charSourceStarts is not null && charSourceEnds is not null && charSourceStarts.Length >= n && charSourceEnds.Length >= n)
        {
            Array.Copy(charSourceStarts, srcStarts, n);
            Array.Copy(charSourceEnds, srcEnds, n);
        }
        else
        {
            for (int i = 0; i < n; i++)
            {
                srcStarts[i] = lineSourceStart + i;
                srcEnds[i] = lineSourceStart + i + 1;
            }
        }

        for (byte level = maxLevel; level >= 1; level--)
        {
            int i = 0;
            while (i < n)
            {
                if (levels[i] < level)
                {
                    i++;
                    continue;
                }

                int start = i;
                while (i < n && levels[i] >= level)
                {
                    i++;
                }

                int lo = start;
                int hi = i - 1;
                while (lo < hi)
                {
                    (chars[lo], chars[hi]) = (chars[hi], chars[lo]);
                    (levels[lo], levels[hi]) = (levels[hi], levels[lo]);
                    (srcStarts[lo], srcStarts[hi]) = (srcStarts[hi], srcStarts[lo]);
                    (srcEnds[lo], srcEnds[hi]) = (srcEnds[hi], srcEnds[lo]);
                    if (flagsCopy is not null)
                    {
                        (flagsCopy[lo], flagsCopy[hi]) = (flagsCopy[hi], flagsCopy[lo]);
                    }

                    lo++;
                    hi--;
                }
            }
        }

        return (new string(chars), flagsCopy, srcStarts, srcEnds);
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
