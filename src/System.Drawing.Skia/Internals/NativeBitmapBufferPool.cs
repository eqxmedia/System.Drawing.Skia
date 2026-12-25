using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing.Internals;

/// <summary>
/// Bounded pool of page-aligned native pixel buffers for off-screen <see cref="Bitmap"/> instances.
/// Reuses already-committed memory pages via <see cref="SKBitmap.InstallPixels(SKImageInfo, IntPtr, int, SKBitmapReleaseDelegate, object?)"/>
/// to avoid repeated OS page-fault and unmap overhead on desktop platforms.
/// </summary>
internal static class NativeBitmapBufferPool
{
    private const int MinPooledBytes = 16 * 1024;
    private const int MaxSingleBufferBytes = 8 * 1024 * 1024;
    private const int MaxTotalPooledBytes = 24 * 1024 * 1024;
    private const int MaxPooledBuffers = 8;

#if NET9_0_OR_GREATER
    private static readonly Lock s_lock = new();
#else
    private static readonly object s_lock = new();
#endif
    private static readonly byte[] s_zeroChunk = new byte[64 * 1024];
    private static readonly PooledBuffer?[] s_pool = new PooledBuffer?[MaxPooledBuffers];
    private static readonly SKBitmapReleaseDelegate s_releaseDelegate = OnReleasePixels;
    private static int s_count;
    private static int s_totalPooledBytes;

    public static SKBitmap CreateBitmap(int width, int height, bool zeroInitialize = true)
    {
        long byteCountLong = (long)width * height * 4;
        if (OperatingSystem.IsBrowser() || OperatingSystem.IsAndroid() || byteCountLong < MinPooledBytes || byteCountLong > MaxSingleBufferBytes)
        {
            return new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        }

        int byteCount = (int)byteCountLong;
        PooledBuffer buffer = Rent(byteCount, zeroInitialize);
        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        var bitmap = new SKBitmap();
        if (bitmap.InstallPixels(info, buffer.Ptr, width * 4, s_releaseDelegate, buffer))
        {
            return bitmap;
        }

        bitmap.Dispose();
        ReturnOrFree(buffer);
        return new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
    }

    private static PooledBuffer Rent(int byteCount, bool zeroInitialize)
    {
        PooledBuffer? found = null;
        int maxAcceptable = byteCount <= int.MaxValue / 2 ? byteCount * 2 : int.MaxValue;

        lock (s_lock)
        {
            int bestIndex = -1;
            int bestCapacity = int.MaxValue;
            for (int i = 0; i < s_count; i++)
            {
                PooledBuffer candidate = s_pool[i]!;
                if (candidate.Capacity >= byteCount && candidate.Capacity <= maxAcceptable && candidate.Capacity < bestCapacity)
                {
                    bestCapacity = candidate.Capacity;
                    bestIndex = i;
                    if (bestCapacity == byteCount)
                    {
                        break;
                    }
                }
            }

            if (bestIndex >= 0)
            {
                found = s_pool[bestIndex]!;
                int last = --s_count;
                s_pool[bestIndex] = s_pool[last];
                s_pool[last] = null;
                s_totalPooledBytes -= found.Capacity;
            }
        }

        if (found is not null)
        {
            if (zeroInitialize)
            {
                ZeroMemory(found.Ptr, byteCount);
            }

            return found;
        }

        int capacity = (byteCount + 4095) & ~4095;
        nint ptr = Marshal.AllocHGlobal(capacity);
        if (zeroInitialize)
        {
            ZeroMemory(ptr, byteCount);
        }

        return new PooledBuffer(ptr, capacity);
    }

    private static void ZeroMemory(nint ptr, int byteCount)
    {
        int offset = 0;
        while (offset < byteCount)
        {
            int chunk = Math.Min(s_zeroChunk.Length, byteCount - offset);
            Marshal.Copy(s_zeroChunk, 0, ptr + offset, chunk);
            offset += chunk;
        }
    }

    private static void OnReleasePixels(IntPtr address, object? context)
    {
        if (address == IntPtr.Zero)
        {
            return;
        }

        if (context is not PooledBuffer buffer || buffer.Ptr != address)
        {
            Marshal.FreeHGlobal(address);
            return;
        }

        ReturnOrFree(buffer);
    }

    private static void ReturnOrFree(PooledBuffer buffer)
    {
        if (!Environment.HasShutdownStarted)
        {
            lock (s_lock)
            {
                if (s_count < MaxPooledBuffers && s_totalPooledBytes + buffer.Capacity <= MaxTotalPooledBytes)
                {
                    s_pool[s_count++] = buffer;
                    s_totalPooledBytes += buffer.Capacity;
                    return;
                }
            }
        }

        Marshal.FreeHGlobal(buffer.Ptr);
    }

    private sealed class PooledBuffer(nint ptr, int capacity)
    {
        public readonly nint Ptr = ptr;
        public readonly int Capacity = capacity;
    }
}
