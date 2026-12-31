using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing.Internals;

internal static class BitmapPixelLockHelper
{
    public static BitmapData Lock(
        SKBitmap bmp,
        Rectangle rect,
        ImageLockMode flags,
        PixelFormat format,
        BitmapData bitmapData,
        out ActiveBitmapLock? activeLock)
    {
        activeLock = null;
        bitmapData.Width = rect.Width;
        bitmapData.Height = rect.Height;
        bitmapData.PixelFormat = format;

        bool isValidBounds = rect.X >= 0
            && rect.Y >= 0
            && rect.Width > 0
            && rect.Height > 0
            && rect.Right <= bmp.Width
            && rect.Bottom <= bmp.Height;

        if (!BitConverter.IsLittleEndian || bmp.ColorType != SKColorType.Bgra8888 || !isValidBounds)
        {
            return SetDirectPointer(bmp, rect, bitmapData);
        }

        if (HasModeFlag(flags, ImageLockMode.UserInputBuffer))
        {
            return LockUserInputBuffer(bmp, rect, flags, format, bitmapData, out activeLock);
        }

        if (format == PixelFormat.Format32bppPArgb || bmp.AlphaType != SKAlphaType.Premul)
        {
            return SetDirectPointer(bmp, rect, bitmapData);
        }

        return format switch
        {
            PixelFormat.Format32bppArgb => LockArgb32(bmp, rect, flags, bitmapData, out activeLock),
            PixelFormat.Format32bppRgb => LockRgb32(bmp, rect, flags, bitmapData, out activeLock),
            PixelFormat.Format24bppRgb => LockRgb24(bmp, rect, flags, bitmapData, out activeLock),
            _ => SetDirectPointer(bmp, rect, bitmapData),
        };
    }

    public static void Unlock(SKBitmap bmp, in ActiveBitmapLock activeLock)
    {
        if (!HasModeFlag(activeLock.Flags, ImageLockMode.WriteOnly))
        {
            return;
        }

        if (HasModeFlag(activeLock.Flags, ImageLockMode.UserInputBuffer))
        {
            CopyFromUserInputBuffer(bmp, in activeLock);
            return;
        }

        switch (activeLock.Format)
        {
            case PixelFormat.Format32bppArgb:
                {
                    PremultiplyRectInPlace(bmp, activeLock.Rect);
                    break;
                }

            case PixelFormat.Format32bppRgb:
                {
                    ForceOpaqueRectInPlace(bmp, activeLock.Rect);
                    break;
                }

            case PixelFormat.Format24bppRgb:
                {
                    if (activeLock.StagingBuffer is { } staging)
                    {
                        UnpackRgb24ToPremul(staging, ((activeLock.Rect.Width * 3) + 3) & ~3, bmp, activeLock.Rect);
                    }

                    break;
                }
        }
    }

