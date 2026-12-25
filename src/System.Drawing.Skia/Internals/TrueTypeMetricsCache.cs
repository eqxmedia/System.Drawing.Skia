using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using SkiaSharp;

namespace System.Drawing.Internals;

/// <summary>
/// Pure-Skia TrueType/OpenType <c>OS/2</c> and <c>hhea</c> design-metrics cache so
/// <see cref="FontFamily.GetEmHeight"/>, <see cref="FontFamily.GetCellAscent"/>,
/// <see cref="FontFamily.GetCellDescent"/>, and <see cref="FontFamily.GetLineSpacing"/>
/// return exact GDI+ Windows design units identically across Windows, Linux, macOS, Android, and WebAssembly.
/// </summary>
internal static class TrueTypeMetricsCache
{
    private const uint Os2TableTag = 0x4F532F32u;  // 'OS/2'
    private const uint HheaTableTag = 0x68686561u; // 'hhea'
    private const int FallbackUnitsPerEm = 2048;

    private static readonly ConditionalWeakTable<SKTypeface, DesignMetrics> s_cache = new();

    internal sealed record DesignMetrics(int EmHeight, int CellAscent, int CellDescent, int LineSpacing);

    public static DesignMetrics GetMetrics(SKTypeface? typeface)
    {
        if (typeface is null)
        {
            return new DesignMetrics(FallbackUnitsPerEm, 1854, 434, 2355);
        }

        return s_cache.GetValue(typeface, static tf => ComputeMetrics(tf));
    }

    private static DesignMetrics ComputeMetrics(SKTypeface typeface)
    {
        int emHeight = typeface.UnitsPerEm > 0 ? typeface.UnitsPerEm : FallbackUnitsPerEm;

        bool hasWinMetrics = TryReadOs2WinMetrics(typeface, out int winAscent, out int winDescent);
        bool hasHhea = TryReadHheaMetrics(typeface, out int hheaAscent, out int hheaDescent, out int hheaLineGap);

        if (hasWinMetrics && winAscent > 0 && winDescent >= 0)
        {
            int lineSpacing = winAscent + winDescent;
            if (hasHhea)
            {
                // GDI+ external leading = max(0, (hheaAscent - hheaDescent + hheaLineGap) - (usWinAscent + usWinDescent)).
                int hheaTotal = hheaAscent - hheaDescent + hheaLineGap;
                lineSpacing = Math.Max(lineSpacing, hheaTotal);
            }

            return new DesignMetrics(emHeight, winAscent, winDescent, lineSpacing);
        }

        using var emFont = new SKFont(typeface, emHeight);
        SKFontMetrics metrics = emFont.Metrics;
        int asc = (int)MathF.Round(-metrics.Ascent);
        int desc = (int)MathF.Round(metrics.Descent);
        int ls = Math.Max(asc + desc, (int)MathF.Round(emFont.Spacing));
        return new DesignMetrics(emHeight, asc, desc, ls);
    }

    private static bool TryReadOs2WinMetrics(SKTypeface typeface, out int winAscent, out int winDescent)
    {
        winAscent = -1;
        winDescent = -1;

        try
        {
            if (typeface.GetTableSize(Os2TableTag) >= 78)
            {
                var os2 = typeface.GetTableData(Os2TableTag);
                if (os2 is { Length: >= 78 })
                {
                    // OS/2 table: offset 74 = usWinAscent (uint16), offset 76 = usWinDescent (uint16).
                    winAscent = BinaryPrimitives.ReadUInt16BigEndian(os2.AsSpan(74, 2));
                    winDescent = BinaryPrimitives.ReadUInt16BigEndian(os2.AsSpan(76, 2));
                    return true;
                }
            }
        }
        catch
        {
            // Fall back to SKFont.Metrics if table reading fails.
        }

        return false;
    }

    private static bool TryReadHheaMetrics(SKTypeface typeface, out int hheaAscent, out int hheaDescent, out int hheaLineGap)
    {
        hheaAscent = 0;
        hheaDescent = 0;
        hheaLineGap = 0;

        try
        {
            if (typeface.GetTableSize(HheaTableTag) >= 10)
            {
                var hhea = typeface.GetTableData(HheaTableTag);
                if (hhea is { Length: >= 10 })
                {
                    hheaAscent = BinaryPrimitives.ReadInt16BigEndian(hhea.AsSpan(4, 2));
                    hheaDescent = BinaryPrimitives.ReadInt16BigEndian(hhea.AsSpan(6, 2));
                    hheaLineGap = BinaryPrimitives.ReadInt16BigEndian(hhea.AsSpan(8, 2));
                    return true;
                }
            }
        }
        catch
        {
            // Fall back to SKFont.Metrics if table reading fails.
        }

        return false;
    }
}
