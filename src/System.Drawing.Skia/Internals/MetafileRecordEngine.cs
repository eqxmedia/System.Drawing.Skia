using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Drawing.Imaging;
#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
using System.Runtime.InteropServices;
#endif
using System.Text;
using SkiaSharp;

namespace System.Drawing.Internals;

internal static class MetafileRecordEngine
{
    private const uint EmfSignature = 0x464D4520u; // " EMF"
    private const uint WmfPlaceableKey = 0x9AC6CDD7u;
    private const int EmfHeaderBaseSize = 88;
    private const uint BiRgb = 0u;
    private const uint Srccopy = 0x00CC0020u;

    private static readonly ConcurrentDictionary<nint, byte[]> s_syntheticEnhMetafiles = new();
    private static long s_nextMetafileHandle = 0x5000_0000L;

    public static bool IsMetafileFile(string filename)
    {
        if (!File.Exists(filename))
        {
            return false;
        }

        Span<byte> header = stackalloc byte[48];
        using FileStream fs = File.OpenRead(filename);
        int read = fs.Read(header);
        return IsMetafileBytes(header[..read]);
    }

    public static bool IsMetafileBytes(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 44)
        {
            uint recType = BinaryPrimitives.ReadUInt32LittleEndian(bytes[..4]);
            uint sig = BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(40, 4));
            if (recType == (uint)EmfPlusRecordType.EmfHeader && sig == EmfSignature)
            {
                return true;
            }
        }

        if (bytes.Length >= 22 && BinaryPrimitives.ReadUInt32LittleEndian(bytes[..4]) == WmfPlaceableKey)
        {
            return true;
        }

        if (bytes.Length >= 18)
        {
            ushort mtType = BinaryPrimitives.ReadUInt16LittleEndian(bytes[..2]);
            ushort mtHeaderSize = BinaryPrimitives.ReadUInt16LittleEndian(bytes.Slice(2, 2));
            ushort mtVersion = BinaryPrimitives.ReadUInt16LittleEndian(bytes.Slice(4, 2));
            if (mtType is 1 or 2 && mtHeaderSize == 9 && mtVersion is 0x0100 or 0x0300)
            {
                return true;
            }
        }

        return false;
    }

    public static MetafileHeader ParseHeaderOnly(ReadOnlySpan<byte> bytes)
    {
        if (TryParseEmfHeader(bytes, out MetafileHeader? emfHeader, out _))
        {
            return emfHeader!;
        }

        if (TryParseWmfHeader(bytes, null, out MetafileHeader? wmfHeader, out _))
        {
            return wmfHeader!;
        }

        return new MetafileHeader(MetafileType.EmfPlusDual, new Rectangle(0, 0, 1, 1));
    }

    public static ParsedMetafileData LoadFromBytes(byte[] bytes, WmfPlaceableFileHeader? externalPlaceable = null)
    {
        if (TryParseEmfHeader(bytes, out MetafileHeader? emfHeader, out _))
        {
            List<MetafileRecordEntry> records = ParseEmfRecords(bytes);
            return ReplayRecordsToData(emfHeader!, records);
        }

        if (TryParseWmfHeader(bytes, externalPlaceable, out MetafileHeader? wmfHeader, out int wmfRecordStart))
        {
            List<MetafileRecordEntry> records = ParseWmfRecords(bytes.AsSpan(wmfRecordStart));
            return ReplayRecordsToData(wmfHeader!, records);
        }

        // If a raster image stream was passed to Metafile, wrap it cleanly into a 1-image EMF record set.
        using (var skData = SKData.CreateCopy(bytes))
        using (var codec = SKCodec.Create(skData))
        {
            if (codec is not null)
            {
                using SKBitmap? decoded = SKBitmap.Decode(codec);
                if (decoded is not null)
                {
                    using var emfStream = new MemoryStream();
                    WriteBitmapAsEmf(emfStream, decoded, SkiaExtensions.DefaultDpi, SkiaExtensions.DefaultDpi, null, null);
                    return LoadFromBytes(emfStream.ToArray());
                }
            }
        }

        var emptyBounds = new Rectangle(0, 0, 1, 1);
        return new ParsedMetafileData
        {
            Header = new MetafileHeader(MetafileType.EmfPlusDual, emptyBounds),
            Bitmap = new SKBitmap(1, 1, SKColorType.Bgra8888, SKAlphaType.Premul),
            Records = [],
        };
    }

    public static byte[]? TryReadEnhMetafileBytes(nint henhmetafile)
    {
        if (henhmetafile == 0)
        {
            return null;
        }

        if (s_syntheticEnhMetafiles.TryGetValue(henhmetafile, out byte[]? managed))
        {
            return managed;
        }

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows())
        {
            uint size = GetEnhMetaFileBits(henhmetafile, 0, IntPtr.Zero);
            if (size > 0)
            {
                var buffer = new byte[size];
                GCHandle handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
                try
                {
                    if (GetEnhMetaFileBits(henhmetafile, size, handle.AddrOfPinnedObject()) == size)
                    {
                        return buffer;
                    }
                }
                finally
                {
                    handle.Free();
                }
            }
        }