    public static void CopyScan0ToPremulBitmap(IntPtr scan0, int srcStride, PixelFormat format, SKBitmap dst)
    {
        int height = dst.Height;
        int width = dst.Width;
        if (BitConverter.IsLittleEndian && format == PixelFormat.Format32bppArgb && Math.Abs(srcStride) >= width * 4)
        {
            byte[] rowBytes = new byte[width * 4];
            Span<byte> dstSpan = dst.GetPixelSpan();
            int dstRowUints = dst.RowBytes >> 2;
            Span<uint> dstUints = MemoryMarshal.Cast<byte, uint>(dstSpan);
            ReadOnlySpan<uint> srcRowUints = MemoryMarshal.Cast<byte, uint>(rowBytes.AsSpan());
            for (int y = 0; y < height; y++)
            {
                Marshal.Copy(scan0 + (y * srcStride), rowBytes, 0, rowBytes.Length);
                Span<uint> dstRow = dstUints.Slice(y * dstRowUints, width);
                for (int x = 0; x < width; x++)
                {
                    dstRow[x] = PremultiplyPixel(srcRowUints[x]);
                }
            }

            return;
        }

        int copyStride = Math.Min(Math.Abs(srcStride), dst.RowBytes);
        IntPtr dstPtr = dst.GetPixels();
        byte[] buffer = new byte[copyStride];
        for (int y = 0; y < height; y++)
        {
            Marshal.Copy(scan0 + (y * srcStride), buffer, 0, copyStride);
            Marshal.Copy(buffer, 0, dstPtr + (y * dst.RowBytes), copyStride);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool HasModeFlag(ImageLockMode flags, ImageLockMode flag)
        => ((int)flags & (int)flag) != 0;

    private static BitmapData SetDirectPointer(SKBitmap bmp, Rectangle rect, BitmapData bitmapData)
    {
        bitmapData.Stride = bmp.RowBytes;
        bitmapData.Scan0 = bmp.GetPixels() + (rect.Y * bmp.RowBytes) + (rect.X * bmp.BytesPerPixel);
        return bitmapData;
    }

    private static BitmapData LockArgb32(
        SKBitmap bmp,
        Rectangle rect,
        ImageLockMode flags,
        BitmapData bitmapData,
        out ActiveBitmapLock? activeLock)
    {
        bool canRead = HasModeFlag(flags, ImageLockMode.ReadOnly);
        bool canWrite = HasModeFlag(flags, ImageLockMode.WriteOnly);

        if (canRead && !canWrite)
        {
            if (!HasTranslucentPixels(bmp, rect))
            {
                activeLock = null;
                return SetDirectPointer(bmp, rect, bitmapData);
            }

            int stride = rect.Width * 4;
            byte[] staging = GC.AllocateUninitializedArray<byte>(stride * rect.Height, pinned: true);
            CopyUnpremultipliedToStaging(bmp, rect, staging, forceOpaqueAlpha: false);
            bitmapData.Stride = stride;
            bitmapData.Scan0 = Marshal.UnsafeAddrOfPinnedArrayElement(staging, 0);
            activeLock = new ActiveBitmapLock(bitmapData, rect, flags, PixelFormat.Format32bppArgb, staging);
            return bitmapData;
        }

        if (canRead)
        {
            UnpremultiplyRectInPlace(bmp, rect);
        }

        SetDirectPointer(bmp, rect, bitmapData);
        activeLock = new ActiveBitmapLock(bitmapData, rect, flags, PixelFormat.Format32bppArgb, StagingBuffer: null);
        return bitmapData;
    }

    private static BitmapData LockRgb32(
        SKBitmap bmp,
        Rectangle rect,
        ImageLockMode flags,
        BitmapData bitmapData,
        out ActiveBitmapLock? activeLock)
    {
        bool canRead = HasModeFlag(flags, ImageLockMode.ReadOnly);
        bool canWrite = HasModeFlag(flags, ImageLockMode.WriteOnly);

        if (canRead && !canWrite)
        {
            if (IsAllOpaque(bmp, rect))
            {
                activeLock = null;
                return SetDirectPointer(bmp, rect, bitmapData);
            }

            int stride = rect.Width * 4;
            byte[] staging = GC.AllocateUninitializedArray<byte>(stride * rect.Height, pinned: true);
            CopyUnpremultipliedToStaging(bmp, rect, staging, forceOpaqueAlpha: true);
            bitmapData.Stride = stride;
            bitmapData.Scan0 = Marshal.UnsafeAddrOfPinnedArrayElement(staging, 0);
            activeLock = new ActiveBitmapLock(bitmapData, rect, flags, PixelFormat.Format32bppRgb, staging);
            return bitmapData;
        }

        if (canRead)
        {
            UnpremultiplyRectInPlace(bmp, rect);
        }

        SetDirectPointer(bmp, rect, bitmapData);
        activeLock = new ActiveBitmapLock(bitmapData, rect, flags, PixelFormat.Format32bppRgb, StagingBuffer: null);
        return bitmapData;
    }

    private static BitmapData LockRgb24(
        SKBitmap bmp,
        Rectangle rect,
        ImageLockMode flags,
        BitmapData bitmapData,
        out ActiveBitmapLock? activeLock)
    {
        int stride = ((rect.Width * 3) + 3) & ~3;
        byte[] staging = GC.AllocateUninitializedArray<byte>(stride * rect.Height, pinned: true);
        if (HasModeFlag(flags, ImageLockMode.ReadOnly))
        {
            PackPremulToRgb24(bmp, rect, staging, stride);
        }

        bitmapData.Stride = stride;
        bitmapData.Scan0 = Marshal.UnsafeAddrOfPinnedArrayElement(staging, 0);
        activeLock = new ActiveBitmapLock(bitmapData, rect, flags, PixelFormat.Format24bppRgb, staging);
        return bitmapData;
    }

    private static BitmapData LockUserInputBuffer(
        SKBitmap bmp,
        Rectangle rect,
        ImageLockMode flags,
        PixelFormat format,
        BitmapData bitmapData,
        out ActiveBitmapLock? activeLock)
    {
        if (HasModeFlag(flags, ImageLockMode.ReadOnly) && bitmapData.Scan0 != IntPtr.Zero)
        {
            CopyToUserInputBuffer(bmp, rect, format, bitmapData.Scan0, bitmapData.Stride);
        }

        activeLock = HasModeFlag(flags, ImageLockMode.WriteOnly)
            ? new ActiveBitmapLock(bitmapData, rect, flags, format, StagingBuffer: null)
            : null;
        return bitmapData;
    }

    private static void CopyToUserInputBuffer(SKBitmap bmp, Rectangle rect, PixelFormat format, IntPtr dstScan0, int dstStride)
    {
        if (format == PixelFormat.Format24bppRgb)
        {
            int rowBytesLen = rect.Width * 3;
            byte[] temp = new byte[rowBytesLen];
            PackPremulToRgb24(bmp, rect, temp, rowBytesLen, singleRowScratch: dstScan0, dstStride: dstStride);
            return;
        }

        int byteWidth = rect.Width * 4;
        byte[] rowBuffer = new byte[byteWidth];
        Span<uint> rowUints = MemoryMarshal.Cast<byte, uint>(rowBuffer.AsSpan());
        ReadOnlySpan<uint> srcAll = MemoryMarshal.Cast<byte, uint>(bmp.GetPixelSpan());
        int srcRowUints = bmp.RowBytes >> 2;
        bool unpremul = bmp.AlphaType == SKAlphaType.Premul && format != PixelFormat.Format32bppPArgb;
        bool forceOpaque = format == PixelFormat.Format32bppRgb;

        for (int y = 0; y < rect.Height; y++)
        {
            ReadOnlySpan<uint> srcRow = srcAll.Slice(((rect.Y + y) * srcRowUints) + rect.X, rect.Width);
            for (int x = 0; x < rect.Width; x++)
            {
                uint px = unpremul ? UnpremultiplyPixel(srcRow[x]) : srcRow[x];
                rowUints[x] = forceOpaque ? (px | 0xFF000000u) : px;
            }

            Marshal.Copy(rowBuffer, 0, dstScan0 + (y * dstStride), byteWidth);
        }
    }

    private static void CopyFromUserInputBuffer(SKBitmap bmp, in ActiveBitmapLock activeLock)
    {
        IntPtr srcScan0 = activeLock.Data.Scan0;
        if (srcScan0 == IntPtr.Zero)
        {
            return;
        }

        int srcStride = activeLock.Data.Stride;
        Rectangle rect = activeLock.Rect;
        if (activeLock.Format == PixelFormat.Format24bppRgb)
        {
            int rowLen = rect.Width * 3;
            byte[] rowBuf = new byte[rowLen];
            Span<uint> dstAll = MemoryMarshal.Cast<byte, uint>(bmp.GetPixelSpan());
            int dstRowUints = bmp.RowBytes >> 2;
            for (int y = 0; y < rect.Height; y++)
            {
                Marshal.Copy(srcScan0 + (y * srcStride), rowBuf, 0, rowLen);
                Span<uint> dstRow = dstAll.Slice(((rect.Y + y) * dstRowUints) + rect.X, rect.Width);
                UnpackRgb24Row(rowBuf, dstRow);
            }

            return;
        }

        int byteWidth = rect.Width * 4;
        byte[] rowBytes = new byte[byteWidth];
        ReadOnlySpan<uint> srcRowUints = MemoryMarshal.Cast<byte, uint>(rowBytes.AsSpan());
        Span<uint> dstPixels = MemoryMarshal.Cast<byte, uint>(bmp.GetPixelSpan());
        int strideUints = bmp.RowBytes >> 2;
        bool premul = bmp.AlphaType == SKAlphaType.Premul && activeLock.Format == PixelFormat.Format32bppArgb;
        bool forceOpaque = activeLock.Format == PixelFormat.Format32bppRgb;

        for (int y = 0; y < rect.Height; y++)
        {
            Marshal.Copy(srcScan0 + (y * srcStride), rowBytes, 0, byteWidth);
            Span<uint> dstRow = dstPixels.Slice(((rect.Y + y) * strideUints) + rect.X, rect.Width);
            for (int x = 0; x < rect.Width; x++)
            {
                dstRow[x] = ConvertInputBufferPixel(srcRowUints[x], forceOpaque, premul);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint ConvertInputBufferPixel(uint px, bool forceOpaque, bool premul)
    {
        if (forceOpaque)
        {
            return px | 0xFF000000u;
        }

        return premul ? PremultiplyPixel(px) : px;
    }

    private static bool HasTranslucentPixels(SKBitmap bmp, Rectangle rect)
    {
        ReadOnlySpan<uint> pixels = MemoryMarshal.Cast<byte, uint>(bmp.GetPixelSpan());
        int strideUints = bmp.RowBytes >> 2;
        for (int y = rect.Y; y < rect.Bottom; y++)
        {
            ReadOnlySpan<uint> row = pixels.Slice((y * strideUints) + rect.X, rect.Width);
            for (int x = 0; x < row.Length; x++)
            {
                uint a = row[x] >> 24;
                if (a is > 0u and < 255u)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsAllOpaque(SKBitmap bmp, Rectangle rect)
    {
        ReadOnlySpan<uint> pixels = MemoryMarshal.Cast<byte, uint>(bmp.GetPixelSpan());
        int strideUints = bmp.RowBytes >> 2;
        for (int y = rect.Y; y < rect.Bottom; y++)
        {
            ReadOnlySpan<uint> row = pixels.Slice((y * strideUints) + rect.X, rect.Width);
            for (int x = 0; x < row.Length; x++)
            {
                if (row[x] < 0xFF000000u)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static void CopyUnpremultipliedToStaging(SKBitmap bmp, Rectangle rect, byte[] staging, bool forceOpaqueAlpha)
    {
        int srcStrideUints = bmp.RowBytes >> 2;

        ParallelScanlineHelper.ForRowBands(0, rect.Height, rect.Width, (bandStart, bandEnd) =>
        {
            ReadOnlySpan<uint> srcAll = MemoryMarshal.Cast<byte, uint>(bmp.GetPixelSpan());
            Span<uint> dstAll = MemoryMarshal.Cast<byte, uint>(staging.AsSpan());

            for (int y = bandStart; y < bandEnd; y++)
            {
                ReadOnlySpan<uint> srcRow = srcAll.Slice(((rect.Y + y) * srcStrideUints) + rect.X, rect.Width);
                Span<uint> dstRow = dstAll.Slice(y * rect.Width, rect.Width);
                for (int x = 0; x < rect.Width; x++)
                {
                    uint unpremul = UnpremultiplyPixel(srcRow[x]);
                    dstRow[x] = forceOpaqueAlpha ? (unpremul | 0xFF000000u) : unpremul;
                }
            }
        });
    }

    private static void UnpremultiplyRectInPlace(SKBitmap bmp, Rectangle rect)
    {
        int strideUints = bmp.RowBytes >> 2;
        ParallelScanlineHelper.ForRowBands(rect.Y, rect.Bottom, rect.Width, (bandStart, bandEnd) =>
        {
            Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(bmp.GetPixelSpan());
            for (int y = bandStart; y < bandEnd; y++)
            {
                Span<uint> row = pixels.Slice((y * strideUints) + rect.X, rect.Width);
                for (int x = 0; x < row.Length; x++)
                {
                    row[x] = UnpremultiplyPixel(row[x]);
                }
            }
        });
    }

    private static void PremultiplyRectInPlace(SKBitmap bmp, Rectangle rect)
    {
        int strideUints = bmp.RowBytes >> 2;
        ParallelScanlineHelper.ForRowBands(rect.Y, rect.Bottom, rect.Width, (bandStart, bandEnd) =>
        {
            Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(bmp.GetPixelSpan());
            for (int y = bandStart; y < bandEnd; y++)
            {
                Span<uint> row = pixels.Slice((y * strideUints) + rect.X, rect.Width);
                for (int x = 0; x < row.Length; x++)
                {
                    row[x] = PremultiplyPixel(row[x]);
                }
            }
        });
    }

    private static void ForceOpaqueRectInPlace(SKBitmap bmp, Rectangle rect)
    {
        int strideUints = bmp.RowBytes >> 2;
        ParallelScanlineHelper.ForRowBands(rect.Y, rect.Bottom, rect.Width, (bandStart, bandEnd) =>
        {
            Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(bmp.GetPixelSpan());
            for (int y = bandStart; y < bandEnd; y++)
            {
                Span<uint> row = pixels.Slice((y * strideUints) + rect.X, rect.Width);
                for (int x = 0; x < row.Length; x++)
                {
                    row[x] |= 0xFF000000u;
                }
            }
        });
    }

    private static void PackPremulToRgb24(
        SKBitmap bmp,
        Rectangle rect,
        byte[] dstBuffer,
        int dstBufferStride,
        IntPtr singleRowScratch = default,
        int dstStride = 0)
    {
        int srcStrideUints = bmp.RowBytes >> 2;
        bool unpremul = bmp.AlphaType == SKAlphaType.Premul;

        if (singleRowScratch == IntPtr.Zero)
        {
            ParallelScanlineHelper.ForRowBands(0, rect.Height, rect.Width, (bandStart, bandEnd) =>
            {
                ReadOnlySpan<uint> srcAll = MemoryMarshal.Cast<byte, uint>(bmp.GetPixelSpan());
                for (int y = bandStart; y < bandEnd; y++)
                {
                    ReadOnlySpan<uint> srcRow = srcAll.Slice(((rect.Y + y) * srcStrideUints) + rect.X, rect.Width);
                    PackPremulRowToRgb24(srcRow, dstBuffer.AsSpan(y * dstBufferStride, rect.Width * 3), unpremul);
                }
            });
            return;
        }

        int rowBytesLen = rect.Width * 3;
        ReadOnlySpan<uint> srcSpan = MemoryMarshal.Cast<byte, uint>(bmp.GetPixelSpan());
        for (int y = 0; y < rect.Height; y++)
        {
            ReadOnlySpan<uint> srcRow = srcSpan.Slice(((rect.Y + y) * srcStrideUints) + rect.X, rect.Width);
            PackPremulRowToRgb24(srcRow, dstBuffer.AsSpan(0, rowBytesLen), unpremul);
            Marshal.Copy(dstBuffer, 0, singleRowScratch + (y * dstStride), rowBytesLen);
        }
    }

    private static void PackPremulRowToRgb24(ReadOnlySpan<uint> srcRow, Span<byte> dstRow, bool unpremul)
    {
        for (int x = 0; x < srcRow.Length; x++)
        {
            uint px = unpremul ? UnpremultiplyPixel(srcRow[x]) : srcRow[x];
            int idx = x * 3;
            dstRow[idx] = (byte)px;
            dstRow[idx + 1] = (byte)(px >> 8);
            dstRow[idx + 2] = (byte)(px >> 16);
        }
    }

    private static void UnpackRgb24ToPremul(byte[] staging, int srcStride, SKBitmap bmp, Rectangle rect)
    {
        int dstStrideUints = bmp.RowBytes >> 2;
        ParallelScanlineHelper.ForRowBands(0, rect.Height, rect.Width, (bandStart, bandEnd) =>
        {
            Span<uint> dstAll = MemoryMarshal.Cast<byte, uint>(bmp.GetPixelSpan());
            for (int y = bandStart; y < bandEnd; y++)
            {
                ReadOnlySpan<byte> srcRow = staging.AsSpan(y * srcStride, rect.Width * 3);
                Span<uint> dstRow = dstAll.Slice(((rect.Y + y) * dstStrideUints) + rect.X, rect.Width);
                UnpackRgb24Row(srcRow, dstRow);
            }
        });
    }

    private static void UnpackRgb24Row(ReadOnlySpan<byte> srcRow, Span<uint> dstRow)
    {
        for (int x = 0; x < dstRow.Length; x++)
        {
            int idx = x * 3;
            dstRow[x] = 0xFF000000u | ((uint)srcRow[idx + 2] << 16) | ((uint)srcRow[idx + 1] << 8) | srcRow[idx];
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint UnpremultiplyPixel(uint px)
    {
        uint a = px >> 24;
        if (a == 255u)
        {
            return px;
        }

        if (a == 0u)
        {
            return 0u;
        }

        int ai = (int)a;
        int half = ai >> 1;
        uint b = (uint)Math.Min(255, (((int)(px & 0xFFu) * 255) + half) / ai);
        uint g = (uint)Math.Min(255, (((int)((px >> 8) & 0xFFu) * 255) + half) / ai);
        uint r = (uint)Math.Min(255, (((int)((px >> 16) & 0xFFu) * 255) + half) / ai);
        return (a << 24) | (r << 16) | (g << 8) | b;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint PremultiplyPixel(uint px)
    {
        uint a = px >> 24;
        if (a == 255u)
        {
            return px;
        }

        if (a == 0u)
        {
            return 0u;
        }

        int ai = (int)a;
        uint b = (uint)Div255(((int)(px & 0xFFu) * ai) + 127);
        uint g = (uint)Div255(((int)((px >> 8) & 0xFFu) * ai) + 127);
        uint r = (uint)Div255(((int)((px >> 16) & 0xFFu) * ai) + 127);
        return (a << 24) | (r << 16) | (g << 8) | b;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Div255(int v) => (v + 1 + (v >> 8)) >> 8;
}
