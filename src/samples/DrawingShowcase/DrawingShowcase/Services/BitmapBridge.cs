using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace DrawingShowcase.Services;

public static class BitmapBridge
{
    public static WriteableBitmap? FromBgra(byte[] pixels, int width, int height)
    {
        if (pixels.Length < width * height * 4 || width <= 0 || height <= 0)
        {
            return null;
        }

        var wb = new WriteableBitmap(
            new PixelSize(width, height),
            new Vector(96, 96),
            PixelFormat.Bgra8888,
            AlphaFormat.Premul);

        using var locked = wb.Lock();
        int srcStride = width * 4;
        if (locked.RowBytes == srcStride)
        {
            Marshal.Copy(pixels, 0, locked.Address, srcStride * height);
        }
        else
        {
            for (int y = 0; y < height; y++)
            {
                Marshal.Copy(pixels, y * srcStride, locked.Address + y * locked.RowBytes, srcStride);
            }
        }

        return wb;
    }
}
