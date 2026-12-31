using System.Buffers.Binary;
using System.Drawing.Internals;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class TrueTypeVdmxCacheTests
{
    [Fact]
    public void GetGridFitAscent_NullTypefaceOrNonPositivePixelSize_ReturnsRoundedExactAscent()
    {
        Assert.Equal(14f, TrueTypeVdmxCache.GetGridFitAscent(null, 16f, 13.6f));

        using SKTypeface tf = SKTypeface.Default;
        Assert.Equal(12f, TrueTypeVdmxCache.GetGridFitAscent(tf, 0f, 11.7f));
        Assert.Equal(12f, TrueTypeVdmxCache.GetGridFitAscent(tf, -5f, 11.7f));
    }

    [Fact]
    public void GetGridFitAscent_SystemFontsAndSyntheticSfntWithVdmx_AppliesVdmxYMaxClamp()
    {
        string[] candidateFamilies = ["Tahoma", "Arial", "Verdana", "Segoe UI", "DejaVu Sans"];
        foreach (string family in candidateFamilies)
        {
            using SKTypeface? tf = SKTypeface.FromFamilyName(family);
            if (tf is not null)
            {
                float ascent = TrueTypeVdmxCache.GetGridFitAscent(tf, 15.5f, 12.2f);
                Assert.True(ascent >= 12f);
            }
        }

        // Inject a valid VDMX table into a minimal SFNT wrapper or cloned font bytes if supported by the platform font manager.
        using SKTypeface? baseTf = SKTypeface.Default;
        using SKStreamAsset? fontStream = baseTf?.OpenStream(out _);
        if (fontStream is not null && fontStream.Length is > 64 and < 4_000_000)
        {
            byte[] originalSfnt = new byte[fontStream.Length];
            int read = fontStream.Read(originalSfnt, originalSfnt.Length);
            if (read == originalSfnt.Length && TryInjectVdmxTable(originalSfnt, ppem: 16, yMax: 29, out byte[] patchedSfnt))
            {
                using var skData = SKData.CreateCopy(patchedSfnt);
                using SKTypeface? customTf = SKTypeface.FromData(skData);
                if (customTf is not null)
                {
                    float clamped = TrueTypeVdmxCache.GetGridFitAscent(customTf, 16f, 13f);
                    Assert.Equal(29f, clamped);
                    float outsideRange = TrueTypeVdmxCache.GetGridFitAscent(customTf, 48f, 38.4f);
                    Assert.Equal(38f, outsideRange);
                }
            }
        }
    }

    private static bool TryInjectVdmxTable(ReadOnlySpan<byte> sfnt, ushort ppem, short yMax, out byte[] result)
    {
        result = [];
        uint sfntVersion = BinaryPrimitives.ReadUInt32BigEndian(sfnt[..4]);
        if (sfntVersion is not 0x00010000u and not 0x4F54544Fu)
        {
            return false;
        }

        ushort numTables = BinaryPrimitives.ReadUInt16BigEndian(sfnt.Slice(4, 2));
        if (12 + (numTables * 16) > sfnt.Length)
        {
            return false;
        }

        const uint VdmxTag = 0x56444D58u;
        var keptTables = new List<(uint Tag, byte[] Data)>(numTables + 1);
        for (int i = 0; i < numTables; i++)
        {
            int recOff = 12 + (i * 16);
            uint tag = BinaryPrimitives.ReadUInt32BigEndian(sfnt.Slice(recOff, 4));
            if (tag == VdmxTag)
            {
                continue;
            }

            uint offset = BinaryPrimitives.ReadUInt32BigEndian(sfnt.Slice(recOff + 8, 4));
            uint length = BinaryPrimitives.ReadUInt32BigEndian(sfnt.Slice(recOff + 12, 4));
            if ((ulong)offset + length > (ulong)sfnt.Length)
            {
                return false;
            }

            keptTables.Add((tag, sfnt.Slice((int)offset, (int)length).ToArray()));
        }

        // Build a 28-byte VDMX table with 2 ratio records: default (0,0,0) and 1:1 (1,1,1) pointing to group at offset 18.
        byte[] vdmx = new byte[28];
        Span<byte> v = vdmx;
        BinaryPrimitives.WriteUInt16BigEndian(v[..2], 0);       // version
        BinaryPrimitives.WriteUInt16BigEndian(v.Slice(2, 2), 1); // numRecs
        BinaryPrimitives.WriteUInt16BigEndian(v.Slice(4, 2), 2); // numRatios
        // Ratio 0: (bCharSet=1, xRatio=0, yStart=0, yEnd=0)
        v[6] = 1;
        // Ratio 1: (bCharSet=1, xRatio=1, yStart=1, yEnd=1)
        v[10] = 1;
        v[11] = 1;
        v[12] = 1;
        v[13] = 1;
        // Group offsets: [18, 18]
        BinaryPrimitives.WriteUInt16BigEndian(v.Slice(14, 2), 18);
        BinaryPrimitives.WriteUInt16BigEndian(v.Slice(16, 2), 18);
        // Group at offset 18: recs=1, startsz=ppem, endsz=ppem, entry=(ppem, yMax, -5)
        BinaryPrimitives.WriteUInt16BigEndian(v.Slice(18, 2), 1);
        v[20] = (byte)ppem;
        v[21] = (byte)ppem;
        BinaryPrimitives.WriteUInt16BigEndian(v.Slice(22, 2), ppem);
        BinaryPrimitives.WriteInt16BigEndian(v.Slice(24, 2), yMax);
        BinaryPrimitives.WriteInt16BigEndian(v.Slice(26, 2), -5);

        keptTables.Add((VdmxTag, vdmx));
        keptTables.Sort(static (a, b) => a.Tag.CompareTo(b.Tag));

        ushort totalTables = (ushort)keptTables.Count;
        int dirEnd = 12 + (totalTables * 16);
        int totalSize = dirEnd;
        foreach ((_, byte[] tableBytes) in keptTables)
        {
            totalSize += (tableBytes.Length + 3) & ~3;
        }

        result = new byte[totalSize];
        Span<byte> dst = result;
        BinaryPrimitives.WriteUInt32BigEndian(dst[..4], sfntVersion);
        BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(4, 2), totalTables);

        int dataCursor = dirEnd;
        for (int i = 0; i < totalTables; i++)
        {
            (uint tag, byte[] tableBytes) = keptTables[i];
            int recOff = 12 + (i * 16);
            BinaryPrimitives.WriteUInt32BigEndian(dst.Slice(recOff, 4), tag);
            BinaryPrimitives.WriteUInt32BigEndian(dst.Slice(recOff + 4, 4), 0u);
            BinaryPrimitives.WriteUInt32BigEndian(dst.Slice(recOff + 8, 4), (uint)dataCursor);
            BinaryPrimitives.WriteUInt32BigEndian(dst.Slice(recOff + 12, 4), (uint)tableBytes.Length);
            tableBytes.CopyTo(dst.Slice(dataCursor, tableBytes.Length));
            dataCursor += (tableBytes.Length + 3) & ~3;
        }

        return true;
    }
}
