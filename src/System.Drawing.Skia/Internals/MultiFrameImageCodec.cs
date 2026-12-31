using System.Buffers.Binary;
using System.Drawing.Imaging;
using System.IO.Compression;
using SkiaSharp;

namespace System.Drawing.Internals;

internal static class MultiFrameImageCodec
{
    private const int DefaultAnimationDelayMs = 100;
    private const int MinAnimationDelayMs = 10;

    private const ushort TiffTagImageWidth = 256;
    private const ushort TiffTagImageLength = 257;
    private const ushort TiffTagBitsPerSample = 258;
    private const ushort TiffTagCompression = 259;
    private const ushort TiffTagPhotometric = 262;
    private const ushort TiffTagStripOffsets = 273;
    private const ushort TiffTagSamplesPerPixel = 277;
    private const ushort TiffTagRowsPerStrip = 278;
    private const ushort TiffTagStripByteCounts = 279;
    private const ushort TiffTagXResolution = 282;
    private const ushort TiffTagYResolution = 283;
    private const ushort TiffTagPlanarConfig = 284;
    private const ushort TiffTagResolutionUnit = 296;
    private const ushort TiffTagExtraSamples = 338;

    private const ushort TiffTypeShort = 3;
    private const ushort TiffTypeLong = 4;
    private const ushort TiffTypeRational = 5;

    private const ushort TiffCompressionNone = 1;
    private const ushort TiffCompressionDeflateAdobe = 8;
    private const ushort TiffCompressionDeflateLegacy = 32946;
    private const ushort TiffCompressionPackBits = 32773;

    public static DecodedImageResult? DecodeFromFile(string filename)
    {
        if (!File.Exists(filename))
        {
            return null;
        }

        byte[] bytes = File.ReadAllBytes(filename);
        return DecodeFromBytes(bytes);
    }

    public static DecodedImageResult? DecodeFromStream(Stream stream)
    {
        byte[] bytes;
        if (stream is MemoryStream ms && ms.Position == 0 && ms.TryGetBuffer(out ArraySegment<byte> seg) && seg.Offset == 0 && seg.Count == ms.Length)
        {
            bytes = seg.ToArray();
        }
        else
        {
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            bytes = copy.ToArray();
        }

        return DecodeFromBytes(bytes);
    }

    public static DecodedImageResult? DecodeFromBytes(byte[] bytes)
    {
        if (bytes.Length < 4)
        {
            return null;
        }

        bool hasEmbeddedDpi = ImageResolutionMetadata.TryReadResolution(bytes, out float embeddedDpiX, out float embeddedDpiY);
        float? resolvedDpiX = hasEmbeddedDpi ? embeddedDpiX : null;
        float? resolvedDpiY = hasEmbeddedDpi ? embeddedDpiY : null;

        if (IsTiffHeader(bytes) && TryDecodeTiffPages(bytes, out List<SKBitmap>? tiffPages) && tiffPages is { Count: > 0 })
        {
            return new DecodedImageResult
            {
                PrimaryBitmap = tiffPages[0],
                Frames = tiffPages.Count > 1 ? [.. tiffPages] : null,
                FrameDimensionGuid = FrameDimension.Page.Guid,
                RawFormat = ImageFormat.Tiff,
                DpiX = resolvedDpiX,
                DpiY = resolvedDpiY,
            };
        }

        using var skData = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(skData);
        if (codec is null)
        {
            return null;
        }

        ImageFormat rawFormat = MapEncodedFormat(codec.EncodedFormat);
        Guid dimensionGuid = rawFormat.Equals(ImageFormat.Tiff)
            ? FrameDimension.Page.Guid
            : FrameDimension.Time.Guid;

        int frameCount = codec.FrameCount;
        if (frameCount <= 1)
        {
            return DecodeSingleFrame(codec, bytes, dimensionGuid, rawFormat, resolvedDpiX, resolvedDpiY);
        }

        return DecodeMultiFrame(codec, dimensionGuid, rawFormat, resolvedDpiX, resolvedDpiY);
    }

