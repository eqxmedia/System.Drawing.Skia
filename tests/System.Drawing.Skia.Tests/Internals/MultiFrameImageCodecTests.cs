using System.Buffers.Binary;
using System.Drawing.Imaging;
using System.Drawing.Internals;
using System.IO.Compression;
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
    public void DecodeFromBytes_TiffVariantsAndMalformedStrips_HandlesRgbaRgbWhiteIsZeroRawDeflateAndPackBitsLiteral()
    {
        // 1. Uncompressed 4-sample RGBA little-endian TIFF.
        byte[] rgbaStrip = [200, 100, 50, 128, 10, 20, 30, 255];
        byte[] rgbaTiff = BuildLittleEndianTiff(2, 1, samplesPerPixel: 4, compression: 1, photometric: 2, rgbaStrip);
        DecodedImageResult? rgbaDecoded = MultiFrameImageCodec.DecodeFromBytes(rgbaTiff);
        Assert.NotNull(rgbaDecoded);
        try
        {
            Assert.Equal(128, rgbaDecoded.PrimaryBitmap.GetPixel(0, 0).Alpha);
            Assert.Equal(255, rgbaDecoded.PrimaryBitmap.GetPixel(1, 0).Alpha);
        }
        finally
        {
            DisposeDecoded(rgbaDecoded);
        }

        // 2. Raw Deflate (non-zlib header) 3-sample RGB TIFF.
        byte[] rgbRaw = [250, 120, 40, 30, 140, 220];
        byte[] rawDeflated;
        using (var deflateMs = new MemoryStream())
        {
            using (var ds = new DeflateStream(deflateMs, CompressionLevel.Fastest, leaveOpen: true))
            {
                ds.Write(rgbRaw);
            }

            rawDeflated = deflateMs.ToArray();
        }

        byte[] deflateTiff = BuildLittleEndianTiff(2, 1, samplesPerPixel: 3, compression: 8, photometric: 2, rawDeflated);
        DecodedImageResult? rgbDecoded = MultiFrameImageCodec.DecodeFromBytes(deflateTiff);
        Assert.NotNull(rgbDecoded);
        try
        {
            SKColor c0 = rgbDecoded.PrimaryBitmap.GetPixel(0, 0);
            Assert.Equal(250, c0.Red);
            Assert.Equal(120, c0.Green);
            Assert.Equal(40, c0.Blue);
        }
        finally
        {
            DisposeDecoded(rgbDecoded);
        }

        // 3. PackBits literal run + no-op (-128) + WhiteIsZero (photometric = 0) grayscale TIFF.
        byte[] packBitsLiteral = [0x80, 0x01, 55, 200]; // -128 no-op, then literal run of 2 bytes: [55, 200]
        byte[] whiteZeroTiff = BuildLittleEndianTiff(2, 1, samplesPerPixel: 1, compression: 32773, photometric: 0, packBitsLiteral);
        DecodedImageResult? wzDecoded = MultiFrameImageCodec.DecodeFromBytes(whiteZeroTiff);
        Assert.NotNull(wzDecoded);
        try
        {
            Assert.Equal(200, wzDecoded.PrimaryBitmap.GetPixel(0, 0).Red); // 255 - 55 = 200
            Assert.Equal(55, wzDecoded.PrimaryBitmap.GetPixel(1, 0).Red);  // 255 - 200 = 55
        }
        finally
        {
            DisposeDecoded(wzDecoded);
        }

        // 4. Unsupported compression and truncated uncompressed strip return null cleanly.
        byte[] badCompTiff = BuildLittleEndianTiff(2, 1, samplesPerPixel: 3, compression: 99, photometric: 2, rgbRaw);
        Assert.Null(MultiFrameImageCodec.DecodeFromBytes(badCompTiff));

        byte[] shortStripTiff = BuildLittleEndianTiff(2, 1, samplesPerPixel: 3, compression: 1, photometric: 2, [1, 2]);
        Assert.Null(MultiFrameImageCodec.DecodeFromBytes(shortStripTiff));

        byte[] corruptDeflateTiff = BuildLittleEndianTiff(2, 1, samplesPerPixel: 3, compression: 8, photometric: 2, [0xFF, 0xFF, 0xFF]);
        Assert.Null(MultiFrameImageCodec.DecodeFromBytes(corruptDeflateTiff));
    }

    [Fact]
    public void DecodeFromFile_ValidPng_ReturnsDecodedBitmap()
    {
        string tempPng = Path.Combine(Path.GetTempPath(), $"mfic_{Guid.NewGuid():N}.png");
        try
        {
            using (var bmp = CreateSKBitmap(4, 3, SKColors.Teal))
            using (SKData encoded = bmp.Encode(SKEncodedImageFormat.Png, 90))
            {
                File.WriteAllBytes(tempPng, encoded.ToArray());
            }

            DecodedImageResult? decoded = MultiFrameImageCodec.DecodeFromFile(tempPng);
            Assert.NotNull(decoded);
            try
            {
                Assert.Equal(ImageFormat.Png, decoded.RawFormat);
                Assert.Equal(4, decoded.PrimaryBitmap.Width);
                Assert.Equal(3, decoded.PrimaryBitmap.Height);
            }
            finally
            {
                DisposeDecoded(decoded);
            }
        }
        finally
        {
            if (File.Exists(tempPng))
            {
                File.Delete(tempPng);
            }
        }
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

    private static byte[] BuildLittleEndianTiff(
        int width,
        int height,
        ushort samplesPerPixel,
        ushort compression,
        ushort photometric,
        ReadOnlySpan<byte> strip)
    {
        const ushort EntryCount = 9;
        uint ifdOffset = 8;
        uint bpsArrayOffset = ifdOffset + 2u + (EntryCount * 12u) + 4u;
        uint extraBpsBytes = samplesPerPixel > 2 ? (uint)(samplesPerPixel * 2) : 0u;
        uint stripOffset = bpsArrayOffset + extraBpsBytes;

        byte[] bytes = new byte[stripOffset + strip.Length];
        Span<byte> span = bytes;
        span[0] = (byte)'I';
        span[1] = (byte)'I';
        BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(2, 2), 42);
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(4, 4), ifdOffset);

        int pos = (int)ifdOffset;
        BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(pos, 2), EntryCount);
        pos += 2;

        uint bpsVal = samplesPerPixel <= 2 ? 8u | (8u << 16) : bpsArrayOffset;
        if (samplesPerPixel > 2)
        {
            for (int i = 0; i < samplesPerPixel; i++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(span.Slice((int)bpsArrayOffset + (i * 2), 2), 8);
            }
        }

        WriteLittleEndianIfd(span, ref pos, 256, 4, 1, (uint)width);
        WriteLittleEndianIfd(span, ref pos, 257, 4, 1, (uint)height);
        WriteLittleEndianIfd(span, ref pos, 258, 3, samplesPerPixel, bpsVal);
        WriteLittleEndianIfd(span, ref pos, 259, 3, 1, compression);
        WriteLittleEndianIfd(span, ref pos, 262, 3, 1, photometric);
        WriteLittleEndianIfd(span, ref pos, 273, 4, 1, stripOffset);
        WriteLittleEndianIfd(span, ref pos, 277, 1, 1, samplesPerPixel); // type 1 (BYTE)
        WriteLittleEndianIfd(span, ref pos, 278, 4, 1, (uint)height);
        WriteLittleEndianIfd(span, ref pos, 279, 4, 1, (uint)strip.Length);

        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(pos, 4), 0u);
        strip.CopyTo(span[(int)stripOffset..]);
        return bytes;
    }

    private static void WriteLittleEndianIfd(Span<byte> span, ref int pos, ushort tag, ushort type, uint count, uint valueOrOffset)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(pos, 2), tag);
        BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(pos + 2, 2), type);
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(pos + 4, 4), count);
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(pos + 8, 4), valueOrOffset);
        pos += 12;
    }
}
