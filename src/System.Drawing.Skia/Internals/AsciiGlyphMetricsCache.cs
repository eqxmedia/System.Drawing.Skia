using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using SkiaSharp;

namespace System.Drawing.Internals;

/// <summary>
/// Pure-Skia cache of ASCII (0..127) glyph IDs, grid-fit advances, and linear advances keyed by
/// <see cref="SKTypeface"/> and quantized font sizes. Avoids repeated native <c>GetGlyphs</c> and
/// <c>GetGlyphWidths</c> round-trips across repeated <c>DrawString</c> and <c>MeasureString</c> calls.
/// </summary>
internal sealed class AsciiGlyphMetricsCache
{
    private const int AsciiCount = 128;
    private const int MaxEntriesPerTypeface = 64;

    private static readonly ConditionalWeakTable<SKTypeface, ConcurrentDictionary<long, AsciiGlyphMetricsCache>> s_cache = new();
    private static readonly string s_asciiChars = BuildAsciiString();

    public readonly ushort[] Glyphs;
    public readonly float[] GdiWidths;
    public readonly float[] LinearWidths;
    public readonly TrueTypeKerningCache.KerningMap KerningMap;
    public readonly bool[]? CanKernLeft;

    private AsciiGlyphMetricsCache(
        ushort[] glyphs,
        float[] gdiWidths,
        float[] linearWidths,
        TrueTypeKerningCache.KerningMap kerningMap,
        bool[]? canKernLeft)
    {
        Glyphs = glyphs;
        GdiWidths = gdiWidths;
        LinearWidths = linearWidths;
        KerningMap = kerningMap;
        CanKernLeft = canKernLeft;
    }

    private static string BuildAsciiString()
    {
        var chars = new char[AsciiCount];
        for (int i = 0; i < AsciiCount; i++)
        {
            chars[i] = (char)i;
        }
        return new string(chars);
    }

    public static bool IsPureAscii(ReadOnlySpan<char> text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] >= AsciiCount)
            {
                return false;
            }
        }
        return true;
    }

    public static AsciiGlyphMetricsCache? GetOrCreate(SKFont gdiMetricsFont, SKFont linearMetricsFont)
    {
        SKTypeface? typeface = gdiMetricsFont.Typeface;
        if (typeface is null)
        {
            return null;
        }

        int exactKey = (int)MathF.Round(linearMetricsFont.Size * 100f);
        int snappedKey = (int)MathF.Round(gdiMetricsFont.Size * 100f);
        long key = ((long)(int)gdiMetricsFont.Edging << 60)
            | ((long)(uint)exactKey << 30)
            | ((uint)snappedKey & 0x3FFFFFFFu);

        ConcurrentDictionary<long, AsciiGlyphMetricsCache> table = s_cache.GetOrCreateValue(typeface);
        if (table.TryGetValue(key, out AsciiGlyphMetricsCache? existing))
        {
            return existing;
        }

        var glyphs = gdiMetricsFont.GetGlyphs(s_asciiChars);
        if (glyphs.Length != AsciiCount)
        {
            return null;
        }

        var gdiWidths = gdiMetricsFont.GetGlyphWidths(glyphs);
        var linearWidths = linearMetricsFont.GetGlyphWidths(glyphs);
        TrueTypeKerningCache.KerningMap kernMap = TrueTypeKerningCache.GetMap(typeface);
        bool[]? canKernLeft = kernMap.IsEmpty ? null : BuildCanKernLeft(glyphs, kernMap);

        var created = new AsciiGlyphMetricsCache(glyphs, gdiWidths, linearWidths, kernMap, canKernLeft);
        if (table.Count < MaxEntriesPerTypeface)
        {
            table.TryAdd(key, created);
        }

        return created;
    }

    private static bool[]? BuildCanKernLeft(ushort[] glyphs, TrueTypeKerningCache.KerningMap kernMap)
    {
        var flags = new bool[AsciiCount];
        bool any = false;
        for (int l = 32; l < AsciiCount; l++)
        {
            ushort gl = glyphs[l];
            if (gl != 0 && HasAnyRightKernPair(gl, glyphs, kernMap))
            {
                flags[l] = true;
                any = true;
            }
        }

        return any ? flags : null;
    }

    private static bool HasAnyRightKernPair(ushort leftGlyph, ushort[] glyphs, TrueTypeKerningCache.KerningMap kernMap)
    {
        for (int r = 32; r < AsciiCount; r++)
        {
            ushort gr = glyphs[r];
            if (gr != 0 && kernMap.TryGetValue(leftGlyph, gr, out _))
            {
                return true;
            }
        }

        return false;
    }
}
