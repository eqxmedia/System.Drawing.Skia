using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using SkiaSharp;

namespace System.Drawing.Internals;

/// <summary>
/// Process-wide cache of immutable <see cref="SKFont"/> variants and <see cref="SKFontMetrics"/>
/// keyed by shared <see cref="SKTypeface"/> and pixel size, eliminating per-<see cref="Font"/>
/// native handle allocations and repeated font metric queries.
/// </summary>
internal static class SkiaFontCache
{
    private static readonly ConditionalWeakTable<SKTypeface, ConcurrentDictionary<long, FontSizeEntry>> s_cache = new();

    public static FontSizeEntry GetOrCreate(SKTypeface typeface, float pixelSize, bool syntheticBold = false, bool syntheticItalic = false)
    {
        ConcurrentDictionary<long, FontSizeEntry> bySize = s_cache.GetOrCreateValue(typeface);
        long sizeKey = ((long)(uint)BitConverter.SingleToInt32Bits(pixelSize))
            | (syntheticBold ? (1L << 32) : 0L)
            | (syntheticItalic ? (1L << 33) : 0L);
        if (bySize.TryGetValue(sizeKey, out FontSizeEntry? entry))
        {
            return entry;
        }

        return bySize.GetOrAdd(
            sizeKey,
            static (key, tf) => new FontSizeEntry(
                tf,
                BitConverter.Int32BitsToSingle((int)(uint)key),
                (key & (1L << 32)) != 0,
                (key & (1L << 33)) != 0),
            typeface);
    }

    internal sealed class FontSizeEntry
    {
        private const float SyntheticItalicSkewX = -0.25f;

        private readonly SKTypeface _typeface;
        private readonly float _exactSize;
        private readonly float _snappedSize;
        private readonly bool _syntheticBold;
        private readonly bool _syntheticItalic;

        private SKFont? _exactFont;
        private SKFont? _gridFitFont;
        private SKFont? _gdiMetricsFont;
        private SKFont? _clearTypeMetricsFont;
        private SKFont? _linearMetricsFont;
        private SKFont? _gridFitAntialiasFont;
        private SKFont? _gridFitAntialiasSubpixelFont;
        private SKFont? _snappedUnhintedAliasFont;
        private SKFont? _linearAliasFont;
        private SKFont? _linearSubpixelFont;
        private SKFontMetrics _metrics;
        private float _spacing;
        private volatile bool _hasMetrics;

        public FontSizeEntry(SKTypeface typeface, float exactSize, bool syntheticBold = false, bool syntheticItalic = false)
        {
            _typeface = typeface;
            _exactSize = exactSize;
            _syntheticBold = syntheticBold;
            _syntheticItalic = syntheticItalic;
            // GDI+ grid-fit quantizes half-pixel sizes downward (e.g. 17.5px -> 17px, 22.5px -> 22px).
            _snappedSize = MathF.Max(1f, MathF.Ceiling(exactSize - 0.5f));
        }

        private SKFont ApplySyntheticStyle(SKFont font)
        {
            if (_syntheticBold)
            {
                font.Embolden = true;
            }
            if (_syntheticItalic)
            {
                font.SkewX = SyntheticItalicSkewX;
            }
            return font;
        }

        public float ExactSize => _exactSize;
        public float SnappedSize => _snappedSize;

        public SKFont ExactFont => _exactFont ?? CreateOnce(ref _exactFont, ApplySyntheticStyle(new SKFont(_typeface, _exactSize)));

        public SKFont GridFitFont => _gridFitFont ?? CreateOnce(ref _gridFitFont, ApplySyntheticStyle(new SKFont(_typeface, _snappedSize)
        {
            Hinting = SKFontHinting.Full,
            Subpixel = false,
        }));

        public SKFont GdiMetricsFont => _gdiMetricsFont ?? CreateOnce(ref _gdiMetricsFont, ApplySyntheticStyle(new SKFont(_typeface, _snappedSize)
        {
            Edging = SKFontEdging.Alias,
            Hinting = SKFontHinting.Full,
            Subpixel = false,
        }));

