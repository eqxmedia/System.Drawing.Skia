using System.Drawing.Imaging;
using System.Drawing.Imaging.Effects;
using System.Drawing.Internals;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using SkiaSharp;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ bitmap, which consists of the pixel data for a graphics image and its attributes.
/// </summary>
[Serializable]
public sealed class Bitmap : Image
{
    private List<ActiveBitmapLock>? _activeLocks;

    /// <summary>Initializes a new instance of the <see cref="Bitmap"/> class with the specified size.</summary>
    public Bitmap(int width, int height)
        : this(width, height, PixelFormat.Format32bppArgb)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="Bitmap"/> class with the specified size and resolution of the specified <see cref="Graphics"/> object.</summary>
    public Bitmap(int width, int height, Graphics g)
        : this(width, height, PixelFormat.Format32bppArgb)
    {
        ArgumentNullException.ThrowIfNull(g);
        DpiXValue = g.DpiX;
        DpiYValue = g.DpiY;
    }

    /// <summary>Initializes a new instance of the <see cref="Bitmap"/> class with the specified size and format.</summary>
    public Bitmap(int width, int height, PixelFormat format)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

        NativeBitmap = NativeBitmapBufferPool.CreateBitmap(width, height);
    }

    /// <summary>Initializes a new instance of the <see cref="Bitmap"/> class with the specified size, pixel format, and pixel data.</summary>
    public Bitmap(int width, int height, int stride, PixelFormat format, IntPtr scan0)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

        // Match System.Drawing.Common semantics: Format32bppPArgb with a valid positive stride
        // shares the caller-pinned premultiplied BGRA8888 buffer directly with zero copy.
        if (scan0 != IntPtr.Zero && format == PixelFormat.Format32bppPArgb && stride >= width * 4)
        {
            var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
            var wrapped = new SKBitmap();
            if (wrapped.InstallPixels(info, scan0, stride))
            {
                NativeBitmap = wrapped;
                return;
            }

            wrapped.Dispose();
        }

        NativeBitmap = NativeBitmapBufferPool.CreateBitmap(width, height);
        if (scan0 != IntPtr.Zero && NativeBitmap is not null)
        {
            BitmapPixelLockHelper.CopyScan0ToPremulBitmap(scan0, stride, format, NativeBitmap);
        }
    }

    /// <summary>Initializes a new instance of the <see cref="Bitmap"/> class from the specified file.</summary>
    public Bitmap(string filename)
        : this(filename, useIcm: false)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="Bitmap"/> class from the specified file.</summary>
    public Bitmap(string filename, bool useIcm)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filename);
        DecodedImageResult decoded = MultiFrameImageCodec.DecodeFromFile(filename)
            ?? throw new FileNotFoundException("Unable to decode image file.", filename);
        ApplyDecodedResult(decoded);
    }

    /// <summary>Initializes a new instance of the <see cref="Bitmap"/> class from the specified data stream.</summary>
    public Bitmap(Stream stream)
        : this(stream, useIcm: false)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="Bitmap"/> class from the specified data stream.</summary>
    public Bitmap(Stream stream, bool useIcm)
    {
        ArgumentNullException.ThrowIfNull(stream);
        DecodedImageResult decoded = MultiFrameImageCodec.DecodeFromStream(stream)
            ?? throw new ArgumentException("Unable to decode image stream.", nameof(stream));
        ApplyDecodedResult(decoded);
    }

    /// <summary>Initializes a new instance of the <see cref="Bitmap"/> class from a specified resource.</summary>
    public Bitmap(Type type, string resource)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentException.ThrowIfNullOrEmpty(resource);
        string fullName = string.IsNullOrEmpty(type.Namespace) ? resource : $"{type.Namespace}.{resource}";
        using Stream stream = type.Assembly.GetManifestResourceStream(fullName)
            ?? type.Assembly.GetManifestResourceStream(resource)
            ?? throw new ArgumentException($"Resource '{resource}' cannot be found in class '{type}'.", nameof(resource));
        DecodedImageResult decoded = MultiFrameImageCodec.DecodeFromStream(stream)
            ?? throw new ArgumentException("Unable to decode resource stream.", nameof(resource));
        ApplyDecodedResult(decoded);
    }

    /// <summary>Initializes a new instance of the <see cref="Bitmap"/> class from the specified existing image.</summary>
    public Bitmap(Image original)
        : this(original ?? throw new ArgumentNullException(nameof(original)), original.Width, original.Height)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="Bitmap"/> class from the specified existing image, scaled to the specified size.</summary>
    public Bitmap(Image original, Size newSize)
        : this(original, newSize.Width, newSize.Height)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="Bitmap"/> class from the specified existing image, scaled to the specified size.</summary>
    public Bitmap(Image original, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

        if (original.NativeBitmap is { } src)
        {
            if (width == src.Width
                && height == src.Height
                && src.ColorType == SKColorType.Bgra8888
                && src.AlphaType == SKAlphaType.Premul)
            {
                NativeBitmap = SkiaBitmapCopy.Copy(src);
            }
            else
            {
                var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
                NativeBitmap = src.Resize(info, SKSamplingOptions.Default) ?? new SKBitmap(info);
            }
        }
        else
        {
            NativeBitmap = NativeBitmapBufferPool.CreateBitmap(width, height);
        }
    }

    private Bitmap(SerializationInfo info, StreamingContext context)
        : base(info, context)
    {
        ArgumentNullException.ThrowIfNull(info);
        if (info.GetValue("Data", typeof(byte[])) is not byte[] data || data.Length == 0)
        {
            throw new SerializationException("Serialized bitmap data is missing or empty.");
        }

        using var stream = new MemoryStream(data, writable: false);
        DecodedImageResult decoded = MultiFrameImageCodec.DecodeFromStream(stream)
            ?? throw new SerializationException("Unable to decode serialized bitmap data.");
        ApplyDecodedResult(decoded);
    }

    internal Bitmap(SKBitmap skBitmap)
    {
        NativeBitmap = skBitmap;
    }

    /// <summary>Gets the color of the specified pixel in this <see cref="Bitmap"/>.</summary>
    public Color GetPixel(int x, int y)
    {
        if (NativeBitmap is null)
        {
            throw new ObjectDisposedException(nameof(Bitmap));
        }

        return NativeBitmap.GetPixel(x, y).ToDrawingColor();
    }

    /// <summary>Sets the color of the specified pixel in this <see cref="Bitmap"/>.</summary>
    public void SetPixel(int x, int y, Color color)
    {
        if (NativeBitmap is null)
        {
            throw new ObjectDisposedException(nameof(Bitmap));
        }

        InvalidateCachedImage();
        NativeBitmap.SetPixel(x, y, color.ToSKColor());
    }

    /// <summary>Sets the resolution for this <see cref="Bitmap"/>.</summary>
    public void SetResolution(float xDpi, float yDpi)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(xDpi);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(yDpi);
        DpiXValue = xDpi;
        DpiYValue = yDpi;
    }

    /// <summary>Makes the default transparent color transparent for this <see cref="Bitmap"/>.</summary>
    public void MakeTransparent()
    {
        if (NativeBitmap is null)
        {
            throw new ObjectDisposedException(nameof(Bitmap));
        }

        Color key = NativeBitmap.Width > 0 && NativeBitmap.Height > 0
            ? GetPixel(0, NativeBitmap.Height - 1)
            : Color.LightGray;
        MakeTransparent(key);
    }

    /// <summary>Makes the specified color transparent for this <see cref="Bitmap"/>.</summary>
    public void MakeTransparent(Color transparentColor)
    {
        SKBitmap bmp = NativeBitmap ?? throw new ObjectDisposedException(nameof(Bitmap));

        InvalidateCachedImage();
        var target = transparentColor.ToSKColor();
        if (BitConverter.IsLittleEndian
            && bmp.ColorType == SKColorType.Bgra8888
            && bmp.AlphaType == SKAlphaType.Premul)
        {
            MakeTransparentPremulBgra(bmp, target);
            return;
        }

        MakeTransparentFallback(bmp, target);
    }

    private static void MakeTransparentPremulBgra(SKBitmap bmp, SKColor target)
    {
        uint targetRgb = ((uint)target.Red << 16) | ((uint)target.Green << 8) | target.Blue;
        int width = bmp.Width;
        int height = bmp.Height;
        int strideUints = bmp.RowBytes >> 2;

        ParallelScanlineHelper.ForRowBands(0, height, width, (bandStart, bandEnd) =>
        {
            Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(bmp.GetPixelSpan());
            for (int y = bandStart; y < bandEnd; y++)
            {
                MakeTransparentPremulRow(pixels.Slice(y * strideUints, width), targetRgb, target);
            }
        });
    }

    private static void MakeTransparentPremulRow(Span<uint> row, uint targetRgb, SKColor target)
    {
        for (int x = 0; x < row.Length; x++)
        {
            if (MatchesPremulColorKey(row[x], targetRgb, target))
            {
                row[x] = 0u;
            }
        }
    }

    private static bool MatchesPremulColorKey(uint px, uint targetRgb, SKColor target)
    {
        uint a = px >> 24;
        if (a == 255u)
        {
            return (px & 0x00FF_FFFFu) == targetRgb;
        }

        if (a == 0u)
        {
            return false;
        }

        int ai = (int)a;
        int half = ai >> 1;
        byte r = (byte)Math.Min(255, (((int)((px >> 16) & 0xFFu) * 255) + half) / ai);
        byte g = (byte)Math.Min(255, (((int)((px >> 8) & 0xFFu) * 255) + half) / ai);
        byte b = (byte)Math.Min(255, (((int)(px & 0xFFu) * 255) + half) / ai);
        return r == target.Red && g == target.Green && b == target.Blue;
    }

    private static void MakeTransparentFallback(SKBitmap bmp, SKColor target)
    {
        for (int y = 0; y < bmp.Height; y++)
        {
            for (int x = 0; x < bmp.Width; x++)
            {
                SKColor px = bmp.GetPixel(x, y);
                if (px.Red == target.Red && px.Green == target.Green && px.Blue == target.Blue)
                {
                    bmp.SetPixel(x, y, SKColors.Transparent);
                }
            }
        }
    }

    /// <summary>Creates a <see cref="Bitmap"/> from a Windows handle to an icon.</summary>
    public static Bitmap FromHicon(IntPtr hicon) => GdiHandleInterop.BitmapFromHicon(hicon);

    /// <summary>Creates a <see cref="Bitmap"/> from the specified Windows resource.</summary>
    public static Bitmap FromResource(IntPtr hinstance, string bitmapName)
        => GdiHandleInterop.BitmapFromResource(hinstance, bitmapName);

    /// <summary>Creates a GDI bitmap object from this <see cref="Bitmap"/>.</summary>
    public IntPtr GetHbitmap() => GetHbitmap(Color.LightGray);

    /// <summary>Creates a GDI bitmap object from this <see cref="Bitmap"/>.</summary>
    public IntPtr GetHbitmap(Color background)
    {
        SKBitmap bmp = NativeBitmap ?? throw new ObjectDisposedException(nameof(Bitmap));
        return GdiHandleInterop.CreateHbitmap(bmp, background);
    }

    /// <summary>Returns the handle to an icon.</summary>
    public IntPtr GetHicon()
    {
        SKBitmap bmp = NativeBitmap ?? throw new ObjectDisposedException(nameof(Bitmap));
        return GdiHandleInterop.CreateHicon(bmp);
    }

    /// <summary>Locks a <see cref="Bitmap"/> into system memory.</summary>
    public BitmapData LockBits(Rectangle rect, ImageLockMode flags, PixelFormat format)
        => LockBits(rect, flags, format, new BitmapData());

    /// <summary>Locks a <see cref="Bitmap"/> into system memory.</summary>
    public BitmapData LockBits(Rectangle rect, ImageLockMode flags, PixelFormat format, BitmapData bitmapData)
    {
        SKBitmap bmp = NativeBitmap ?? throw new ObjectDisposedException(nameof(Bitmap));
        ArgumentNullException.ThrowIfNull(bitmapData);
        BitmapData locked = BitmapPixelLockHelper.Lock(bmp, rect, flags, format, bitmapData, out ActiveBitmapLock? activeLock);
        if (activeLock.HasValue)
        {
            (_activeLocks ??= []).Add(activeLock.Value);
        }

        return locked;
    }

    /// <summary>Unlocks this <see cref="Bitmap"/> from system memory.</summary>
    public void UnlockBits(BitmapData bitmapdata)
    {
        ArgumentNullException.ThrowIfNull(bitmapdata);
        if (_activeLocks is { Count: > 0 } locks && NativeBitmap is { } bmp)
        {
            for (int i = locks.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(locks[i].Data, bitmapdata))
                {
                    ActiveBitmapLock entry = locks[i];
                    locks.RemoveAt(i);
                    BitmapPixelLockHelper.Unlock(bmp, in entry);
                    break;
                }
            }
        }

        InvalidateCachedImage();
        NativeBitmap?.NotifyPixelsChanged();
    }

    /// <summary>Applies the specified effect to this bitmap.</summary>
    public void ApplyEffect(Effect effect, Rectangle area = default)
    {
        SKBitmap bmp = NativeBitmap ?? throw new ObjectDisposedException(nameof(Bitmap));
        ArgumentNullException.ThrowIfNull(effect);
        InvalidateCachedImage();
        effect.ApplyTo(bmp, area);
    }

    /// <summary>Converts this <see cref="Bitmap"/> to the specified <see cref="PixelFormat"/>.</summary>
    public void ConvertFormat(PixelFormat format)
        => ConvertFormat(format, default, default, null, 0f);

    /// <summary>Converts this <see cref="Bitmap"/> to the specified <see cref="PixelFormat"/> using the specified dithering and palette options.</summary>
    public void ConvertFormat(
        PixelFormat format,
        DitherType ditherType,
        PaletteType paletteType,
        ColorPalette? palette,
        float alphaThresholdPercent)
    {
        SKBitmap bmp = NativeBitmap ?? throw new ObjectDisposedException(nameof(Bitmap));
        InvalidateCachedImage();

        SKColorType targetColorType = format switch
        {
            PixelFormat.Format16bppRgb565 => SKColorType.Rgb565,
            PixelFormat.Format32bppRgb => SKColorType.Bgra8888,
            PixelFormat.Format32bppPArgb => SKColorType.Bgra8888,
            PixelFormat.Format32bppArgb => SKColorType.Bgra8888,
            _ => bmp.ColorType,
        };

        SKAlphaType targetAlphaType = format switch
        {
            PixelFormat.Format24bppRgb or PixelFormat.Format32bppRgb or PixelFormat.Format16bppRgb555 or PixelFormat.Format16bppRgb565 => SKAlphaType.Opaque,
            PixelFormat.Format32bppPArgb => SKAlphaType.Premul,
            _ => SKAlphaType.Unpremul,
        };

        var converted = new SKBitmap(bmp.Width, bmp.Height, targetColorType, targetAlphaType);
        using (var canvas = new SKCanvas(converted))
        {
            canvas.DrawBitmap(bmp, 0, 0);
        }

        if (palette is not null && palette.Entries.Length > 0)
        {
            Palette = palette;
            QuantizeToPalette(converted, palette.Entries, alphaThresholdPercent);
        }

        NativeBitmap = converted;
        bmp.Dispose();
    }

    private static void QuantizeToPalette(SKBitmap bmp, Color[] entries, float alphaThresholdPercent)
    {
        byte alphaThreshold = (byte)Math.Clamp((int)MathF.Round(alphaThresholdPercent * 2.55f), 0, 255);

        if (BitConverter.IsLittleEndian && bmp.ColorType == SKColorType.Bgra8888)
        {
            QuantizeBgraToPalette(bmp, entries, alphaThreshold);
            return;
        }

        QuantizeFallbackToPalette(bmp, entries, alphaThreshold);
    }

    private static void QuantizeBgraToPalette(SKBitmap bmp, Color[] entries, byte alphaThreshold)
    {
        int width = bmp.Width;
        int height = bmp.Height;
        int strideUints = bmp.RowBytes >> 2;
        bool isPremul = bmp.AlphaType == SKAlphaType.Premul;

        ParallelScanlineHelper.ForRowBands(0, height, width, (bandStart, bandEnd) =>
        {
            Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(bmp.GetPixelSpan());
            for (int y = bandStart; y < bandEnd; y++)
            {
                Span<uint> row = pixels.Slice(y * strideUints, width);
                for (int x = 0; x < width; x++)
                {
                    row[x] = QuantizeBgraPixel(row[x], entries, alphaThreshold, isPremul);
                }
            }
        });
    }

    private static uint QuantizeBgraPixel(uint px, Color[] entries, byte alphaThreshold, bool isPremul)
    {
        byte a = (byte)(px >> 24);
        if (a < alphaThreshold)
        {
            return 0u;
        }

        byte r = (byte)(px >> 16);
        byte g = (byte)(px >> 8);
        byte b = (byte)px;
        if (isPremul && a is > 0 and < 255)
        {
            int half = a >> 1;
            r = (byte)Math.Min(255, ((r * 255) + half) / a);
            g = (byte)Math.Min(255, ((g * 255) + half) / a);
            b = (byte)Math.Min(255, ((b * 255) + half) / a);
        }

        Color best = FindNearestPaletteColor(entries, r, g, b);
        return PackBgra(best, isPremul);
    }

    private static void QuantizeFallbackToPalette(SKBitmap bmp, Color[] entries, byte alphaThreshold)
    {
        int width = bmp.Width;
        int height = bmp.Height;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                SKColor src = bmp.GetPixel(x, y);
                SKColor quantized = src.Alpha < alphaThreshold
                    ? SKColors.Transparent
                    : FindNearestPaletteColor(entries, src.Red, src.Green, src.Blue).ToSKColor();
                bmp.SetPixel(x, y, quantized);
            }
        }
    }

    private static Color FindNearestPaletteColor(Color[] entries, byte r, byte g, byte b)
    {
        Color best = entries[0];
        int bestDist = int.MaxValue;
        for (int i = 0; i < entries.Length; i++)
        {
            Color c = entries[i];
            int dr = r - c.R;
            int dg = g - c.G;
            int db = b - c.B;
            int dist = (dr * dr) + (dg * dg) + (db * db);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = c;
            }
        }

        return best;
    }

    private static uint PackBgra(Color c, bool premul)
    {
        if (!premul || c.A == 255)
        {
            return ((uint)c.A << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;
        }

        if (c.A == 0)
        {
            return 0u;
        }

        uint pr = (uint)(((c.R * c.A) + 127) / 255);
        uint pg = (uint)(((c.G * c.A) + 127) / 255);
        uint pb = (uint)(((c.B * c.A) + 127) / 255);
        return ((uint)c.A << 24) | (pr << 16) | (pg << 8) | pb;
    }

    /// <summary>Creates a copy of the section of this <see cref="Bitmap"/> defined with a specified <see cref="PixelFormat"/> enumeration.</summary>
    public Bitmap Clone(Rectangle rect, PixelFormat format)
    {
        SKBitmap bmp = NativeBitmap ?? throw new ObjectDisposedException(nameof(Bitmap));
        SKBitmap subset = NativeBitmapBufferPool.CreateBitmap(rect.Width, rect.Height);
        using var canvas = new SKCanvas(subset);
        canvas.DrawBitmap(bmp, new SKRect(rect.Left, rect.Top, rect.Right, rect.Bottom), new SKRect(0, 0, rect.Width, rect.Height));
        return new Bitmap(subset)
        {
            DpiXValue = DpiXValue,
            DpiYValue = DpiYValue,
        };
    }

    /// <summary>Creates a copy of the section of this <see cref="Bitmap"/> defined with a specified <see cref="PixelFormat"/> enumeration.</summary>
    public Bitmap Clone(RectangleF rect, PixelFormat format)
        => Clone(Rectangle.Round(rect), format);

    /// <inheritdoc/>
    public override object Clone()
    {
        SKBitmap bmp = NativeBitmap ?? throw new ObjectDisposedException(nameof(Bitmap));
        var clone = new Bitmap(SkiaBitmapCopy.Copy(bmp));
        CopyMetadataAndFramesTo(clone);
        return clone;
    }

    internal SKBitmap GetSKBitmap()
    {
        InvalidateCachedImage();
        return NativeBitmap ?? throw new ObjectDisposedException(nameof(Bitmap));
    }
}
