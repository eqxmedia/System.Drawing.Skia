using System.Buffers.Binary;
using System.Drawing.Internals;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class TrueTypeKerningCacheTests
{
    [Fact]
    public void NullOrInvalidInputs_ReturnZeroOrEmpty()
    {
        Assert.Equal(0f, TrueTypeKerningCache.GetKerningPixels(null, 1, 2, 12f));
        Assert.Equal(0f, TrueTypeKerningCache.GetKerningPixels(SKTypeface.Default, 0, 2, 12f));
        Assert.Equal(0f, TrueTypeKerningCache.GetKerningPixels(SKTypeface.Default, 1, 0, 12f));
        Assert.Equal(0f, TrueTypeKerningCache.GetKerningPixels(SKTypeface.Default, 1, 2, 0f));
        Assert.False(TrueTypeKerningCache.HasKerning(null));
        Assert.True(TrueTypeKerningCache.GetMap(null).IsEmpty);
        Assert.False(TrueTypeKerningCache.KerningMap.Empty.TryGetValue(1, 2, out _));
        Assert.Equal(0f, TrueTypeKerningCache.KerningMap.Empty.GetPixels(1, 2, 16f));
    }

    [Fact]
    public void ParseKernTableData_Version0AccumulateAndOverride_ParsesPairsAccurately()
    {
        // Header (4 bytes): version = 0, nTables = 2
        // Subtable 1 (26 bytes): horizontal format 0, accumulate, 2 pairs: (10, 20) = -100, (11, 21) = 0 (skipped)
        // Subtable 2 (20 bytes): horizontal format 0, accumulate, 1 pair: (10, 20) = -50 -> total -150
        byte[] data = new byte[4 + 26 + 20];
        Span<byte> s = data;
        BinaryPrimitives.WriteUInt16BigEndian(s.Slice(0, 2), 0); // version 0
        BinaryPrimitives.WriteUInt16BigEndian(s.Slice(2, 2), 2); // nTables

        // Subtable 1 at offset 4
        BinaryPrimitives.WriteUInt16BigEndian(s.Slice(4, 2), 0);   // version
        BinaryPrimitives.WriteUInt16BigEndian(s.Slice(6, 2), 26);  // length
        BinaryPrimitives.WriteUInt16BigEndian(s.Slice(8, 2), 0x0001); // format 0, horizontal
        BinaryPrimitives.WriteUInt16BigEndian(s.Slice(10, 2), 2);  // nPairs
        // Pair 0 at 18: (10, 20) = -100
        BinaryPrimitives.WriteUInt16BigEndian(s.Slice(18, 2), 10);
        BinaryPrimitives.WriteUInt16BigEndian(s.Slice(20, 2), 20);
        BinaryPrimitives.WriteInt16BigEndian(s.Slice(22, 2), -100);
        // Pair 1 at 24: (11, 21) = 0
        BinaryPrimitives.WriteUInt16BigEndian(s.Slice(24, 2), 11);
        BinaryPrimitives.WriteUInt16BigEndian(s.Slice(26, 2), 21);
        BinaryPrimitives.WriteInt16BigEndian(s.Slice(28, 2), 0);

        // Subtable 2 at offset 30
        BinaryPrimitives.WriteUInt16BigEndian(s.Slice(30, 2), 0);   // version
        BinaryPrimitives.WriteUInt16BigEndian(s.Slice(32, 2), 20);  // length
        BinaryPrimitives.WriteUInt16BigEndian(s.Slice(34, 2), 0x0001); // format 0, horizontal, accumulate
        BinaryPrimitives.WriteUInt16BigEndian(s.Slice(36, 2), 1);   // nPairs
        // Pair 0 at 44: (10, 20) = -50
        BinaryPrimitives.WriteUInt16BigEndian(s.Slice(44, 2), 10);
        BinaryPrimitives.WriteUInt16BigEndian(s.Slice(46, 2), 20);
        BinaryPrimitives.WriteInt16BigEndian(s.Slice(48, 2), -50);

        TrueTypeKerningCache.KerningMap map = TrueTypeKerningCache.ParseKernTableData(data, 1000);

        Assert.False(map.IsEmpty);
        Assert.True(map.TryGetValue(10, 20, out short kern));
        Assert.Equal(-150, kern);
        Assert.False(map.TryGetValue(11, 21, out _));
        Assert.Equal(-3f, map.GetPixels(10, 20, 20f), precision: 3);
        Assert.Equal(0f, map.GetPixels(99, 99, 20f));
    }

    [Fact]
    public void ParseKernTableData_Version1AppleTableAndInvalidHeaders_HandledCorrectly()
    {
        // Apple kern header (8 bytes): Fixed 0x00010000, uint32 nTables = 1
        // Subtable (22 bytes): uint32 length = 22, uint16 coverage = 0x0000 (horizontal format 0), uint16 tupleIndex = 0, uint16 nPairs = 1, 6 bytes search header, 6 bytes pair
        byte[] data = new byte[8 + 22];
        Span<byte> s = data;
        BinaryPrimitives.WriteUInt16BigEndian(s.Slice(0, 2), 1); // version 1
        BinaryPrimitives.WriteUInt16BigEndian(s.Slice(2, 2), 0);
        BinaryPrimitives.WriteUInt32BigEndian(s.Slice(4, 4), 1); // nTables

        BinaryPrimitives.WriteUInt32BigEndian(s.Slice(8, 4), 22); // subLength
        BinaryPrimitives.WriteUInt16BigEndian(s.Slice(12, 2), 0x0000); // format 0, horizontal
        BinaryPrimitives.WriteUInt16BigEndian(s.Slice(14, 2), 0); // tupleIndex
        BinaryPrimitives.WriteUInt16BigEndian(s.Slice(16, 2), 1); // nPairs
        // Pair at offset 8 + 16 = 24: (30, 40) = -80
        BinaryPrimitives.WriteUInt16BigEndian(s.Slice(24, 2), 30);
        BinaryPrimitives.WriteUInt16BigEndian(s.Slice(26, 2), 40);
        BinaryPrimitives.WriteInt16BigEndian(s.Slice(28, 2), -80);

        TrueTypeKerningCache.KerningMap map = TrueTypeKerningCache.ParseKernTableData(data, 2000);
        Assert.False(map.IsEmpty);
        Assert.True(map.TryGetValue(30, 40, out short kern));
        Assert.Equal(-80, kern);

        // Unsupported version 2 and truncated buffers return Empty.
        Assert.True(TrueTypeKerningCache.ParseKernTableData([0x00, 0x02, 0x00, 0x01], 2048).IsEmpty);
        Assert.True(TrueTypeKerningCache.ParseKernTableData([0x00, 0x00], 2048).IsEmpty);
    }
}
