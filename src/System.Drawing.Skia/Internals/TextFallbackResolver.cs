using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using SkiaSharp;

namespace System.Drawing.Internals;

/// <summary>
/// Pure-Skia cached per-codepoint font fallback resolver using <see cref="SKFontManager.MatchCharacter(int)"/>.
/// Used when <see cref="StringFormatFlags.NoFontFallback"/> is not set so characters missing from the
/// requested typeface (e.g., CJK, Arabic, Hebrew, emoji, math symbols) render with real fallback glyphs
/// instead of <c>.notdef</c> boxes across all platforms.
/// </summary>
internal static class TextFallbackResolver
{
    private const int MaxEntriesPerTypeface = 256;
    private static readonly ConditionalWeakTable<SKTypeface, ConcurrentDictionary<int, SKTypeface?>> s_fallbackCache = new();

    /// <summary>
    /// Fast check: returns <c>true</c> if any glyph ID in <paramref name="glyphs"/> is <c>0</c> (<c>.notdef</c>).
    /// </summary>
    public static bool ContainsMissingGlyph(ReadOnlySpan<ushort> glyphs, ReadOnlySpan<char> text)
    {
        int len = Math.Min(glyphs.Length, text.Length);
        for (int i = 0; i < len; i++)
        {
            if (glyphs[i] == 0 && !char.IsControl(text[i]) && text[i] != '\u200B')
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Resolves a fallback <see cref="SKTypeface"/> that contains a glyph for <paramref name="codepoint"/>,
    /// or <c>null</c> if no installed font supports it.
    /// </summary>
    public static SKTypeface? ResolveFallbackTypeface(SKTypeface primary, int codepoint)
    {
        if (codepoint <= 0x20 || OperatingSystem.IsBrowser())
        {
            return null;
        }

        ConcurrentDictionary<int, SKTypeface?> map = s_fallbackCache.GetOrCreateValue(primary);
        if (map.TryGetValue(codepoint, out SKTypeface? cached))
        {
            return cached;
        }

        SKTypeface? matched = null;
        try
        {
            matched = SKFontManager.Default.MatchCharacter(primary.FamilyName, primary.FontStyle, null, codepoint);
            if (matched is not null && matched.GetGlyph(codepoint) == 0)
            {
                matched.Dispose();
                matched = null;
            }
        }
        catch
        {
            matched = null;
        }

        if (map.Count < MaxEntriesPerTypeface && !map.TryAdd(codepoint, matched) && matched is not null)
        {
            matched.Dispose();
            map.TryGetValue(codepoint, out matched);
        }

        return matched;
    }

    /// <summary>
    /// Splits <paramref name="text"/> into contiguous runs sharing the same resolved <see cref="SKTypeface"/>
    /// (either <paramref name="primaryFont"/> or a fallback typeface). Returns <c>null</c> if all characters are
    /// natively covered by <paramref name="primaryFont"/>.
    /// </summary>
    public static List<(int Start, int Length, SKTypeface Typeface)>? SegmentFallbackRuns(
        SKFont primaryFont,
        ReadOnlySpan<char> text)
    {
        SKTypeface? primary = primaryFont.Typeface;
        if (primary is null || text.IsEmpty)
        {
            return null;
        }

        List<(int Start, int Length, SKTypeface Typeface)>? runs = null;
        int runStart = 0;
        SKTypeface currentTf = primary;

        int i = 0;
        while (i < text.Length)
        {
            int codepoint = ReadCodepoint(text, i, out int charLen);
            SKTypeface targetTf = ResolveTargetTypeface(primary, codepoint);

            if (!ReferenceEquals(targetTf, currentTf))
            {
                runs ??= new List<(int, int, SKTypeface)>(4);
                if (i > runStart)
                {
                    runs.Add((runStart, i - runStart, currentTf));
                }

                runStart = i;
                currentTf = targetTf;
            }

            i += charLen;
        }

        if (runs is null)
        {
            return null;
        }

        if (text.Length > runStart)
        {
            runs.Add((runStart, text.Length - runStart, currentTf));
        }

        return runs;
    }

    private static int ReadCodepoint(ReadOnlySpan<char> text, int index, out int charLen)
    {
        if (char.IsHighSurrogate(text[index]) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
        {
            charLen = 2;
            return char.ConvertToUtf32(text[index], text[index + 1]);
        }

        charLen = 1;
        return text[index];
    }

    private static SKTypeface ResolveTargetTypeface(SKTypeface primary, int codepoint)
    {
        if (codepoint <= 0x20 || primary.GetGlyph(codepoint) != 0)
        {
            return primary;
        }

        return ResolveFallbackTypeface(primary, codepoint) ?? primary;
    }

    /// <summary>
    /// Creates an <see cref="SKFont"/> using <paramref name="fallbackTypeface"/> that inherits size,
    /// edging, hinting, subpixel, linear metrics, embolden, and skew settings from <paramref name="template"/>.
    /// </summary>
    public static SKFont CreateDerivedFont(SKFont template, SKTypeface fallbackTypeface)
        => new(fallbackTypeface, template.Size, template.ScaleX, template.SkewX)
        {
            Edging = template.Edging,
            Hinting = template.Hinting,
            Subpixel = template.Subpixel,
            LinearMetrics = template.LinearMetrics,
            Embolden = template.Embolden,
        };
}