    private static DecodedImageResult? DecodeSingleFrame(
        SKCodec codec,
        byte[] bytes,
        Guid dimensionGuid,
        ImageFormat rawFormat,
        float? dpiX,
        float? dpiY)
    {
        var singleInfo = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        var singleBmp = new SKBitmap(singleInfo);
        SKCodecResult res = codec.GetPixels(singleInfo, singleBmp.GetPixels());
        if (res is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
        {
            singleBmp.Dispose();
            SKBitmap? decoded = SKBitmap.Decode(bytes);
            if (decoded is null)
            {
                return null;
            }

            singleBmp = decoded;
        }

        return new DecodedImageResult
        {
            PrimaryBitmap = singleBmp,
            FrameDimensionGuid = dimensionGuid,
            RawFormat = rawFormat,
            DpiX = dpiX,
            DpiY = dpiY,
        };
    }

    private static DecodedImageResult DecodeMultiFrame(
        SKCodec codec,
        Guid dimensionGuid,
        ImageFormat rawFormat,
        float? dpiX,
        float? dpiY)
    {
        int frameCount = codec.FrameCount;
        SKCodecFrameInfo[] frameInfos = codec.FrameInfo;
        var frames = new SKBitmap[frameCount];
        var durations = new int[frameCount];
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);

        for (int i = 0; i < frameCount; i++)
        {
            int requiredFrame = i < frameInfos.Length ? frameInfos[i].RequiredFrame : -1;
            frames[i] = DecodeAnimationFrame(codec, info, frames, i, requiredFrame);
            int rawDuration = i < frameInfos.Length ? frameInfos[i].Duration : DefaultAnimationDelayMs;
            durations[i] = rawDuration <= MinAnimationDelayMs ? DefaultAnimationDelayMs : rawDuration;
        }

        int rep = codec.RepetitionCount;
        short loopCount = rep < 0 ? (short)0 : (short)Math.Clamp(rep + 1, 0, short.MaxValue);

        return new DecodedImageResult
        {
            PrimaryBitmap = frames[0],
            Frames = frames,
            FrameDurationsMs = durations,
            FrameDimensionGuid = dimensionGuid,
            RawFormat = rawFormat,
            LoopCount = loopCount,
            DpiX = dpiX,
            DpiY = dpiY,
        };
    }

