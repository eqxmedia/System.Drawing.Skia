using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using SkiaSharp;

namespace System.Drawing.Internals;

/// <summary>
/// Pure-Skia TrueType <c>gasp</c> table cache used by <see cref="Text.TextRenderingHint.AntiAliasGridFit"/>
/// to match GDI+ per-ppem grayscale vs. monochrome grid-fit scan-conversion decisions across all platforms.
/// </summary>
internal static class TrueTypeGaspCache
{
    private const uint GaspTableTag = 0x67617370u; // 'gasp'
    private const ushort GaspDoGray = 0x0002;
    private static readonly ConditionalWeakTable<SKTypeface, GaspTable> s_cache = new();

    public static bool ShouldUseGrayscaleAntialias(SKTypeface? typeface, float ppem)
    {
        if (typeface is null || ppem <= 0f)
        {
            return true;
        }

        GaspTable table = s_cache.GetValue(typeface, static tf => ParseGaspTable(tf));
        return table.ShouldUseGrayscale((int)MathF.Round(ppem));
    }

    private static GaspTable ParseGaspTable(SKTypeface typeface)
    {
        if (typeface.GetTableSize(GaspTableTag) < 8)
        {
            return GaspTable.AlwaysGrayscale;
        }

        byte[]? data;
        try
        {
            data = typeface.GetTableData(GaspTableTag);
        }
        catch
        {
            return GaspTable.AlwaysGrayscale;
        }

        if (data is null || data.Length < 8)
        {
            return GaspTable.AlwaysGrayscale;
        }

        ReadOnlySpan<byte> span = data;
        int numRanges = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(2, 2));
        int maxRanges = Math.Min(numRanges, (span.Length - 4) / 4);
        if (maxRanges <= 0)
        {
            return GaspTable.AlwaysGrayscale;
        }

        var ranges = new GaspRange[maxRanges];
        for (int i = 0; i < maxRanges; i++)
        {
            int off = 4 + i * 4;
            ushort maxPpem = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(off, 2));
            ushort behavior = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(off + 2, 2));
            ranges[i] = new GaspRange(maxPpem, behavior);
        }

        return new GaspTable(ranges);
    }

    private readonly struct GaspRange(ushort maxPpem, ushort behavior)
    {
        public readonly ushort MaxPpem = maxPpem;
        public readonly ushort Behavior = behavior;
    }

    private sealed class GaspTable
    {
        public static readonly GaspTable AlwaysGrayscale = new([]);

        private readonly GaspRange[] _ranges;

        public GaspTable(GaspRange[] ranges)
        {
            _ranges = ranges;
        }

        public bool ShouldUseGrayscale(int ppem)
        {
            for (int i = 0; i < _ranges.Length; i++)
            {
                if (ppem <= _ranges[i].MaxPpem)
                {
                    return (_ranges[i].Behavior & GaspDoGray) != 0;
                }
            }

            return true;
        }
    }
}
