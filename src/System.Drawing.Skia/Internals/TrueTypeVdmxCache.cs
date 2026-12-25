using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using SkiaSharp;

namespace System.Drawing.Internals;

/// <summary>
/// Pure-Skia TrueType <c>VDMX</c> (Vertical Device Metrics) table cache used to match GDI+
/// grid-fit baseline ascent (<c>tmAscent = max(VDMX.yMax, round(winAscent))</c>) across all
/// fonts, sizes, DPIs, and platforms without platform-specific APIs.
/// </summary>
internal static class TrueTypeVdmxCache
{
    private const uint VdmxTableTag = 0x56444D58u; // 'VDMX'
    private static readonly ConditionalWeakTable<SKTypeface, VdmxTable> s_cache = new();

    /// <summary>
    /// Computes the GDI+ single-line grid-fit baseline ascent in pixels for the given typeface,
    /// exact pixel em-size, and unhinted design ascent.
    /// </summary>
    public static float GetGridFitAscent(SKTypeface? typeface, float exactPixelSize, float exactAscent)
    {
        float roundedExact = MathF.Round(exactAscent);
        if (typeface is null || exactPixelSize <= 0f)
        {
            return roundedExact;
        }

        // GDI+ FastTextImager queries VDMX at half-up rounded ppem (e.g. 17.5px -> 18) and clamps
        // against the rounded ideal design ascent: max(VDMX.yMax, round(exactAscent)).
        int ppem = Math.Max(1, (int)MathF.Floor(exactPixelSize + 0.5f));
        VdmxTable table = s_cache.GetValue(typeface, static tf => ParseVdmxTable(tf));
        if (table.TryGetYMax(ppem, out int yMax))
        {
            return MathF.Max(yMax, roundedExact);
        }

        return roundedExact;
    }

    private static VdmxTable ParseVdmxTable(SKTypeface typeface)
    {
        if (typeface.GetTableSize(VdmxTableTag) < 16)
        {
            return VdmxTable.Empty;
        }

        byte[]? data;
        try
        {
            data = typeface.GetTableData(VdmxTableTag);
        }
        catch
        {
            return VdmxTable.Empty;
        }

        if (data is null || data.Length < 16)
        {
            return VdmxTable.Empty;
        }

        ReadOnlySpan<byte> span = data;
        ushort numRatios = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(4, 2));
        int ratioOffset = 6;
        int groupOffsetTable = ratioOffset + numRatios * 4;
        if (groupOffsetTable + numRatios * 2 > span.Length)
        {
            return VdmxTable.Empty;
        }

        // Locate the 1:1 aspect ratio group (xRatio=1, yStart<=1<=yEnd), falling back to default (0,0,0).
        int chosenGroup = FindAspectRatioGroup(span, ratioOffset, numRatios);
        if (chosenGroup < 0)
        {
            return VdmxTable.Empty;
        }

        int groupOffset = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(groupOffsetTable + chosenGroup * 2, 2));
        return ParseGroupRecords(span, groupOffset);
    }

    private static int FindAspectRatioGroup(ReadOnlySpan<byte> span, int ratioOffset, int numRatios)
    {
        int chosenGroup = -1;
        for (int i = 0; i < numRatios; i++)
        {
            int off = ratioOffset + i * 4;
            byte xRatio = span[off + 1];
            byte yStart = span[off + 2];
            byte yEnd = span[off + 3];
            if (xRatio == 1 && yStart <= 1 && yEnd >= 1)
            {
                return i;
            }

            if (xRatio == 0 && yStart == 0 && yEnd == 0 && chosenGroup < 0)
            {
                chosenGroup = i;
            }
        }

        return chosenGroup;
    }

    private static VdmxTable ParseGroupRecords(ReadOnlySpan<byte> span, int groupOffset)
    {
        if (groupOffset + 4 > span.Length)
        {
            return VdmxTable.Empty;
        }

        ushort recs = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(groupOffset, 2));
        byte startSz = span[groupOffset + 2];
        byte endSz = span[groupOffset + 3];
        if (recs == 0 || endSz < startSz)
        {
            return VdmxTable.Empty;
        }

        int tableLen = endSz - startSz + 1;
        var yMaxByPpem = new short[tableLen];
        Array.Fill(yMaxByPpem, short.MinValue);

        int entryOff = groupOffset + 4;
        int maxRecs = Math.Min(recs, (span.Length - entryOff) / 6);
        for (int i = 0; i < maxRecs; i++, entryOff += 6)
        {
            ushort yPelHeight = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(entryOff, 2));
            if (yPelHeight >= startSz && yPelHeight <= endSz)
            {
                yMaxByPpem[yPelHeight - startSz] = BinaryPrimitives.ReadInt16BigEndian(span.Slice(entryOff + 2, 2));
            }
        }

        return new VdmxTable(startSz, endSz, yMaxByPpem);
    }

    private sealed class VdmxTable
    {
        public static readonly VdmxTable Empty = new(0, 0, []);

        private readonly int _startSz;
        private readonly int _endSz;
        private readonly short[] _yMaxByPpem;

        public VdmxTable(int startSz, int endSz, short[] yMaxByPpem)
        {
            _startSz = startSz;
            _endSz = endSz;
            _yMaxByPpem = yMaxByPpem;
        }

        public bool TryGetYMax(int ppem, out int yMax)
        {
            if (_yMaxByPpem.Length > 0 && ppem >= _startSz && ppem <= _endSz)
            {
                short val = _yMaxByPpem[ppem - _startSz];
                if (val != short.MinValue)
                {
                    yMax = val;
                    return true;
                }
            }

            yMax = 0;
            return false;
        }
    }
}