    private static SKBitmap DecodeAnimationFrame(
        SKCodec codec,
        SKImageInfo info,
        SKBitmap[] frames,
        int frameIndex,
        int requiredFrame)
    {
        var frameBmp = new SKBitmap(info);
        SKCodecOptions options;
        if (requiredFrame >= 0 && requiredFrame < frameIndex)
        {
            using (var canvas = new SKCanvas(frameBmp))
            {
                canvas.Clear(SKColors.Transparent);
                canvas.DrawBitmap(frames[requiredFrame], 0, 0);
            }

            options = new SKCodecOptions(frameIndex, requiredFrame);
        }
        else
        {
            frameBmp.Erase(SKColors.Transparent);
            options = new SKCodecOptions(frameIndex);
        }

        SKCodecResult result = codec.GetPixels(info, frameBmp.GetPixels(), options);
        if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput) && frameIndex > 0)
        {
            using var canvas = new SKCanvas(frameBmp);
            canvas.Clear(SKColors.Transparent);
            canvas.DrawBitmap(frames[frameIndex - 1], 0, 0);
        }

        return frameBmp;
    }

    public static void WriteTiff(Stream stream, IReadOnlyList<SKBitmap> pages, bool compress, float dpiX, float dpiY)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (pages.Count == 0)
        {
            return;
        }

        using var buffer = new MemoryStream();
        using var bw = new BinaryWriter(buffer);

        // Little-endian TIFF header ("II", 42, offset to first IFD = 8)
        bw.Write((byte)'I');
        bw.Write((byte)'I');
        bw.Write((ushort)42);
        bw.Write(8u);

        uint xResNum = (uint)Math.Clamp((int)MathF.Round((dpiX > 0f ? dpiX : 96f) * 100f), 100, 1_000_000);
        uint yResNum = (uint)Math.Clamp((int)MathF.Round((dpiY > 0f ? dpiY : 96f) * 100f), 100, 1_000_000);

        for (int p = 0; p < pages.Count; p++)
        {
            SKBitmap bmp = pages[p];
            int width = Math.Max(1, bmp.Width);
            int height = Math.Max(1, bmp.Height);

            byte[] rawRgba = ExtractUnpremulRgba(bmp);
            byte[] stripData;
            ushort compressionTag;
            if (compress)
            {
                using var compStream = new MemoryStream();
                using (var zlib = new ZLibStream(compStream, CompressionLevel.Fastest, leaveOpen: true))
                {
                    zlib.Write(rawRgba, 0, rawRgba.Length);
                }

                stripData = compStream.ToArray();
                compressionTag = TiffCompressionDeflateAdobe;
            }
            else
            {
                stripData = rawRgba;
                compressionTag = TiffCompressionNone;
            }

            const ushort EntryCount = 14;
            uint ifdStart = (uint)buffer.Position;
            uint afterIfdOffset = ifdStart + 2u + (EntryCount * 12u) + 4u;
            uint bitsPerSampleOffset = afterIfdOffset; // 4 * ushort = 8 bytes
            uint xResOffset = bitsPerSampleOffset + 8u; // 2 * uint = 8 bytes
            uint yResOffset = xResOffset + 8u; // 2 * uint = 8 bytes
            uint stripDataOffset = yResOffset + 8u;
            uint nextIfdOffset = stripDataOffset + (uint)stripData.Length;
            if ((nextIfdOffset & 1u) != 0u)
            {
                nextIfdOffset++;
            }

            bw.Write(EntryCount);
            WriteIfdLong(bw, TiffTagImageWidth, 1, (uint)width);
            WriteIfdLong(bw, TiffTagImageLength, 1, (uint)height);
            WriteIfdOffset(bw, TiffTagBitsPerSample, TiffTypeShort, 4, bitsPerSampleOffset);
            WriteIfdShort(bw, TiffTagCompression, 1, compressionTag);
            WriteIfdShort(bw, TiffTagPhotometric, 1, 2); // RGB
            WriteIfdLong(bw, TiffTagStripOffsets, 1, stripDataOffset);
            WriteIfdShort(bw, TiffTagSamplesPerPixel, 1, 4);
            WriteIfdLong(bw, TiffTagRowsPerStrip, 1, (uint)height);
            WriteIfdLong(bw, TiffTagStripByteCounts, 1, (uint)stripData.Length);
            WriteIfdOffset(bw, TiffTagXResolution, TiffTypeRational, 1, xResOffset);
            WriteIfdOffset(bw, TiffTagYResolution, TiffTypeRational, 1, yResOffset);
            WriteIfdShort(bw, TiffTagPlanarConfig, 1, 1);
            WriteIfdShort(bw, TiffTagResolutionUnit, 1, 2); // Inch
            WriteIfdShort(bw, TiffTagExtraSamples, 1, 2); // Unassociated alpha

            bw.Write(p + 1 < pages.Count ? nextIfdOffset : 0u);

            // BitsPerSample (8, 8, 8, 8)
            bw.Write((ushort)8);
            bw.Write((ushort)8);
            bw.Write((ushort)8);
            bw.Write((ushort)8);

            // XResolution & YResolution rationals
            bw.Write(xResNum);
            bw.Write(100u);
            bw.Write(yResNum);
            bw.Write(100u);

            // Strip payload + word alignment padding
            bw.Write(stripData);
            if ((stripData.Length & 1) != 0)
            {
                bw.Write((byte)0);
            }
        }

        bw.Flush();
        buffer.Position = 0;
        buffer.CopyTo(stream);
    }

    public static void WriteBmp(Stream stream, SKBitmap bitmap, float dpiX, float dpiY)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(bitmap);

        int width = Math.Max(1, bitmap.Width);
        int height = Math.Max(1, bitmap.Height);
        int rowBytes = width * 4;
        int pixelBytes = rowBytes * height;
        int fileSize = 54 + pixelBytes;
        int xPpm = Math.Max(1, (int)MathF.Round((dpiX > 0f ? dpiX : 96f) / 0.0254f));
        int yPpm = Math.Max(1, (int)MathF.Round((dpiY > 0f ? dpiY : 96f) / 0.0254f));

        Span<byte> header = stackalloc byte[54];
        header.Clear();
        header[0] = (byte)'B';
        header[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(2, 4), fileSize);
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(10, 4), 54);
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(14, 4), 40);
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(18, 4), width);
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(22, 4), height);
        BinaryPrimitives.WriteUInt16LittleEndian(header.Slice(26, 2), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(header.Slice(28, 2), 32);
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(34, 4), pixelBytes);
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(38, 4), xPpm);
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(42, 4), yPpm);
        stream.Write(header);

        SKColor[] pixels = bitmap.Pixels;
        var rowBuffer = new byte[rowBytes];
        for (int y = height - 1; y >= 0; y--)
        {
            int rowStart = y * width;
            int dst = 0;
            for (int x = 0; x < width; x++)
            {
                SKColor c = pixels[rowStart + x];
                rowBuffer[dst++] = c.Blue;
                rowBuffer[dst++] = c.Green;
                rowBuffer[dst++] = c.Red;
                rowBuffer[dst++] = c.Alpha;
            }

            stream.Write(rowBuffer, 0, rowBytes);
        }
    }

    private static void WriteIfdShort(BinaryWriter bw, ushort tag, uint count, ushort value)
    {
        bw.Write(tag);
        bw.Write(TiffTypeShort);
        bw.Write(count);
        bw.Write(value);
        bw.Write((ushort)0);
    }

    private static void WriteIfdLong(BinaryWriter bw, ushort tag, uint count, uint value)
    {
        bw.Write(tag);
        bw.Write(TiffTypeLong);
        bw.Write(count);
        bw.Write(value);
    }

    private static void WriteIfdOffset(BinaryWriter bw, ushort tag, ushort type, uint count, uint offset)
    {
        bw.Write(tag);
        bw.Write(type);
        bw.Write(count);
        bw.Write(offset);
    }

    private static byte[] ExtractUnpremulRgba(SKBitmap bmp)
    {
        int w = bmp.Width;
        int h = bmp.Height;
        int count = w * h;
        byte[] outBytes = new byte[count * 4];
        SKColor[] pixels = bmp.Pixels;

        ParallelScanlineHelper.ForRangeChunks(count, (start, end) =>
        {
            int dst = start * 4;
            for (int i = start; i < end; i++)
            {
                SKColor c = pixels[i];
                outBytes[dst++] = c.Red;
                outBytes[dst++] = c.Green;
                outBytes[dst++] = c.Blue;
                outBytes[dst++] = c.Alpha;
            }
        });

        return outBytes;
    }

    private static bool IsTiffHeader(ReadOnlySpan<byte> data)
        => data.Length >= 8
            && ((data[0] == (byte)'I' && data[1] == (byte)'I' && data[2] == 42 && data[3] == 0)
                || (data[0] == (byte)'M' && data[1] == (byte)'M' && data[2] == 0 && data[3] == 42));

    private readonly struct TiffPageDescriptor
    {
        public required int Width { get; init; }
        public required int Height { get; init; }
        public required int SamplesPerPixel { get; init; }
        public required ushort Photometric { get; init; }
        public required ushort Compression { get; init; }
        public required int RowsPerStrip { get; init; }
        public required uint[] StripOffsets { get; init; }
        public required uint[] StripByteCounts { get; init; }
    }

    private struct TiffIfdState
    {
        public int Width;
        public int Height;
        public ushort Compression;
        public ushort Photometric;
        public ushort SamplesPerPixel;
        public ushort BitsPerSample;
        public int RowsPerStrip;
        public uint[]? StripOffsets;
        public uint[]? StripByteCounts;
    }

    private static bool TryDecodeTiffPages(ReadOnlySpan<byte> data, out List<SKBitmap>? pages)
    {
        pages = null;
        bool littleEndian = data[0] == (byte)'I';
        uint ifdOffset = ReadUInt32(data, 4, littleEndian);
        var decodedPages = new List<SKBitmap>();
        var visited = new HashSet<uint>();

        while (ifdOffset != 0 && ifdOffset + 2 <= (uint)data.Length && visited.Add(ifdOffset))
        {
            int pos = (int)ifdOffset;
            ushort entryCount = ReadUInt16(data, pos, littleEndian);
            pos += 2;
            if (pos + (entryCount * 12) + 4 > data.Length
                || !TryParseTiffIfd(data, pos, entryCount, littleEndian, out TiffPageDescriptor page))
            {
                DisposeAll(decodedPages);
                return false;
            }

            SKBitmap? pageBmp = DecodeTiffPageStrips(data, in page);
            if (pageBmp is null)
            {
                DisposeAll(decodedPages);
                return false;
            }

            decodedPages.Add(pageBmp);
            ifdOffset = ReadUInt32(data, pos + (entryCount * 12), littleEndian);
        }

        if (decodedPages.Count == 0)
        {
            return false;
        }

        pages = decodedPages;
        return true;
    }

    private static bool TryParseTiffIfd(
        ReadOnlySpan<byte> data,
        int pos,
        ushort entryCount,
        bool littleEndian,
        out TiffPageDescriptor page)
    {
        var state = new TiffIfdState
        {
            Compression = TiffCompressionNone,
            Photometric = 2,
            BitsPerSample = 8,
        };

        for (int e = 0; e < entryCount; e++)
        {
            ApplyTiffTag(data, pos + (e * 12), littleEndian, ref state);
        }

        if (state.SamplesPerPixel == 0)
        {
            state.SamplesPerPixel = state.Photometric <= 1 ? (ushort)1 : (ushort)3;
        }

        if (state.RowsPerStrip <= 0 || state.RowsPerStrip > state.Height)
        {
            state.RowsPerStrip = state.Height;
        }

        if (!IsValidTiffPage(in state))
        {
            page = default;
            return false;
        }

        page = new TiffPageDescriptor
        {
            Width = state.Width,
            Height = state.Height,
            SamplesPerPixel = state.SamplesPerPixel,
            Photometric = state.Photometric,
            Compression = state.Compression,
            RowsPerStrip = state.RowsPerStrip,
            StripOffsets = state.StripOffsets!,
            StripByteCounts = state.StripByteCounts!,
        };
        return true;
    }

    private static void ApplyTiffTag(ReadOnlySpan<byte> data, int entryPos, bool littleEndian, ref TiffIfdState state)
    {
        ushort tag = ReadUInt16(data, entryPos, littleEndian);
        ushort type = ReadUInt16(data, entryPos + 2, littleEndian);
        uint count = ReadUInt32(data, entryPos + 4, littleEndian);
        int valPos = entryPos + 8;

        switch (tag)
        {
            case TiffTagImageWidth:
                {
                    state.Width = (int)ReadScalarTagValue(data, type, valPos, littleEndian);
                    break;
                }

            case TiffTagImageLength:
                {
                    state.Height = (int)ReadScalarTagValue(data, type, valPos, littleEndian);
                    break;
                }

            case TiffTagBitsPerSample:
                {
                    uint[]? bps = ReadUIntArrayTag(data, type, count, valPos, littleEndian);
                    if (bps is { Length: > 0 })
                    {
                        state.BitsPerSample = (ushort)bps[0];
                    }

                    break;
                }

            case TiffTagCompression:
                {
                    state.Compression = (ushort)ReadScalarTagValue(data, type, valPos, littleEndian);
                    break;
                }

            case TiffTagPhotometric:
                {
                    state.Photometric = (ushort)ReadScalarTagValue(data, type, valPos, littleEndian);
                    break;
                }

            case TiffTagSamplesPerPixel:
                {
                    state.SamplesPerPixel = (ushort)ReadScalarTagValue(data, type, valPos, littleEndian);
                    break;
                }

            case TiffTagRowsPerStrip:
                {
                    state.RowsPerStrip = (int)ReadScalarTagValue(data, type, valPos, littleEndian);
                    break;
                }

            case TiffTagStripOffsets:
                {
                    state.StripOffsets = ReadUIntArrayTag(data, type, count, valPos, littleEndian);
                    break;
                }

            case TiffTagStripByteCounts:
                {
                    state.StripByteCounts = ReadUIntArrayTag(data, type, count, valPos, littleEndian);
                    break;
                }
        }
    }

    private static bool IsValidTiffPage(in TiffIfdState state)
        => state.Width > 0
            && state.Height > 0
            && state.BitsPerSample == 8
            && state.SamplesPerPixel is 1 or 3 or 4
            && state.Photometric is 0 or 1 or 2
            && state.Compression is TiffCompressionNone or TiffCompressionDeflateAdobe or TiffCompressionDeflateLegacy or TiffCompressionPackBits
            && state.StripOffsets is not null
            && state.StripByteCounts is not null
            && state.StripOffsets.Length == state.StripByteCounts.Length;

    private static SKBitmap? DecodeTiffPageStrips(ReadOnlySpan<byte> data, in TiffPageDescriptor page)
    {
        var bmp = new SKBitmap(new SKImageInfo(page.Width, page.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        var colors = new SKColor[page.Width * page.Height];
        int currentRow = 0;

        for (int s = 0; s < page.StripOffsets.Length && currentRow < page.Height; s++)
        {
            int offset = (int)page.StripOffsets[s];
            int byteCount = (int)page.StripByteCounts[s];
            if (offset < 0 || byteCount < 0 || offset + byteCount > data.Length)
            {
                bmp.Dispose();
                return null;
            }

            int stripRows = Math.Min(page.RowsPerStrip, page.Height - currentRow);
            int expectedBytes = stripRows * page.Width * page.SamplesPerPixel;
            if (!TryDecodeTiffStrip(data.Slice(offset, byteCount), page.Compression, expectedBytes, out byte[] decodedStrip))
            {
                bmp.Dispose();
                return null;
            }

            CopyStripRowsToColors(decodedStrip, colors, currentRow, stripRows, in page);
            currentRow += stripRows;
        }

        bmp.Pixels = colors;
        return bmp;
    }

    private static bool TryDecodeTiffStrip(ReadOnlySpan<byte> rawSlice, ushort compression, int expectedBytes, out byte[] decodedStrip)
    {
        switch (compression)
        {
            case TiffCompressionNone:
                {
                    if (rawSlice.Length < expectedBytes)
                    {
                        decodedStrip = [];
                        return false;
                    }

                    decodedStrip = rawSlice[..expectedBytes].ToArray();
                    return true;
                }

            case TiffCompressionDeflateAdobe:
            case TiffCompressionDeflateLegacy:
                {
                    decodedStrip = DecompressZlibOrDeflate(rawSlice, expectedBytes);
                    return decodedStrip.Length >= expectedBytes;
                }

            case TiffCompressionPackBits:
                {
                    decodedStrip = DecompressPackBits(rawSlice, expectedBytes);
                    return decodedStrip.Length >= expectedBytes;
                }

            default:
                {
                    decodedStrip = [];
                    return false;
                }
        }
    }

    private static void CopyStripRowsToColors(
        byte[] decodedStrip,
        SKColor[] colors,
        int currentRow,
        int stripRows,
        in TiffPageDescriptor page)
    {
        int srcIdx = 0;
        for (int r = 0; r < stripRows; r++)
        {
            int dstRowBase = (currentRow + r) * page.Width;
            for (int x = 0; x < page.Width; x++)
            {
                colors[dstRowBase + x] = ReadStripPixel(decodedStrip, ref srcIdx, page.SamplesPerPixel, page.Photometric);
            }
        }
    }

    private static SKColor ReadStripPixel(byte[] decodedStrip, ref int srcIdx, int samplesPerPixel, ushort photometric)
    {
        if (samplesPerPixel == 4)
        {
            var color = new SKColor(
                decodedStrip[srcIdx],
                decodedStrip[srcIdx + 1],
                decodedStrip[srcIdx + 2],
                decodedStrip[srcIdx + 3]);
            srcIdx += 4;
            return color;
        }

        if (samplesPerPixel == 3)
        {
            var color = new SKColor(
                decodedStrip[srcIdx],
                decodedStrip[srcIdx + 1],
                decodedStrip[srcIdx + 2],
                255);
            srcIdx += 3;
            return color;
        }

        byte v = decodedStrip[srcIdx++];
        if (photometric == 0)
        {
            v = (byte)(255 - v);
        }

        return new SKColor(v, v, v, 255);
    }

    private static byte[] DecompressZlibOrDeflate(ReadOnlySpan<byte> compressed, int expectedBytes)
    {
        byte[] input = compressed.ToArray();
        try
        {
            using var ms = new MemoryStream(input);
            using var zlib = new ZLibStream(ms, CompressionMode.Decompress);
            using var outMs = new MemoryStream(expectedBytes);
            zlib.CopyTo(outMs);
            return outMs.ToArray();
        }
        catch
        {
            try
            {
                using var ms = new MemoryStream(input);
                using var deflate = new DeflateStream(ms, CompressionMode.Decompress);
                using var outMs = new MemoryStream(expectedBytes);
                deflate.CopyTo(outMs);
                return outMs.ToArray();
            }
            catch
            {
                return [];
            }
        }
    }

    private static byte[] DecompressPackBits(ReadOnlySpan<byte> src, int expectedBytes)
    {
        var output = new List<byte>(expectedBytes);
        int i = 0;
        while (i < src.Length && output.Count < expectedBytes)
        {
            sbyte header = (sbyte)src[i++];
            if (header >= 0)
            {
                AppendLiteralRun(src, ref i, header + 1, output);
            }
            else if (header != -128 && i < src.Length)
            {
                AppendRepeatedRun(src[i++], 1 - header, output);
            }
        }

        return [.. output];
    }

    private static void AppendLiteralRun(ReadOnlySpan<byte> src, ref int index, int count, List<byte> output)
    {
        for (int k = 0; k < count && index < src.Length; k++)
        {
            output.Add(src[index++]);
        }
    }

    private static void AppendRepeatedRun(byte value, int count, List<byte> output)
    {
        for (int k = 0; k < count; k++)
        {
            output.Add(value);
        }
    }

    private static uint ReadScalarTagValue(ReadOnlySpan<byte> data, ushort type, int valPos, bool littleEndian)
        => type switch
        {
            1 => data[valPos],
            TiffTypeShort => ReadUInt16(data, valPos, littleEndian),
            TiffTypeLong => ReadUInt32(data, valPos, littleEndian),
            _ => ReadUInt32(data, valPos, littleEndian),
        };

    private static uint[]? ReadUIntArrayTag(ReadOnlySpan<byte> data, ushort type, uint count, int valPos, bool littleEndian)
    {
        if (count == 0 || count > 1_000_000)
        {
            return null;
        }

        int elemSize = type == TiffTypeShort ? 2 : 4;
        long totalBytes = (long)count * elemSize;
        int srcPos = totalBytes <= 4 ? valPos : (int)ReadUInt32(data, valPos, littleEndian);
        if (srcPos < 0 || srcPos + totalBytes > data.Length)
        {
            return null;
        }

        var values = new uint[count];
        for (int i = 0; i < count; i++)
        {
            values[i] = type == TiffTypeShort
                ? ReadUInt16(data, srcPos + (i * 2), littleEndian)
                : ReadUInt32(data, srcPos + (i * 4), littleEndian);
        }

        return values;
    }

    private static ushort ReadUInt16(ReadOnlySpan<byte> data, int offset, bool littleEndian)
        => littleEndian
            ? BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(offset, 2))
            : BinaryPrimitives.ReadUInt16BigEndian(data.Slice(offset, 2));

    private static uint ReadUInt32(ReadOnlySpan<byte> data, int offset, bool littleEndian)
        => littleEndian
            ? BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset, 4))
            : BinaryPrimitives.ReadUInt32BigEndian(data.Slice(offset, 4));

    private static void DisposeAll(List<SKBitmap> bitmaps)
    {
        foreach (SKBitmap bmp in bitmaps)
        {
            bmp.Dispose();
        }

        bitmaps.Clear();
    }

    private static ImageFormat MapEncodedFormat(SKEncodedImageFormat format) => format switch
    {
        SKEncodedImageFormat.Bmp => ImageFormat.Bmp,
        SKEncodedImageFormat.Gif => ImageFormat.Gif,
        SKEncodedImageFormat.Ico => ImageFormat.Icon,
        SKEncodedImageFormat.Jpeg => ImageFormat.Jpeg,
        SKEncodedImageFormat.Png => ImageFormat.Png,
        SKEncodedImageFormat.Webp => ImageFormat.Webp,
        _ => ImageFormat.Png,
    };
}
