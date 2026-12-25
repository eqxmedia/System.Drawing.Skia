#if ANDROID || IOS || MACCATALYST || TVOS || BROWSER
using SkiaSharp;

namespace System.Drawing.Internals;

internal static class ScreenCaptureBufferHelper
{
    public static unsafe SKBitmap CropPixels(
        byte[] sourcePixels,
        int sourceWidth,
        int sourceHeight,
        int sourceRowBytes,
        int pixelStride,
        SKColorType colorType,
        int sourceX,
        int sourceY,
        int width,
        int height)
    {
        var result = new SKBitmap(width, height, colorType, SKAlphaType.Premul);
        result.Erase(SKColors.Transparent);

        int srcStartX = Math.Max(0, sourceX);
        int srcStartY = Math.Max(0, sourceY);
        int srcEndX = Math.Min(sourceWidth, sourceX + width);
        int srcEndY = Math.Min(sourceHeight, sourceY + height);

        int copyWidth = srcEndX - srcStartX;
        int copyHeight = srcEndY - srcStartY;
        if (copyWidth <= 0 || copyHeight <= 0)
        {
            return result;
        }

        int dstStartX = srcStartX - sourceX;
        int dstStartY = srcStartY - sourceY;
        int dstRowBytes = result.RowBytes;
        byte* dstBase = (byte*)result.GetPixels();

        fixed (byte* srcBase = sourcePixels)
        {
            for (int row = 0; row < copyHeight; row++)
            {
                int srcOffset = ((srcStartY + row) * sourceRowBytes) + (srcStartX * pixelStride);
                if (srcOffset < 0 || srcOffset + (copyWidth * pixelStride) > sourcePixels.Length)
                {
                    break;
                }

                byte* dstRow = dstBase + ((dstStartY + row) * dstRowBytes) + (dstStartX * 4);
                if (pixelStride == 4)
                {
                    long copyBytes = copyWidth * 4L;
                    Buffer.MemoryCopy(srcBase + srcOffset, dstRow, copyBytes, copyBytes);
                }
                else
                {
                    byte* srcPixel = srcBase + srcOffset;
                    for (int col = 0; col < copyWidth; col++)
                    {
                        dstRow[col * 4] = srcPixel[0];
                        dstRow[(col * 4) + 1] = srcPixel[1];
                        dstRow[(col * 4) + 2] = srcPixel[2];
                        dstRow[(col * 4) + 3] = srcPixel[3];
                        srcPixel += pixelStride;
                    }
                }
            }
        }

        return result;
    }

    public static bool TryCaptureFromFrameProvider(
        string appContextDataKey,
        SKColorType colorType,
        int sourceX,
        int sourceY,
        int width,
        int height,
        out SKBitmap? bitmap)
    {
        bitmap = null;
        object? provider = AppContext.GetData(appContextDataKey);
        if (provider is null)
        {
            return false;
        }

        try
        {
            if (provider is Func<SKBitmap?> bitmapProvider)
            {
                using SKBitmap? fullFrame = bitmapProvider();
                if (fullFrame is null || fullFrame.Width <= 0 || fullFrame.Height <= 0)
                {
                    return false;
                }

                var cropped = new SKBitmap(width, height, colorType, SKAlphaType.Premul);
                using var canvas = new SKCanvas(cropped);
                canvas.Clear(SKColors.Transparent);
                canvas.DrawBitmap(fullFrame, -sourceX, -sourceY);
                bitmap = cropped;
                return true;
            }

            if (provider is Func<(byte[] Pixels, int Width, int Height, int RowBytes)?> rawProvider)
            {
                (byte[] Pixels, int Width, int Height, int RowBytes)? frame = rawProvider();
                if (frame is not { } f || f.Pixels is null || f.Width <= 0 || f.Height <= 0 || f.RowBytes <= 0)
                {
                    return false;
                }

                bitmap = CropPixels(f.Pixels, f.Width, f.Height, f.RowBytes, pixelStride: 4, colorType, sourceX, sourceY, width, height);
                return true;
            }
        }
        catch
        {
            return false;
        }

        return false;
    }
}
#endif
