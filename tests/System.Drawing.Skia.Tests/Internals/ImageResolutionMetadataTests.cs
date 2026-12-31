using System.Buffers.Binary;
using System.Drawing.Internals;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class ImageResolutionMetadataTests
{
    [Fact]
    public void Png_EmbedAndOverwriteResolution_RoundTripsDpi()
    {
        byte[] rawPng = EncodeSample(SKEncodedImageFormat.Png);

        byte[] first = ImageResolutionMetadata.EmbedResolution(rawPng, SKEncodedImageFormat.Png, 150f, 200f);
        Assert.True(ImageResolutionMetadata.TryReadResolution(first, out float x1, out float y1));
        Assert.InRange(x1, 149f, 151f);
        Assert.InRange(y1, 199f, 201f);

        // Overwriting an existing pHYs chunk should update in place without growing the buffer.
        byte[] second = ImageResolutionMetadata.EmbedResolution(first, SKEncodedImageFormat.Png, 300f, 300f);
        Assert.Equal(first.Length, second.Length);
        Assert.True(ImageResolutionMetadata.TryReadResolution(second, out float x2, out float y2));
        Assert.InRange(x2, 299f, 301f);
        Assert.InRange(y2, 299f, 301f);
    }

    [Fact]
    public void Jpeg_EmbedAndReadResolution_HandlesJfifAndDotsPerCm()
    {
        byte[] rawJpeg = EncodeSample(SKEncodedImageFormat.Jpeg);

        byte[] withDpi = ImageResolutionMetadata.EmbedResolution(rawJpeg, SKEncodedImageFormat.Jpeg, 144f, 192f);
        Assert.True(ImageResolutionMetadata.TryReadResolution(withDpi, out float x1, out float y1));
        Assert.Equal(144f, x1);
        Assert.Equal(192f, y1);

        // Calling EmbedResolution again should update the existing JFIF APP0 header in place.
        byte[] updated = ImageResolutionMetadata.EmbedResolution(withDpi, SKEncodedImageFormat.Jpeg, 72f, 96f);
        Assert.Equal(withDpi.Length, updated.Length);
        Assert.True(ImageResolutionMetadata.TryReadResolution(updated, out float x2, out float y2));
        Assert.Equal(72f, x2);
        Assert.Equal(96f, y2);

        // Synthetic JFIF with units = 2 (dots per cm): 100 dpcm => 254 dpi.
        byte[] dpcmJpeg =
        [
            0xFF, 0xD8,
            0xFF, 0xE0, 0x00, 0x10,
            (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0x00,
            0x01, 0x01,
            0x02,       // dots per cm
            0x00, 0x64, // 100
            0x00, 0x32, // 50
            0x00, 0x00,
            0xFF, 0xD9,
        ];
        Assert.True(ImageResolutionMetadata.TryReadResolution(dpcmJpeg, out float cx, out float cy));
        Assert.InRange(cx, 253.5f, 254.5f);
        Assert.InRange(cy, 126.5f, 127.5f);
    }

    [Fact]
    public void Bmp_EmbedAndReadResolution_RoundTripsDpi()
    {
        using var bmp = new SKBitmap(new SKImageInfo(4, 4, SKColorType.Bgra8888, SKAlphaType.Premul));
        bmp.Erase(SKColors.Red);
        using var ms = new MemoryStream();
        MultiFrameImageCodec.WriteBmp(ms, bmp, 96f, 96f);

        byte[] updated = ImageResolutionMetadata.EmbedResolution(ms.ToArray(), SKEncodedImageFormat.Bmp, 180f, 240f);
        Assert.True(ImageResolutionMetadata.TryReadResolution(updated, out float dx, out float dy));
        Assert.InRange(dx, 179f, 181f);
        Assert.InRange(dy, 239f, 241f);
    }

    [Fact]
    public void Tiff_TryReadTiffResolution_SupportsInchCmAndRejectsUnitNone()
    {
        byte[] cmTiff = BuildMinimalTiffWithResolution(littleEndian: false, xNum: 100, xDen: 1, yNum: 50, yDen: 1, unit: 3);
        Assert.True(ImageResolutionMetadata.TryReadTiffResolution(cmTiff, out float dx, out float dy));
        Assert.InRange(dx, 253.5f, 254.5f);
        Assert.InRange(dy, 126.5f, 127.5f);

        byte[] noUnitTiff = BuildMinimalTiffWithResolution(littleEndian: true, xNum: 150, xDen: 1, yNum: 150, yDen: 1, unit: 1);
        Assert.False(ImageResolutionMetadata.TryReadTiffResolution(noUnitTiff, out _, out _));
    }

    [Fact]
    public void InvalidInputs_ReturnOriginalOrFalse()
    {
        byte[] rawPng = EncodeSample(SKEncodedImageFormat.Png);

        byte[] invalidDpi = ImageResolutionMetadata.EmbedResolution(rawPng, SKEncodedImageFormat.Png, 0f, 96f);
        Assert.Equal(rawPng, invalidDpi);

        byte[] nanDpi = ImageResolutionMetadata.EmbedResolution(rawPng, SKEncodedImageFormat.Png, float.NaN, 96f);
        Assert.Equal(rawPng, nanDpi);

        byte[] unsupported = ImageResolutionMetadata.EmbedResolution(rawPng, SKEncodedImageFormat.Webp, 150f, 150f);
        Assert.Equal(rawPng, unsupported);

        Assert.False(ImageResolutionMetadata.TryReadResolution([1, 2, 3], out _, out _));
        Assert.False(ImageResolutionMetadata.TryReadResolution(new byte[32], out _, out _));
    }

    [Fact]
    public void Jpeg_ExifApp1AndSkippedMarkers_ReadsTiffResolution()
    {
        byte[] tiffPayload = BuildMinimalTiffWithResolution(littleEndian: true, xNum: 300, xDen: 1, yNum: 600, yDen: 2, unit: 2);
        byte[] exifHeader = [(byte)'E', (byte)'x', (byte)'i', (byte)'f', 0x00, 0x00];
        ushort segLen = (ushort)(2 + exifHeader.Length + tiffPayload.Length);

        using var ms = new MemoryStream();
        ms.Write([0xFF, 0xD8]); // SOI
        ms.Write([0xFF, 0xD0]); // RST0 standalone marker
        ms.Write([0xFF, 0xE2, 0x00, 0x04, 0xAA, 0xBB]); // Unknown APP2 segment
        ms.Write([0xFF, 0xE1, (byte)(segLen >> 8), (byte)(segLen & 0xFF)]); // APP1 EXIF
        ms.Write(exifHeader);
        ms.Write(tiffPayload);
        ms.Write([0xFF, 0xD9]); // EOI

        Assert.True(ImageResolutionMetadata.TryReadResolution(ms.ToArray(), out float dx, out float dy));
        Assert.Equal(300f, dx);
        Assert.Equal(300f, dy);
    }

    [Fact]
    public void Png_NonMeterPhysUnitAndTruncatedChunk_ReturnFalse()
    {
        // PNG with pHYs unit = 0 (aspect ratio only, not meters) should return false.
        byte[] nonMeterPng =
        [
            0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A,
            0x00, 0x00, 0x00, 0x09,
            (byte)'p', (byte)'H', (byte)'Y', (byte)'s',
            0x00, 0x00, 0x0B, 0x13,
            0x00, 0x00, 0x0B, 0x13,
            0x00, // unit = 0 (unknown)
            0x00, 0x00, 0x00, 0x00,
        ];
        Assert.False(ImageResolutionMetadata.TryReadResolution(nonMeterPng, out _, out _));

        // PNG with truncated chunk length should return false safely.
        byte[] truncatedPng =
        [
            0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A,
            0x00, 0x10, 0x00, 0x00,
            (byte)'I', (byte)'H', (byte)'D', (byte)'R',
            0x00, 0x00, 0x00, 0x00,
        ];
        Assert.False(ImageResolutionMetadata.TryReadResolution(truncatedPng, out _, out _));
    }

    [Fact]
    public void Jpeg_WithoutExistingJfifSegment_InsertsJfifApp0AndReadsBack()
    {
        // Minimal JPEG stream with SOI + DQT + EOI (no APP0 JFIF segment).
        byte[] rawNoJfif = [0xFF, 0xD8, 0xFF, 0xDB, 0x00, 0x04, 0x00, 0x10, 0xFF, 0xD9];

        byte[] embedded = ImageResolutionMetadata.EmbedResolution(rawNoJfif, SKEncodedImageFormat.Jpeg, 240f, 180f);
        Assert.Equal(rawNoJfif.Length + 18, embedded.Length);
        Assert.True(ImageResolutionMetadata.TryReadResolution(embedded, out float dx, out float dy));
        Assert.Equal(240f, dx);
        Assert.Equal(180f, dy);

        // Non-JPEG, non-PNG, and non-BMP byte buffers passed to specific format embedders return unchanged copies.
        byte[] notImage = [1, 2, 3, 4, 5, 6];
        Assert.Equal(notImage, ImageResolutionMetadata.EmbedResolution(notImage, SKEncodedImageFormat.Jpeg, 96f, 96f));
        Assert.Equal(notImage, ImageResolutionMetadata.EmbedResolution(notImage, SKEncodedImageFormat.Png, 96f, 96f));
        Assert.Equal(notImage, ImageResolutionMetadata.EmbedResolution(notImage, SKEncodedImageFormat.Bmp, 96f, 96f));
    }

    [Fact]
    public void Tiff_ShortAndLongResolutionTagsAndZeroDenominator_HandledCorrectly()
    {
        byte[] shortAndLongTiff = new byte[50];
        Span<byte> s = shortAndLongTiff;
        s[0] = (byte)'I';
        s[1] = (byte)'I';
        BinaryPrimitives.WriteUInt16LittleEndian(s.Slice(2, 2), 42);
        BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(4, 4), 8u);
        BinaryPrimitives.WriteUInt16LittleEndian(s.Slice(8, 2), 3);
        WriteEntry(s, 10, 282, 3, 1, 150u, le: true); // XResolution as SHORT (type 3)
        WriteEntry(s, 22, 283, 4, 1, 300u, le: true); // YResolution as LONG (type 4)
        WriteEntry(s, 34, 296, 3, 1, 2u, le: true);   // Inch

        Assert.True(ImageResolutionMetadata.TryReadTiffResolution(shortAndLongTiff, out float sx, out float sy));
        Assert.Equal(150f, sx);
        Assert.Equal(300f, sy);

        byte[] zeroDenTiff = BuildMinimalTiffWithResolution(littleEndian: true, xNum: 300, xDen: 0, yNum: 300, yDen: 1, unit: 2);
        Assert.False(ImageResolutionMetadata.TryReadTiffResolution(zeroDenTiff, out _, out _));
    }

    private static byte[] EncodeSample(SKEncodedImageFormat format)
    {
        using var bmp = new SKBitmap(new SKImageInfo(4, 4, SKColorType.Bgra8888, SKAlphaType.Premul));
        bmp.Erase(SKColors.Blue);
        using SKData data = bmp.Encode(format, 90);
        return data.ToArray();
    }

    private static byte[] BuildMinimalTiffWithResolution(bool littleEndian, uint xNum, uint xDen, uint yNum, uint yDen, ushort unit)
    {
        const ushort Entries = 3;
        uint ifdOffset = 8;
        uint xResOffset = ifdOffset + 2u + (Entries * 12u) + 4u;
        uint yResOffset = xResOffset + 8u;

        var buf = new byte[yResOffset + 8u];
        Span<byte> s = buf;

        if (littleEndian)
        {
            s[0] = (byte)'I';
            s[1] = (byte)'I';
            BinaryPrimitives.WriteUInt16LittleEndian(s.Slice(2, 2), 42);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(4, 4), ifdOffset);
            BinaryPrimitives.WriteUInt16LittleEndian(s.Slice(8, 2), Entries);
            WriteEntry(s, 10, 282, 5, 1, xResOffset, true);
            WriteEntry(s, 22, 283, 5, 1, yResOffset, true);
            WriteEntry(s, 34, 296, 3, 1, unit, true);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice((int)xResOffset, 4), xNum);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice((int)xResOffset + 4, 4), xDen);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice((int)yResOffset, 4), yNum);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice((int)yResOffset + 4, 4), yDen);
        }
        else
        {
            s[0] = (byte)'M';
            s[1] = (byte)'M';
            BinaryPrimitives.WriteUInt16BigEndian(s.Slice(2, 2), 42);
            BinaryPrimitives.WriteUInt32BigEndian(s.Slice(4, 4), ifdOffset);
            BinaryPrimitives.WriteUInt16BigEndian(s.Slice(8, 2), Entries);
            WriteEntry(s, 10, 282, 5, 1, xResOffset, false);
            WriteEntry(s, 22, 283, 5, 1, yResOffset, false);
            WriteEntry(s, 34, 296, 3, 1, (uint)unit << 16, false);
            BinaryPrimitives.WriteUInt32BigEndian(s.Slice((int)xResOffset, 4), xNum);
            BinaryPrimitives.WriteUInt32BigEndian(s.Slice((int)xResOffset + 4, 4), xDen);
            BinaryPrimitives.WriteUInt32BigEndian(s.Slice((int)yResOffset, 4), yNum);
            BinaryPrimitives.WriteUInt32BigEndian(s.Slice((int)yResOffset + 4, 4), yDen);
        }

        return buf;
    }

    private static void WriteEntry(Span<byte> s, int pos, ushort tag, ushort type, uint count, uint val, bool le)
    {
        if (le)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(s.Slice(pos, 2), tag);
            BinaryPrimitives.WriteUInt16LittleEndian(s.Slice(pos + 2, 2), type);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(pos + 4, 4), count);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(pos + 8, 4), val);
        }
        else
        {
            BinaryPrimitives.WriteUInt16BigEndian(s.Slice(pos, 2), tag);
            BinaryPrimitives.WriteUInt16BigEndian(s.Slice(pos + 2, 2), type);
            BinaryPrimitives.WriteUInt32BigEndian(s.Slice(pos + 4, 4), count);
            BinaryPrimitives.WriteUInt32BigEndian(s.Slice(pos + 8, 4), val);
        }
    }
}
