using System.Buffers.Binary;
using System.Drawing.Imaging;
using System.Drawing.Internals;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class MultiFrameImageCodecTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WriteTiff_AndDecodeFromBytes_RoundTripsMultiPageAndDpi(bool compress)
    {
        using var page0 = CreateSKBitmap(6, 4, new SKColor(220, 30, 40, 255));
        using var page1 = CreateSKBitmap(6, 4, new SKColor(20, 180, 90, 255));
        using var ms = new MemoryStream();

        MultiFrameImageCodec.WriteTiff(ms, [page0, page1], compress, dpiX: 150f, dpiY: 200f);

        DecodedImageResult? decoded = MultiFrameImageCodec.DecodeFromBytes(ms.ToArray());
        Assert.NotNull(decoded);
        try
        {
            Assert.Equal(ImageFormat.Tiff, decoded.RawFormat);
            Assert.Equal(FrameDimension.Page.Guid, decoded.FrameDimensionGuid);
            Assert.NotNull(decoded.Frames);
            Assert.Equal(2, decoded.Frames.Length);
            Assert.NotNull(decoded.DpiX);
            Assert.NotNull(decoded.DpiY);
            Assert.InRange(decoded.DpiX.Value, 149f, 151f);
            Assert.InRange(decoded.DpiY.Value, 199f, 201f);

            SKColor p0 = decoded.Frames[0].GetPixel(2, 2);
            SKColor p1 = decoded.Frames[1].GetPixel(2, 2);
            Assert.Equal(new SKColor(220, 30, 40, 255), p0);
            Assert.Equal(new SKColor(20, 180, 90, 255), p1);
        }
        finally
        {
            DisposeDecoded(decoded);
        }
    }

    [Fact]
    public void WriteTiff_EmptyPages_WritesNothing()
    {
        using var ms = new MemoryStream();
        MultiFrameImageCodec.WriteTiff(ms, [], compress: true, dpiX: 96f, dpiY: 96f);

        Assert.Equal(0, ms.Length);
    }

    [Fact]
    public void WriteBmp_AndDecodeFromStream_RoundTripsPixelsAndDpi()
    {
        using var src = CreateSKBitmap(5, 5, new SKColor(15, 110, 210, 255));
        using var ms = new MemoryStream();

        MultiFrameImageCodec.WriteBmp(ms, src, dpiX: 120f, dpiY: 144f);
        ms.Position = 0;

        DecodedImageResult? decoded = MultiFrameImageCodec.DecodeFromStream(ms);
        Assert.NotNull(decoded);
        try
        {
            Assert.Equal(ImageFormat.Bmp, decoded.RawFormat);
            Assert.Equal(5, decoded.PrimaryBitmap.Width);
            Assert.Equal(5, decoded.PrimaryBitmap.Height);
            Assert.NotNull(decoded.DpiX);
            Assert.NotNull(decoded.DpiY);
            Assert.InRange(decoded.DpiX.Value, 119f, 121f);
            Assert.InRange(decoded.DpiY.Value, 143f, 145f);

            SKColor px = decoded.PrimaryBitmap.GetPixel(2, 2);
            Assert.Equal(15, px.Red);
            Assert.Equal(110, px.Green);
            Assert.Equal(210, px.Blue);
        }
        finally
        {
            DisposeDecoded(decoded);
        }
    }

    [Fact]
    public void DecodeFromBytes_BigEndianPackBitsGrayscaleTiff_DecodesCorrectly()
    {
        byte[] tiff = BuildBigEndianPackBitsGrayscaleTiff(width: 2, height: 2, grayValue: 180);

        DecodedImageResult? decoded = MultiFrameImageCodec.DecodeFromBytes(tiff);
        Assert.NotNull(decoded);
        try
        {
            Assert.Equal(ImageFormat.Tiff, decoded.RawFormat);
            Assert.Equal(2, decoded.PrimaryBitmap.Width);
            Assert.Equal(2, decoded.PrimaryBitmap.Height);
            SKColor px = decoded.PrimaryBitmap.GetPixel(1, 1);
            Assert.Equal(180, px.Red);
            Assert.Equal(180, px.Green);
            Assert.Equal(180, px.Blue);
        }
        finally
        {
            DisposeDecoded(decoded);
        }
    }

    [Fact]
    public void DecodeFromFileAndBytes_InvalidOrMissingInput_ReturnsNull()
    {
        Assert.Null(MultiFrameImageCodec.DecodeFromBytes([1, 2]));
        Assert.Null(MultiFrameImageCodec.DecodeFromBytes([0x00, 0x01, 0x02, 0x03, 0x04]));
        Assert.Null(MultiFrameImageCodec.DecodeFromFile(Path.Combine(Path.GetTempPath(), $"missing_{Guid.NewGuid():N}.png")));
    }

    [Fact]
    public void MultiFrameSaveSession_FlushesPagesAndRejectsPostFlushAdditions()
    {
        using var page0 = CreateSKBitmap(4, 4, SKColors.Red);
        using var page1 = CreateSKBitmap(4, 4, SKColors.Blue);
        using var ms = new MemoryStream();

        using (var session = new MultiFrameSaveSession(ms, ownsStream: false, compress: true, dpiX: 96f, dpiY: 96f, page0))
        {
            session.AddPage(page1);
            session.FlushAndClose();
            Assert.Throws<InvalidOperationException>(() => session.AddPage(page1));
        }

        DecodedImageResult? decoded = MultiFrameImageCodec.DecodeFromBytes(ms.ToArray());
        Assert.NotNull(decoded);
        try
        {
            Assert.NotNull(decoded.Frames);
            Assert.Equal(2, decoded.Frames.Length);
        }
        finally
        {
            DisposeDecoded(decoded);
        }
    }

    private static SKBitmap CreateSKBitmap(int width, int height, SKColor color)
    {
        var bmp = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        bmp.Erase(color);
        return bmp;
    }

    private static void DisposeDecoded(DecodedImageResult decoded)
    {
        if (decoded.Frames is not null)
        {
            foreach (SKBitmap frame in decoded.Frames)
            {
                frame.Dispose();
            }
        }
        else
        {
            decoded.PrimaryBitmap.Dispose();
        }
    }

    private static byte[] BuildBigEndianPackBitsGrayscaleTiff(int width, int height, byte grayValue)
    {
        // PackBits repeat run for (width * height) identical bytes: header = -(count - 1)
        int pixelCount = width * height;
        byte[] strip = [(byte)(sbyte)(1 - pixelCount), grayValue];

        const ushort EntryCount = 9;
        uint ifdOffset = 8;
        uint stripOffset = ifdOffset + 2u + (EntryCount * 12u) + 4u;

        var bytes = new byte[stripOffset + strip.Length];
        Span<byte> span = bytes;

        // Big-endian TIFF header ("MM", 42, IFD offset)
        span[0] = (byte)'M';
        span[1] = (byte)'M';
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(2, 2), 42);
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(4, 4), ifdOffset);

        int pos = (int)ifdOffset;
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(pos, 2), EntryCount);
        pos += 2;

        WriteBigEndianIfd(span, ref pos, 256, 4, 1, (uint)width);      // ImageWidth
        WriteBigEndianIfd(span, ref pos, 257, 4, 1, (uint)height);     // ImageLength
        WriteBigEndianIfd(span, ref pos, 258, 3, 1, 8u << 16);         // BitsPerSample = 8
        WriteBigEndianIfd(span, ref pos, 259, 3, 1, 32773u << 16);     // Compression = PackBits
        WriteBigEndianIfd(span, ref pos, 262, 3, 1, 1u << 16);         // Photometric = BlackIsZero
        WriteBigEndianIfd(span, ref pos, 273, 4, 1, stripOffset);      // StripOffsets
        WriteBigEndianIfd(span, ref pos, 277, 3, 1, 1u << 16);         // SamplesPerPixel = 1
        WriteBigEndianIfd(span, ref pos, 278, 4, 1, (uint)height);     // RowsPerStrip
        WriteBigEndianIfd(span, ref pos, 279, 4, 1, (uint)strip.Length); // StripByteCounts

        // Next IFD = 0
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(pos, 4), 0u);
        strip.CopyTo(span[(int)stripOffset..]);
        return bytes;
    }

    private static void WriteBigEndianIfd(Span<byte> span, ref int pos, ushort tag, ushort type, uint count, uint valueOrOffset)
    {
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(pos, 2), tag);
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(pos + 2, 2), type);
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(pos + 4, 4), count);
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(pos + 8, 4), valueOrOffset);
        pos += 12;
    }
}