#endif

        return null;
    }

    public static byte[]? TryReadWmfHandleBytes(nint hmetafile)
    {
        if (hmetafile == 0)
        {
            return null;
        }

        if (s_syntheticEnhMetafiles.TryGetValue(hmetafile, out byte[]? managed))
        {
            return managed;
        }

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows())
        {
            uint size = GetMetaFileBitsEx(hmetafile, 0, IntPtr.Zero);
            if (size > 0)
            {
                var buffer = new byte[size];
                GCHandle handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
                try
                {
                    if (GetMetaFileBitsEx(hmetafile, size, handle.AddrOfPinnedObject()) == size)
                    {
                        return buffer;
                    }
                }
                finally
                {
                    handle.Free();
                }
            }
        }
#endif

        return null;
    }

    public static nint RegisterEnhMetafileBytes(byte[] emfBytes)
    {
#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows() && emfBytes.Length >= EmfHeaderBaseSize)
        {
            GCHandle handle = GCHandle.Alloc(emfBytes, GCHandleType.Pinned);
            try
            {
                nint hEmf = SetEnhMetaFileBits((uint)emfBytes.Length, handle.AddrOfPinnedObject());
                if (hEmf != 0)
                {
                    return hEmf;
                }
            }
            finally
            {
                handle.Free();
            }
        }
#endif

        nint synthetic = (nint)Interlocked.Increment(ref s_nextMetafileHandle);
        s_syntheticEnhMetafiles[synthetic] = (byte[])emfBytes.Clone();
        return synthetic;
    }

    public static void DeleteNativeEnhMetafile(nint henhmetafile)
    {
        if (henhmetafile == 0 || s_syntheticEnhMetafiles.TryRemove(henhmetafile, out _))
        {
            return;
        }

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows())
        {
            DeleteEnhMetaFile(henhmetafile);
        }
#endif
    }

    public static void DeleteNativeWmf(nint hmetafile)
    {
        if (hmetafile == 0 || s_syntheticEnhMetafiles.TryRemove(hmetafile, out _))
        {
            return;
        }

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows())
        {
            DeleteMetaFile(hmetafile);
        }
