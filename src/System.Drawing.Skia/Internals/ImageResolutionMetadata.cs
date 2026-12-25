using System.Buffers.Binary;
using SkiaSharp;

namespace System.Drawing.Internals;

internal static class ImageResolutionMetadata
{
    private const float MetersPerInch = 0.0254f;
    private const float CentimetersPerInch = 2.54f;
    private const float MinValidDpi = 1f;
    private const float MaxValidDpi = 65535f;

    private const ushort TiffTagXResolution = 282;
    private const ushort TiffTagYResolution = 283;
    private const ushort TiffTagResolutionUnit = 296;
    private const ushort TiffTypeShort = 3;
    private const ushort TiffTypeLong = 4;
    private const ushort TiffTypeRational = 5;

    public static bool TryReadResolution(ReadOnlySpan<byte> data, out float dpiX, out float dpiY)
    {
        dpiX = 0f;
        dpiY = 0f;
        if (data.Length < 16)
        {
            return false;
        }

        if (IsPng(data))
        {
            return TryReadPngResolution(data, out dpiX, out dpiY);
        }

        if (IsJpeg(data))
        {
            return TryReadJpegResolution(data, out dpiX, out dpiY);
        }

        if (IsBmp(data))
        {
            return TryReadBmpResolution(data, out dpiX, out dpiY);
        }

        if (IsTiff(data))
        {
            return TryReadTiffResolution(data, out dpiX, out dpiY);
        }

        return false;
    }

    public static byte[] EmbedResolution(ReadOnlySpan<byte> encoded, SKEncodedImageFormat format, float dpiX, float dpiY)
    {
        if (!IsValidDpi(dpiX) || !IsValidDpi(dpiY))
        {
            return encoded.ToArray();
        }

        return format switch
        {
            SKEncodedImageFormat.Png => EmbedPngResolution(encoded, dpiX, dpiY),
            SKEncodedImageFormat.Jpeg => EmbedJpegResolution(encoded, dpiX, dpiY),
            SKEncodedImageFormat.Bmp => EmbedBmpResolution(encoded, dpiX, dpiY),
            _ => encoded.ToArray(),
        };
    }

    private static bool IsValidDpi(float dpi)
        => float.IsFinite(dpi) && dpi >= MinValidDpi && dpi <= MaxValidDpi;

    private static bool IsPng(ReadOnlySpan<byte> data)
        => data.Length >= 8
            && data[0] == 0x89
            && data[1] == (byte)'P'
            && data[2] == (byte)'N'
            && data[3] == (byte)'G'
            && data[4] == 0x0D
            && data[5] == 0x0A
            && data[6] == 0x1A
            && data[7] == 0x0A;

    private static bool IsJpeg(ReadOnlySpan<byte> data)
        => data.Length >= 4 && data[0] == 0xFF && data[1] == 0xD8;

    private static bool IsBmp(ReadOnlySpan<byte> data)
        => data.Length >= 54 && data[0] == (byte)'B' && data[1] == (byte)'M';

    private static bool IsTiff(ReadOnlySpan<byte> data)
        => data.Length >= 8
            && ((data[0] == (byte)'I' && data[1] == (byte)'I' && data[2] == 42 && data[3] == 0)
                || (data[0] == (byte)'M' && data[1] == (byte)'M' && data[2] == 0 && data[3] == 42));

    private static bool TryReadPngResolution(ReadOnlySpan<byte> data, out float dpiX, out float dpiY)
    {
        dpiX = 0f;
        dpiY = 0f;
        int pos = 8;

        while (pos + 12 <= data.Length)
        {
            uint len = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(pos, 4));
            if (len > (uint)(data.Length - pos - 12))
            {
                break;
            }

            ReadOnlySpan<byte> type = data.Slice(pos + 4, 4);
            if (IsChunkType(type, (byte)'p', (byte)'H', (byte)'Y', (byte)'s'))
            {
                return len == 9 && TryParsePngPhysPayload(data.Slice(pos + 8, 9), out dpiX, out dpiY);
            }

            if (IsChunkType(type, (byte)'I', (byte)'D', (byte)'A', (byte)'T'))
            {
                break;
            }

            pos += 12 + (int)len;
        }