        public SKFont ClearTypeMetricsFont => _clearTypeMetricsFont ?? CreateOnce(ref _clearTypeMetricsFont, ApplySyntheticStyle(new SKFont(_typeface, _snappedSize)
        {
            Edging = SKFontEdging.SubpixelAntialias,
            Hinting = SKFontHinting.Full,
            Subpixel = false,
        }));

        public SKFont LinearMetricsFont => _linearMetricsFont ?? CreateOnce(ref _linearMetricsFont, ApplySyntheticStyle(new SKFont(_typeface, _exactSize)
        {
            Edging = SKFontEdging.Antialias,
            Hinting = SKFontHinting.None,
            Subpixel = true,
            LinearMetrics = true,
        }));

        public SKFont GetImmutableRenderFont(bool useSnappedGridFit, bool isRotatedOrSheared, SKFontEdging edging, bool subpixel, bool unhintedSnapped = false)
        {
            if (useSnappedGridFit)
            {
                if (unhintedSnapped && edging == SKFontEdging.Alias && !subpixel)
                {
                    return _snappedUnhintedAliasFont ?? CreateOnce(ref _snappedUnhintedAliasFont, ApplySyntheticStyle(new SKFont(_typeface, _snappedSize)
                    {
                        Edging = SKFontEdging.Alias,
                        Hinting = SKFontHinting.None,
                        Subpixel = false,
                    }));
                }

                if (!subpixel)
                {
                    return edging switch
                    {
                        SKFontEdging.Alias => GdiMetricsFont,
                        SKFontEdging.SubpixelAntialias => ClearTypeMetricsFont,
                        _ => _gridFitAntialiasFont ?? CreateOnce(ref _gridFitAntialiasFont, ApplySyntheticStyle(new SKFont(_typeface, _snappedSize)
                        {
                            Edging = SKFontEdging.Antialias,
                            Hinting = SKFontHinting.Full,
                            Subpixel = false,
                        })),
                    };
                }

                // GDI+ AntiAlias non-rotated: snapped ppem with full hinting + Antialias + Subpixel=true.
                if (edging == SKFontEdging.Antialias)
                {
                    return _gridFitAntialiasSubpixelFont ?? CreateOnce(ref _gridFitAntialiasSubpixelFont, ApplySyntheticStyle(new SKFont(_typeface, _snappedSize)
                    {
                        Edging = SKFontEdging.Antialias,
                        Hinting = SKFontHinting.Full,
                        Subpixel = true,
                    }));
                }
            }

            if (isRotatedOrSheared)
            {
                return edging switch
                {
                    SKFontEdging.Alias => _linearAliasFont ?? CreateOnce(ref _linearAliasFont, ApplySyntheticStyle(new SKFont(_typeface, _exactSize)
                    {
                        Edging = SKFontEdging.Alias,
                        Hinting = SKFontHinting.None,
                        Subpixel = true,
                        LinearMetrics = true,
                    })),
                    SKFontEdging.SubpixelAntialias => _linearSubpixelFont ?? CreateOnce(ref _linearSubpixelFont, ApplySyntheticStyle(new SKFont(_typeface, _exactSize)
                    {
                        Edging = SKFontEdging.SubpixelAntialias,
                        Hinting = SKFontHinting.None,
                        Subpixel = true,
                        LinearMetrics = true,
                    })),
                    _ => LinearMetricsFont,
                };
            }

            return ExactFont;
        }

        public SKFontMetrics GetMetrics(out float spacing)
        {
            if (!_hasMetrics)
            {
                SKFont exact = ExactFont;
                _metrics = exact.Metrics;
                _spacing = exact.Spacing;
                _hasMetrics = true;
            }

            spacing = _spacing;
            return _metrics;
        }

        private static SKFont CreateOnce(ref SKFont? field, SKFont candidate)
        {
            SKFont? existing = Interlocked.CompareExchange(ref field, candidate, null);
            if (existing is not null)
            {
                candidate.Dispose();
                return existing;
            }

            return candidate;
        }
    }
}