#endif
    }

    public static List<MetafileRecordEntry> WriteBitmapAsEmf(
        Stream stream,
        SKBitmap bitmap,
        float dpiX,
        float dpiY,
        string? description,
        IReadOnlyList<byte[]>? comments)
    {
        int width = Math.Max(1, bitmap.Width);
        int height = Math.Max(1, bitmap.Height);
        float effDpiX = dpiX > 0f ? dpiX : SkiaExtensions.DefaultDpi;
        float effDpiY = dpiY > 0f ? dpiY : SkiaExtensions.DefaultDpi;

        int frameRightMm100 = Math.Max(1, (int)MathF.Round(width * 2540f / effDpiX));
        int frameBottomMm100 = Math.Max(1, (int)MathF.Round(height * 2540f / effDpiY));
        int devMmX = Math.Max(1, (int)MathF.Round(1920f * 25.4f / effDpiX));
        int devMmY = Math.Max(1, (int)MathF.Round(1080f * 25.4f / effDpiY));

        byte[] descBytes = [];
        if (!string.IsNullOrEmpty(description))
        {
            descBytes = Encoding.Unicode.GetBytes(description + "\0\0");
        }

        int paddedDescLen = (descBytes.Length + 3) & ~3;
        uint headerRecordSize = (uint)(EmfHeaderBaseSize + paddedDescLen);

        // Build comment records
        var commentRecords = new List<byte[]>();
        if (comments is not null)
        {
            foreach (byte[] c in comments)
            {
                if (c is null)
                {
                    continue;
                }

                int paddedPayload = ((4 + c.Length) + 3) & ~3;
                var rec = new byte[8 + paddedPayload];
                BinaryPrimitives.WriteUInt32LittleEndian(rec.AsSpan(0, 4), (uint)EmfPlusRecordType.EmfGdiComment);
                BinaryPrimitives.WriteUInt32LittleEndian(rec.AsSpan(4, 4), (uint)rec.Length);
                BinaryPrimitives.WriteUInt32LittleEndian(rec.AsSpan(8, 4), (uint)c.Length);
                c.CopyTo(rec.AsSpan(12));
                commentRecords.Add(rec);
            }
        }

        // Build EMR_STRETCHDIBITS record (80-byte record header + 40-byte BITMAPINFOHEADER + top-down 32bpp BGRA pixels)
        const int DibHeaderSize = 40;
        int pixelByteCount = width * height * 4;
        uint stretchRecordSize = (uint)(80 + DibHeaderSize + pixelByteCount);
        var stretchRecord = new byte[stretchRecordSize];
        Span<byte> sr = stretchRecord;
        BinaryPrimitives.WriteUInt32LittleEndian(sr[..4], (uint)EmfPlusRecordType.EmfStretchDIBits);
        BinaryPrimitives.WriteUInt32LittleEndian(sr.Slice(4, 4), stretchRecordSize);
        // rclBounds
        BinaryPrimitives.WriteInt32LittleEndian(sr.Slice(8, 4), 0);
        BinaryPrimitives.WriteInt32LittleEndian(sr.Slice(12, 4), 0);
        BinaryPrimitives.WriteInt32LittleEndian(sr.Slice(16, 4), width - 1);
        BinaryPrimitives.WriteInt32LittleEndian(sr.Slice(20, 4), height - 1);
        // xDest, yDest, xSrc, ySrc, cxSrc, cySrc
        BinaryPrimitives.WriteInt32LittleEndian(sr.Slice(24, 4), 0);
        BinaryPrimitives.WriteInt32LittleEndian(sr.Slice(28, 4), 0);
        BinaryPrimitives.WriteInt32LittleEndian(sr.Slice(32, 4), 0);
        BinaryPrimitives.WriteInt32LittleEndian(sr.Slice(36, 4), 0);
        BinaryPrimitives.WriteInt32LittleEndian(sr.Slice(40, 4), width);
        BinaryPrimitives.WriteInt32LittleEndian(sr.Slice(44, 4), height);
        // offBmiSrc = 80, cbBmiSrc = 40, offBitsSrc = 120, cbBitsSrc = pixelByteCount
        BinaryPrimitives.WriteUInt32LittleEndian(sr.Slice(48, 4), 80u);
        BinaryPrimitives.WriteUInt32LittleEndian(sr.Slice(52, 4), DibHeaderSize);
        BinaryPrimitives.WriteUInt32LittleEndian(sr.Slice(56, 4), 120u);
        BinaryPrimitives.WriteUInt32LittleEndian(sr.Slice(60, 4), (uint)pixelByteCount);
        BinaryPrimitives.WriteUInt32LittleEndian(sr.Slice(64, 4), 0u); // DIB_RGB_COLORS
        BinaryPrimitives.WriteUInt32LittleEndian(sr.Slice(68, 4), Srccopy);
        BinaryPrimitives.WriteInt32LittleEndian(sr.Slice(72, 4), width);
        BinaryPrimitives.WriteInt32LittleEndian(sr.Slice(76, 4), height);

        // BITMAPINFOHEADER at offset 80 (top-down height = -height)
        Span<byte> bmi = sr.Slice(80, DibHeaderSize);
        BinaryPrimitives.WriteUInt32LittleEndian(bmi[..4], DibHeaderSize);
        BinaryPrimitives.WriteInt32LittleEndian(bmi.Slice(4, 4), width);
        BinaryPrimitives.WriteInt32LittleEndian(bmi.Slice(8, 4), -height);
        BinaryPrimitives.WriteUInt16LittleEndian(bmi.Slice(12, 2), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bmi.Slice(14, 2), 32);
        BinaryPrimitives.WriteUInt32LittleEndian(bmi.Slice(16, 4), BiRgb);
        BinaryPrimitives.WriteUInt32LittleEndian(bmi.Slice(20, 4), (uint)pixelByteCount);

        SKColor[] pixels = bitmap.Pixels;
        int dstOffset = 120;
        for (int i = 0; i < pixels.Length; i++)
        {
            SKColor c = pixels[i];
            sr[dstOffset++] = c.Blue;
            sr[dstOffset++] = c.Green;
            sr[dstOffset++] = c.Red;
            sr[dstOffset++] = c.Alpha;
        }

        // EMR_EOF (20 bytes)
        var eofRecord = new byte[20];
        BinaryPrimitives.WriteUInt32LittleEndian(eofRecord.AsSpan(0, 4), (uint)EmfPlusRecordType.EmfEof);
        BinaryPrimitives.WriteUInt32LittleEndian(eofRecord.AsSpan(4, 4), 20u);
        BinaryPrimitives.WriteUInt32LittleEndian(eofRecord.AsSpan(8, 4), 0u);
        BinaryPrimitives.WriteUInt32LittleEndian(eofRecord.AsSpan(12, 4), 16u);
        BinaryPrimitives.WriteUInt32LittleEndian(eofRecord.AsSpan(16, 4), 20u);

        uint totalBytes = headerRecordSize + stretchRecordSize + 20u;
        foreach (byte[] cr in commentRecords)
        {
            totalBytes += (uint)cr.Length;
        }

        uint totalRecords = (uint)(3 + commentRecords.Count);

        // EMR_HEADER
        var headerRecord = new byte[headerRecordSize];
        Span<byte> hr = headerRecord;
        BinaryPrimitives.WriteUInt32LittleEndian(hr[..4], (uint)EmfPlusRecordType.EmfHeader);
        BinaryPrimitives.WriteUInt32LittleEndian(hr.Slice(4, 4), headerRecordSize);
        BinaryPrimitives.WriteInt32LittleEndian(hr.Slice(8, 4), 0);
        BinaryPrimitives.WriteInt32LittleEndian(hr.Slice(12, 4), 0);
        BinaryPrimitives.WriteInt32LittleEndian(hr.Slice(16, 4), width - 1);
        BinaryPrimitives.WriteInt32LittleEndian(hr.Slice(20, 4), height - 1);
        BinaryPrimitives.WriteInt32LittleEndian(hr.Slice(24, 4), 0);
        BinaryPrimitives.WriteInt32LittleEndian(hr.Slice(28, 4), 0);
        BinaryPrimitives.WriteInt32LittleEndian(hr.Slice(32, 4), frameRightMm100);
        BinaryPrimitives.WriteInt32LittleEndian(hr.Slice(36, 4), frameBottomMm100);
        BinaryPrimitives.WriteUInt32LittleEndian(hr.Slice(40, 4), EmfSignature);
        BinaryPrimitives.WriteUInt32LittleEndian(hr.Slice(44, 4), 0x00010000u);
        BinaryPrimitives.WriteUInt32LittleEndian(hr.Slice(48, 4), totalBytes);
        BinaryPrimitives.WriteUInt32LittleEndian(hr.Slice(52, 4), totalRecords);
        BinaryPrimitives.WriteUInt16LittleEndian(hr.Slice(56, 2), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(hr.Slice(60, 4), (uint)(descBytes.Length / 2));
        BinaryPrimitives.WriteUInt32LittleEndian(hr.Slice(64, 4), descBytes.Length > 0 ? (uint)EmfHeaderBaseSize : 0u);
        BinaryPrimitives.WriteUInt32LittleEndian(hr.Slice(68, 4), 0u);
        BinaryPrimitives.WriteInt32LittleEndian(hr.Slice(72, 4), 1920);
        BinaryPrimitives.WriteInt32LittleEndian(hr.Slice(76, 4), 1080);
        BinaryPrimitives.WriteInt32LittleEndian(hr.Slice(80, 4), devMmX);
        BinaryPrimitives.WriteInt32LittleEndian(hr.Slice(84, 4), devMmY);
        if (descBytes.Length > 0)
        {
            descBytes.CopyTo(hr[EmfHeaderBaseSize..]);
        }

        stream.Write(headerRecord);
        foreach (byte[] cr in commentRecords)
        {
            stream.Write(cr);
        }

        stream.Write(stretchRecord);
        stream.Write(eofRecord);
        stream.Flush();

        var entries = new List<MetafileRecordEntry>((int)totalRecords)
        {
            new(EmfPlusRecordType.EmfHeader, 0, headerRecord[8..]),
        };
        foreach (byte[] cr in commentRecords)
        {
            entries.Add(new MetafileRecordEntry(EmfPlusRecordType.EmfGdiComment, 0, cr[8..]));
        }

        entries.Add(new MetafileRecordEntry(EmfPlusRecordType.EmfStretchDIBits, 0, stretchRecord[8..]));
        entries.Add(new MetafileRecordEntry(EmfPlusRecordType.EmfEof, 0, eofRecord[8..]));
        return entries;
    }

    private static ParsedMetafileData ReplayRecordsToData(MetafileHeader header, List<MetafileRecordEntry> records)
    {
        Rectangle bounds = header.Bounds;
        int w = Math.Clamp(bounds.Width > 0 ? bounds.Width : 512, 1, 8192);
        int h = Math.Clamp(bounds.Height > 0 ? bounds.Height : 512, 1, 8192);

        using var recorder = new SKPictureRecorder();
        using (SKCanvas recCanvas = recorder.BeginRecording(new SKRect(0, 0, w, h)))
        using (var playback = new MetafilePlaybackContext(recCanvas, SKMatrix.Identity, bounds))
        {
            foreach (MetafileRecordEntry entry in records)
            {
                playback.PlayRecord(entry.RecordType, entry.Flags, entry.Data);
            }
        }

        SKPicture picture = recorder.EndRecording();
        var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var bmpCanvas = new SKCanvas(bmp))
        {
            bmpCanvas.Clear(SKColors.Transparent);
            bmpCanvas.DrawPicture(picture);
        }

        return new ParsedMetafileData
        {
            Header = header,
            Picture = picture,
            Bitmap = bmp,
            Records = records,
        };
    }

    private static bool TryParseEmfHeader(ReadOnlySpan<byte> bytes, out MetafileHeader? header, out int firstRecordOffset)
    {
        header = null;
        firstRecordOffset = 0;
        if (bytes.Length < EmfHeaderBaseSize)
        {
            return false;
        }

        uint recType = BinaryPrimitives.ReadUInt32LittleEndian(bytes[..4]);
        uint recSize = BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(4, 4));
        uint sig = BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(40, 4));
        if (recType != (uint)EmfPlusRecordType.EmfHeader || sig != EmfSignature || recSize < EmfHeaderBaseSize)
        {
            return false;
        }

        int bLeft = BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(8, 4));
        int bTop = BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(12, 4));
        int bRight = BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(16, 4));
        int bBottom = BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(20, 4));

        int devPxX = BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(72, 4));
        int devPxY = BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(76, 4));
        int devMmX = BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(80, 4));
        int devMmY = BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(84, 4));

        float dpiX = devPxX > 0 && devMmX > 0 ? (devPxX * 25.4f / devMmX) : SkiaExtensions.DefaultDpi;
        float dpiY = devPxY > 0 && devMmY > 0 ? (devPxY * 25.4f / devMmY) : SkiaExtensions.DefaultDpi;

        int width = Math.Max(1, (bRight - bLeft) + 1);
        int height = Math.Max(1, (bBottom - bTop) + 1);
        var bounds = new Rectangle(bLeft, bTop, width, height);

        int version = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(44, 4));
        int metaSize = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(48, 4));

        header = new MetafileHeader(MetafileType.Emf, bounds, dpiX, dpiY)
        {
            Version = version,
            MetafileSize = metaSize > 0 ? metaSize : bytes.Length,
        };
        return true;
    }

    private static List<MetafileRecordEntry> ParseEmfRecords(ReadOnlySpan<byte> bytes)
    {
        var list = new List<MetafileRecordEntry>();
        int pos = 0;
        while (pos + 8 <= bytes.Length)
        {
            uint recType = BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(pos, 4));
            uint recSize = BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(pos + 4, 4));
            if (recSize < 8 || pos + (int)recSize > bytes.Length)
            {
                break;
            }

            byte[] payload = bytes.Slice(pos + 8, (int)recSize - 8).ToArray();
            list.Add(new MetafileRecordEntry((EmfPlusRecordType)recType, flags: 0, payload));
            pos += (int)recSize;

            if (recType == (uint)EmfPlusRecordType.EmfEof)
            {
                break;
            }
        }

        return list;
    }

    private static bool TryParseWmfHeader(
        ReadOnlySpan<byte> bytes,
        WmfPlaceableFileHeader? externalPlaceable,
        out MetafileHeader? header,
        out int recordsStartOffset)
    {
        header = null;
        recordsStartOffset = 0;

        int offset = 0;
        MetafileType mfType = MetafileType.Wmf;
        Rectangle bounds = new(0, 0, 512, 512);
        float dpi = SkiaExtensions.DefaultDpi;

        if (bytes.Length >= 22 && BinaryPrimitives.ReadUInt32LittleEndian(bytes[..4]) == WmfPlaceableKey)
        {
            mfType = MetafileType.WmfPlaceable;
            short left = BinaryPrimitives.ReadInt16LittleEndian(bytes.Slice(6, 2));
            short top = BinaryPrimitives.ReadInt16LittleEndian(bytes.Slice(8, 2));
            short right = BinaryPrimitives.ReadInt16LittleEndian(bytes.Slice(10, 2));
            short bottom = BinaryPrimitives.ReadInt16LittleEndian(bytes.Slice(12, 2));
            short inch = BinaryPrimitives.ReadInt16LittleEndian(bytes.Slice(14, 2));
            if (inch > 0)
            {
                dpi = inch;
            }

            bounds = new Rectangle(left, top, Math.Max(1, right - left), Math.Max(1, bottom - top));
            offset = 22;
        }
        else if (externalPlaceable is not null)
        {
            mfType = MetafileType.WmfPlaceable;
            if (externalPlaceable.Inch > 0)
            {
                dpi = externalPlaceable.Inch;
            }

            bounds = new Rectangle(
                externalPlaceable.BboxLeft,
                externalPlaceable.BboxTop,
                Math.Max(1, externalPlaceable.BboxRight - externalPlaceable.BboxLeft),
                Math.Max(1, externalPlaceable.BboxBottom - externalPlaceable.BboxTop));
        }

        if (offset + 18 > bytes.Length)
        {
            return false;
        }

        short mtType = BinaryPrimitives.ReadInt16LittleEndian(bytes.Slice(offset, 2));
        short mtHeaderSizeWords = BinaryPrimitives.ReadInt16LittleEndian(bytes.Slice(offset + 2, 2));
        short mtVersion = BinaryPrimitives.ReadInt16LittleEndian(bytes.Slice(offset + 4, 2));
        int mtSizeWords = BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(offset + 6, 4));
        short mtNoObjects = BinaryPrimitives.ReadInt16LittleEndian(bytes.Slice(offset + 10, 2));
        int mtMaxRecord = BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(offset + 12, 4));
        short mtNoParams = BinaryPrimitives.ReadInt16LittleEndian(bytes.Slice(offset + 16, 2));

        if (mtType is not (1 or 2) || mtHeaderSizeWords < 9)
        {
            return false;
        }

        var hdr = new MetafileHeader(mfType, bounds, dpi, dpi)
        {
            Version = mtVersion,
            MetafileSize = bytes.Length,
        };
        hdr.WmfHeader.Type = mtType;
        hdr.WmfHeader.HeaderSize = mtHeaderSizeWords;
        hdr.WmfHeader.Version = mtVersion;
        hdr.WmfHeader.Size = mtSizeWords;
        hdr.WmfHeader.NoObjects = mtNoObjects;
        hdr.WmfHeader.MaxRecord = mtMaxRecord;
        hdr.WmfHeader.NoParameters = mtNoParams;

        header = hdr;
        recordsStartOffset = offset + (mtHeaderSizeWords * 2);
        return recordsStartOffset <= bytes.Length;
    }

    private static List<MetafileRecordEntry> ParseWmfRecords(ReadOnlySpan<byte> bytes)
    {
        var list = new List<MetafileRecordEntry>();
        int pos = 0;
        while (pos + 6 <= bytes.Length)
        {
            uint sizeWords = BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(pos, 4));
            ushort func = BinaryPrimitives.ReadUInt16LittleEndian(bytes.Slice(pos + 4, 2));
            int sizeBytes = (int)(sizeWords * 2);
            if (func == 0 || sizeBytes < 6 || pos + sizeBytes > bytes.Length)
            {
                break;
            }

            byte[] payload = bytes.Slice(pos + 6, sizeBytes - 6).ToArray();
            var recType = (EmfPlusRecordType)((int)EmfPlusRecordType.WmfRecordBase + func);
            list.Add(new MetafileRecordEntry(recType, flags: 0, payload));
            pos += sizeBytes;
        }

        return list;
    }

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
    [DllImport("gdi32.dll")]
    private static extern uint GetEnhMetaFileBits(nint hemf, uint cbBuffer, IntPtr lpbBuffer);

    [DllImport("gdi32.dll")]
    private static extern nint SetEnhMetaFileBits(uint nSize, IntPtr pb);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteEnhMetaFile(nint hemf);

    [DllImport("gdi32.dll")]
    private static extern uint GetMetaFileBitsEx(nint hmf, uint cbBuffer, IntPtr lpvData);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteMetaFile(nint hmf);
#endif
}