        return false;
    }

    private static bool IsChunkType(ReadOnlySpan<byte> type, byte b0, byte b1, byte b2, byte b3)
        => type[0] == b0 && type[1] == b1 && type[2] == b2 && type[3] == b3;

    private static bool TryParsePngPhysPayload(ReadOnlySpan<byte> payload, out float dpiX, out float dpiY)
    {
        dpiX = 0f;
        dpiY = 0f;
        uint ppuX = BinaryPrimitives.ReadUInt32BigEndian(payload[..4]);
        uint ppuY = BinaryPrimitives.ReadUInt32BigEndian(payload.Slice(4, 4));
        byte unit = payload[8];
        if (unit != 1 || ppuX == 0 || ppuY == 0)
        {
            return false;
        }

        float rx = ppuX * MetersPerInch;
        float ry = ppuY * MetersPerInch;
        if (!IsValidDpi(rx) || !IsValidDpi(ry))
        {
            return false;
        }

        dpiX = rx;
        dpiY = ry;
        return true;
    }

    private static bool TryReadJpegResolution(ReadOnlySpan<byte> data, out float dpiX, out float dpiY)
    {
        dpiX = 0f;
        dpiY = 0f;
        int pos = 2;

        while (TryReadNextJpegMarker(data, ref pos, out byte marker))
        {
            if (marker is 0xD9 or 0xDA)
            {
                break;
            }

            if (marker is 0x00 or 0x01 or (>= 0xD0 and <= 0xD8))
            {
                continue;
            }

            if (pos + 2 > data.Length)
            {
                break;
            }

            ushort segLen = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(pos, 2));
            if (segLen < 2 || pos + segLen > data.Length)
            {
                break;
            }

            ReadOnlySpan<byte> payload = data.Slice(pos + 2, segLen - 2);
            if (TryParseJpegSegment(marker, payload, out dpiX, out dpiY))
            {
                return true;
            }

            pos += segLen;
        }

        return false;
    }

    private static bool TryReadNextJpegMarker(ReadOnlySpan<byte> data, ref int pos, out byte marker)
    {
        marker = 0;
        while (pos + 4 <= data.Length)
        {
            if (data[pos] != 0xFF)
            {
                pos++;
                continue;
            }

            while (pos < data.Length && data[pos] == 0xFF)
            {
                pos++;
            }

            if (pos >= data.Length)
            {
                return false;
            }

            marker = data[pos++];
            return true;
        }

        return false;
    }

    private static bool TryParseJpegSegment(byte marker, ReadOnlySpan<byte> payload, out float dpiX, out float dpiY)
    {
        if (marker == 0xE0)
        {
            return TryParseJfifPayload(payload, out dpiX, out dpiY);
        }

        if (marker == 0xE1)
        {
            return TryParseExifPayload(payload, out dpiX, out dpiY);
        }

        dpiX = 0f;
        dpiY = 0f;
        return false;
    }

    private static bool TryParseJfifPayload(ReadOnlySpan<byte> payload, out float dpiX, out float dpiY)
    {
        dpiX = 0f;
        dpiY = 0f;
        if (payload.Length < 12
            || payload[0] != (byte)'J'
            || payload[1] != (byte)'F'
            || payload[2] != (byte)'I'
            || payload[3] != (byte)'F'
            || payload[4] != 0)
        {
            return false;
        }

        byte units = payload[7];
        ushort xDensity = BinaryPrimitives.ReadUInt16BigEndian(payload.Slice(8, 2));
        ushort yDensity = BinaryPrimitives.ReadUInt16BigEndian(payload.Slice(10, 2));
        if (xDensity == 0 || yDensity == 0)
        {
            return false;
        }

        if (units == 1)
        {
            dpiX = xDensity;
            dpiY = yDensity;
            return true;
        }

        if (units == 2)
        {
            dpiX = xDensity * CentimetersPerInch;
            dpiY = yDensity * CentimetersPerInch;
            return true;
        }

        return false;
    }

    private static bool TryParseExifPayload(ReadOnlySpan<byte> payload, out float dpiX, out float dpiY)
    {
        dpiX = 0f;
        dpiY = 0f;
        if (payload.Length < 14
            || payload[0] != (byte)'E'
            || payload[1] != (byte)'x'
            || payload[2] != (byte)'i'
            || payload[3] != (byte)'f'
            || payload[4] != 0
            || payload[5] != 0)
        {
            return false;
        }

        ReadOnlySpan<byte> tiffSlice = payload[6..];
        return IsTiff(tiffSlice) && TryReadTiffResolution(tiffSlice, out dpiX, out dpiY);
    }

    private static bool TryReadBmpResolution(ReadOnlySpan<byte> data, out float dpiX, out float dpiY)
    {
        dpiX = 0f;
        dpiY = 0f;
        uint dibHeaderSize = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(14, 4));
        if (dibHeaderSize < 40)
        {
            return false;
        }

        int xPpm = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(38, 4));
        int yPpm = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(42, 4));
        if (xPpm <= 0 || yPpm <= 0)
        {
            return false;
        }

        float rx = xPpm * MetersPerInch;
        float ry = yPpm * MetersPerInch;
        if (!IsValidDpi(rx) || !IsValidDpi(ry))
        {
            return false;
        }

        dpiX = rx;
        dpiY = ry;
        return true;
    }

    internal static bool TryReadTiffResolution(ReadOnlySpan<byte> data, out float dpiX, out float dpiY)
    {
        dpiX = 0f;
        dpiY = 0f;
        if (!IsTiff(data))
        {
            return false;
        }

        bool littleEndian = data[0] == (byte)'I';
        uint ifdOffset = ReadUInt32(data, 4, littleEndian);
        if (ifdOffset == 0 || ifdOffset + 2 > (uint)data.Length)
        {
            return false;
        }

        int pos = (int)ifdOffset;
        ushort entryCount = ReadUInt16(data, pos, littleEndian);
        pos += 2;
        if (pos + (entryCount * 12) > data.Length)
        {
            return false;
        }

        float rawX = 0f;
        float rawY = 0f;
        ushort unit = 2; // Default in TIFF 6.0 is 2 (inch)

        for (int i = 0; i < entryCount; i++)
        {
            int entryPos = pos + (i * 12);
            ushort tag = ReadUInt16(data, entryPos, littleEndian);
            ushort type = ReadUInt16(data, entryPos + 2, littleEndian);
            int valPos = entryPos + 8;

            switch (tag)
            {
                case TiffTagXResolution:
                    {
                        rawX = ReadTiffResolutionTag(data, type, valPos, littleEndian);
                        break;
                    }

                case TiffTagYResolution:
                    {
                        rawY = ReadTiffResolutionTag(data, type, valPos, littleEndian);
                        break;
                    }

                case TiffTagResolutionUnit:
                    {
                        unit = type == TiffTypeShort
                            ? ReadUInt16(data, valPos, littleEndian)
                            : (ushort)ReadUInt32(data, valPos, littleEndian);
                        break;
                    }
            }
        }

        if (rawX <= 0f || rawY <= 0f || unit == 1)
        {
            return false;
        }

        float factor = unit == 3 ? CentimetersPerInch : 1f;
        float rx = rawX * factor;
        float ry = rawY * factor;
        if (!IsValidDpi(rx) || !IsValidDpi(ry))
        {
            return false;
        }

        dpiX = rx;
        dpiY = ry;
        return true;
    }

    private static float ReadTiffResolutionTag(ReadOnlySpan<byte> data, ushort type, int valPos, bool littleEndian)
    {
        if (type == TiffTypeRational)
        {
            uint offset = ReadUInt32(data, valPos, littleEndian);
            if (offset + 8 <= (uint)data.Length)
            {
                uint num = ReadUInt32(data, (int)offset, littleEndian);
                uint den = ReadUInt32(data, (int)offset + 4, littleEndian);
                return den > 0 ? (float)num / den : 0f;
            }

            return 0f;
        }

        if (type == TiffTypeShort)
        {
            return ReadUInt16(data, valPos, littleEndian);
        }

        if (type == TiffTypeLong)
        {
            return ReadUInt32(data, valPos, littleEndian);
        }

        return 0f;
    }

    private static byte[] EmbedPngResolution(ReadOnlySpan<byte> png, float dpiX, float dpiY)
    {
        if (!IsPng(png) || png.Length < 33)
        {
            return png.ToArray();
        }

        Span<byte> physChunk = stackalloc byte[21];
        BinaryPrimitives.WriteUInt32BigEndian(physChunk[..4], 9u);
        physChunk[4] = (byte)'p';
        physChunk[5] = (byte)'H';
        physChunk[6] = (byte)'Y';
        physChunk[7] = (byte)'s';

        // Match GDI+ PNG encoder truncation/rounding to pixels per meter
        uint ppuX = (uint)Math.Max(1, (int)MathF.Round(dpiX / MetersPerInch));
        uint ppuY = (uint)Math.Max(1, (int)MathF.Round(dpiY / MetersPerInch));
        BinaryPrimitives.WriteUInt32BigEndian(physChunk.Slice(8, 4), ppuX);
        BinaryPrimitives.WriteUInt32BigEndian(physChunk.Slice(12, 4), ppuY);
        physChunk[16] = 1; // meter

        uint crc = ComputeCrc32(physChunk.Slice(4, 13));
        BinaryPrimitives.WriteUInt32BigEndian(physChunk.Slice(17, 4), crc);

        // Check if pHYs already exists before IDAT; if so, overwrite it in-place.
        int pos = 8;
        int insertAfterIhdr = -1;
        while (pos + 12 <= png.Length)
        {
            uint len = BinaryPrimitives.ReadUInt32BigEndian(png.Slice(pos, 4));
            if (len > (uint)(png.Length - pos - 12))
            {
                break;
            }

            ReadOnlySpan<byte> type = png.Slice(pos + 4, 4);
            int nextPos = pos + 12 + (int)len;
            if (type[0] == (byte)'I' && type[1] == (byte)'H' && type[2] == (byte)'D' && type[3] == (byte)'R')
            {
                insertAfterIhdr = nextPos;
            }
            else if (type[0] == (byte)'p' && type[1] == (byte)'H' && type[2] == (byte)'Y' && type[3] == (byte)'s' && len == 9)
            {
                byte[] copy = png.ToArray();
                physChunk.CopyTo(copy.AsSpan(pos, 21));
                return copy;
            }
            else if (type[0] == (byte)'I' && type[1] == (byte)'D' && type[2] == (byte)'A' && type[3] == (byte)'T')
            {
                break;
            }

            pos = nextPos;
        }

        if (insertAfterIhdr < 8 || insertAfterIhdr > png.Length)
        {
            return png.ToArray();
        }

        var result = new byte[png.Length + 21];
        png[..insertAfterIhdr].CopyTo(result);
        physChunk.CopyTo(result.AsSpan(insertAfterIhdr, 21));
        png[insertAfterIhdr..].CopyTo(result.AsSpan(insertAfterIhdr + 21));
        return result;
    }

    private static byte[] EmbedJpegResolution(ReadOnlySpan<byte> jpeg, float dpiX, float dpiY)
    {
        if (!IsJpeg(jpeg))
        {
            return jpeg.ToArray();
        }

        ushort xDensity = (ushort)Math.Clamp((int)MathF.Round(dpiX), 1, ushort.MaxValue);
        ushort yDensity = (ushort)Math.Clamp((int)MathF.Round(dpiY), 1, ushort.MaxValue);

        // If JFIF APP0 already sits right after SOI, update density in-place.
        if (jpeg.Length >= 20
            && jpeg[2] == 0xFF
            && jpeg[3] == 0xE0
            && BinaryPrimitives.ReadUInt16BigEndian(jpeg.Slice(4, 2)) >= 16
            && jpeg[6] == (byte)'J'
            && jpeg[7] == (byte)'F'
            && jpeg[8] == (byte)'I'
            && jpeg[9] == (byte)'F'
            && jpeg[10] == 0)
        {
            byte[] copy = jpeg.ToArray();
            copy[13] = 1; // dots per inch
            BinaryPrimitives.WriteUInt16BigEndian(copy.AsSpan(14, 2), xDensity);
            BinaryPrimitives.WriteUInt16BigEndian(copy.AsSpan(16, 2), yDensity);
            return copy;
        }

        // Otherwise insert a standard 18-byte JFIF APP0 header immediately after SOI (FF D8).
        Span<byte> jfif = stackalloc byte[18];
        jfif[0] = 0xFF;
        jfif[1] = 0xE0;
        BinaryPrimitives.WriteUInt16BigEndian(jfif.Slice(2, 2), 16);
        jfif[4] = (byte)'J';
        jfif[5] = (byte)'F';
        jfif[6] = (byte)'I';
        jfif[7] = (byte)'F';
        jfif[8] = 0;
        jfif[9] = 1;
        jfif[10] = 1;
        jfif[11] = 1; // dots per inch
        BinaryPrimitives.WriteUInt16BigEndian(jfif.Slice(12, 2), xDensity);
        BinaryPrimitives.WriteUInt16BigEndian(jfif.Slice(14, 2), yDensity);
        jfif[16] = 0;
        jfif[17] = 0;

        var result = new byte[jpeg.Length + 18];
        result[0] = 0xFF;
        result[1] = 0xD8;
        jfif.CopyTo(result.AsSpan(2, 18));
        jpeg[2..].CopyTo(result.AsSpan(20));
        return result;
    }

    private static byte[] EmbedBmpResolution(ReadOnlySpan<byte> bmp, float dpiX, float dpiY)
    {
        byte[] copy = bmp.ToArray();
        if (!IsBmp(copy))
        {
            return copy;
        }

        uint dibHeaderSize = BinaryPrimitives.ReadUInt32LittleEndian(copy.AsSpan(14, 4));
        if (dibHeaderSize >= 40)
        {
            int xPpm = Math.Max(1, (int)MathF.Round(dpiX / MetersPerInch));
            int yPpm = Math.Max(1, (int)MathF.Round(dpiY / MetersPerInch));
            BinaryPrimitives.WriteInt32LittleEndian(copy.AsSpan(38, 4), xPpm);
            BinaryPrimitives.WriteInt32LittleEndian(copy.AsSpan(42, 4), yPpm);
        }

        return copy;
    }

    private static uint ComputeCrc32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFF_FFFFu;
        for (int i = 0; i < data.Length; i++)
        {
            crc ^= data[i];
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1u) != 0u ? (crc >> 1) ^ 0xEDB8_8320u : crc >> 1;
            }
        }

        return ~crc;
    }

    private static ushort ReadUInt16(ReadOnlySpan<byte> data, int offset, bool littleEndian)
        => littleEndian
            ? BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(offset, 2))
            : BinaryPrimitives.ReadUInt16BigEndian(data.Slice(offset, 2));

    private static uint ReadUInt32(ReadOnlySpan<byte> data, int offset, bool littleEndian)
        => littleEndian
            ? BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset, 4))
            : BinaryPrimitives.ReadUInt32BigEndian(data.Slice(offset, 4));
}
