using System.ComponentModel;
using System.Drawing.Imaging;
using System.Drawing.Internals;
using System.Runtime.Serialization;
using SkiaSharp;

namespace System.Drawing;

/// <summary>
/// An abstract base class that provides functionality for the <see cref="Bitmap"/> and metafile descended classes.
/// </summary>
[Serializable]
[TypeConverter(typeof(ImageConverter))]
public abstract class Image : MarshalByRefObject, ICloneable, IDisposable, ISerializable
{
    private const int DefaultEncodeQuality = 100;

    /// <summary>Provides a callback method for determining when the <see cref="GetThumbnailImage"/> method should prematurely cancel execution.</summary>
    public delegate bool GetThumbnailImageAbort();

    internal Image()
    {
        (float dpiX, float dpiY) = SystemDisplayDpi.GetDisplayDpi();
        DpiXValue = dpiX;
        DpiYValue = dpiY;
    }

    private SKImage? _cachedImage;
    private Dictionary<int, PropertyItem>? _propertyItems;

    internal SKBitmap? NativeBitmap { get; set; }
    internal SKPicture? NativePicture { get; set; }
    internal int PictureWidth { get; set; }
    internal int PictureHeight { get; set; }

    internal SKImage? GetCachedSKImage()
    {
        if (_cachedImage is not null)
        {
            return _cachedImage;
        }

        if (NativeBitmap is { } bmp)
        {
            _cachedImage = SKImage.FromBitmap(bmp);
        }

        return _cachedImage;
    }

    internal void InvalidateCachedImage()
    {
        _cachedImage?.Dispose();
        _cachedImage = null;
    }

    internal float DpiXValue { get; set; }
    internal float DpiYValue { get; set; }

    /// <summary>Gets or sets an object that provides additional data about the image.</summary>
    public object? Tag { get; set; }

    /// <summary>Gets the width and height of this image.</summary>
    public SizeF PhysicalDimension => new(Width, Height);

    /// <summary>Gets the width, in pixels, of this <see cref="Image"/>.</summary>
    public int Width => NativeBitmap?.Width ?? PictureWidth;

    /// <summary>Gets the height, in pixels, of this <see cref="Image"/>.</summary>
    public int Height => NativeBitmap?.Height ?? PictureHeight;

    /// <summary>Gets the width and height, in pixels, of this image.</summary>
    public Size Size => new(Width, Height);

    /// <summary>Gets the pixel format for this <see cref="Image"/>.</summary>
    public PixelFormat PixelFormat => PixelFormat.Format32bppArgb;

    /// <summary>Gets the horizontal resolution, in pixels per inch, of this <see cref="Image"/>.</summary>
    public float HorizontalResolution => DpiXValue;

    /// <summary>Gets the vertical resolution, in pixels per inch, of this <see cref="Image"/>.</summary>
    public float VerticalResolution => DpiYValue;

    /// <summary>Gets attribute flags for the pixel data of this <see cref="Image"/>.</summary>
    public int Flags => (int)(ImageFlags.HasAlpha | ImageFlags.ColorSpaceRgb);

    /// <summary>Gets the file format of this <see cref="Image"/>.</summary>
    public ImageFormat RawFormat => ImageFormat.MemoryBmp;

    /// <summary>Gets IDs of the property items stored in this <see cref="Image"/>.</summary>
    public int[] PropertyIdList => _propertyItems is null ? [] : [.. _propertyItems.Keys];

    /// <summary>Gets all the property items (pieces of metadata) stored in this <see cref="Image"/>.</summary>
    public PropertyItem[] PropertyItems => _propertyItems is null ? [] : [.. _propertyItems.Values];

    /// <summary>Gets or sets the color palette used for this <see cref="Image"/>.</summary>
    public ColorPalette Palette { get; set; } = new([]);

    /// <summary>Gets an array of GUIDs that represent the dimensions of frames within this <see cref="Image"/>.</summary>
    public Guid[] FrameDimensionsList => [FrameDimension.Page.Guid];

    /// <summary>Creates an <see cref="Image"/> from the specified file.</summary>
    public static Image FromFile(string filename) => new Bitmap(filename);

    /// <summary>Creates an <see cref="Image"/> from the specified file using embedded color management information in that file.</summary>
    public static Image FromFile(string filename, bool useEmbeddedColorManagement) => new Bitmap(filename, useEmbeddedColorManagement);

    /// <summary>Creates an <see cref="Image"/> from the specified data stream.</summary>
    public static Image FromStream(Stream stream) => new Bitmap(stream);

    /// <summary>Creates an <see cref="Image"/> from the specified data stream, optionally using embedded color management information in that stream.</summary>
    public static Image FromStream(Stream stream, bool useEmbeddedColorManagement) => new Bitmap(stream, useEmbeddedColorManagement);

    /// <summary>Creates an <see cref="Image"/> from the specified data stream, optionally using embedded color management information and validating the image data.</summary>
    public static Image FromStream(Stream stream, bool useEmbeddedColorManagement, bool validateImageData) => new Bitmap(stream, useEmbeddedColorManagement);

    /// <summary>Saves this <see cref="Image"/> to the specified file.</summary>
    public void Save(string filename) => Save(filename, ImageFormat.Png);

    /// <summary>Saves this <see cref="Image"/> to the specified file in the specified format.</summary>
    public void Save(string filename, ImageFormat format)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filename);
        ArgumentNullException.ThrowIfNull(format);
        using FileStream fs = File.Create(filename);
        Save(fs, format);
    }

    /// <summary>Saves this image to the specified stream in the specified format.</summary>
    public void Save(Stream stream, ImageFormat format)
    {
        SaveCore(stream, ToSKEncodedImageFormat(format), DefaultEncodeQuality);
    }

    /// <summary>Saves this <see cref="Image"/> to the specified file, with the specified encoder and image-encoder parameters.</summary>
    public void Save(string filename, ImageCodecInfo encoder, EncoderParameters? encoderParams)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filename);
        ArgumentNullException.ThrowIfNull(encoder);
        using FileStream fs = File.Create(filename);
        Save(fs, encoder, encoderParams);
    }

    /// <summary>Saves this image to the specified stream, with the specified encoder and image-encoder parameters.</summary>
    public void Save(Stream stream, ImageCodecInfo encoder, EncoderParameters? encoderParams)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(encoder);
        int quality = ExtractQuality(encoderParams);
        SaveCore(stream, ToSKEncodedImageFormat(encoder), quality);
    }

    /// <summary>Adds a frame to the file or stream specified in a previous call to the <see cref="Save(string, ImageCodecInfo, EncoderParameters?)"/> method.</summary>
    public void SaveAdd(EncoderParameters? encoderParams)
    {
    }

    /// <summary>Adds a frame to the file or stream specified in a previous call to the <see cref="Save(string, ImageCodecInfo, EncoderParameters?)"/> method.</summary>
    public void SaveAdd(Image image, EncoderParameters? encoderParams)
    {
        ArgumentNullException.ThrowIfNull(image);
    }

    /// <summary>Creates a <see cref="Bitmap"/> from a handle to a GDI bitmap.</summary>
    public static Bitmap FromHbitmap(IntPtr hbitmap) => FromHbitmap(hbitmap, IntPtr.Zero);

    /// <summary>Creates a <see cref="Bitmap"/> from a handle to a GDI bitmap and a handle to a GDI palette.</summary>
    public static Bitmap FromHbitmap(IntPtr hbitmap, IntPtr hpalette)
        => GdiHandleInterop.BitmapFromHbitmap(hbitmap, hpalette);

    /// <summary>Gets the bounds of the image in the specified unit.</summary>
    public RectangleF GetBounds(ref GraphicsUnit pageUnit)
    {
        pageUnit = GraphicsUnit.Pixel;
        return new RectangleF(0f, 0f, Width, Height);
    }

    /// <summary>Returns information about the parameters supported by the specified image encoder.</summary>
    public EncoderParameters GetEncoderParameterList(Guid encoder) => new(0);

    /// <summary>Returns the number of frames of the specified dimension.</summary>
    public int GetFrameCount(FrameDimension dimension)
    {
        ArgumentNullException.ThrowIfNull(dimension);
        return 1;
    }

    /// <summary>Selects the frame specified by the dimension and index.</summary>
    public int SelectActiveFrame(FrameDimension dimension, int frameIndex)
    {
        ArgumentNullException.ThrowIfNull(dimension);
        if (frameIndex != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(frameIndex));
        }

        return 0;
    }

    /// <summary>Gets the specified property item from this <see cref="Image"/>.</summary>
    public PropertyItem GetPropertyItem(int propid)
    {
        if (_propertyItems is not null && _propertyItems.TryGetValue(propid, out PropertyItem? item))
        {
            return item;
        }

        throw new ArgumentException($"Property item {propid} was not found.", nameof(propid));
    }

    /// <summary>Stores a property item (piece of metadata) in this <see cref="Image"/>.</summary>
    public void SetPropertyItem(PropertyItem propitem)
    {
        ArgumentNullException.ThrowIfNull(propitem);
        _propertyItems ??= new Dictionary<int, PropertyItem>();
        _propertyItems[propitem.Id] = propitem;
    }

    /// <summary>Removes the specified property item from this <see cref="Image"/>.</summary>
    public void RemovePropertyItem(int propid)
    {
        if (_propertyItems is null || !_propertyItems.Remove(propid))
        {
            throw new ArgumentException($"Property item {propid} was not found.", nameof(propid));
        }
    }

    internal static SKData EncodeFastPng(SKBitmap bitmap)
    {
        using SKPixmap? pixmap = bitmap.PeekPixels();
        if (pixmap is not null)
        {
            SKData? fast = pixmap.Encode(new SKPngEncoderOptions(SKPngEncoderFilterFlags.Sub, zLibLevel: 1));
            if (fast is not null)
            {
                return fast;
            }
        }

        return bitmap.Encode(SKEncodedImageFormat.Png, DefaultEncodeQuality);
    }

    private void SaveCore(Stream stream, SKEncodedImageFormat skFormat, int quality)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (NativeBitmap is null)
        {
            throw new InvalidOperationException("No image data available.");
        }

        if (skFormat == SKEncodedImageFormat.Png)
        {
            using SKData pngData = EncodeFastPng(NativeBitmap);
            pngData.SaveTo(stream);
            return;
        }

        int clampedQuality = Math.Clamp(quality, 1, 100);
        using SKData data = NativeBitmap.Encode(skFormat, clampedQuality)
            ?? EncodeFastPng(NativeBitmap);
        data.SaveTo(stream);
    }

    private static int ExtractQuality(EncoderParameters? encoderParams)
    {
        if (encoderParams?.Param is null)
        {
            return DefaultEncodeQuality;
        }

        foreach (EncoderParameter? p in encoderParams.Param)
        {
            if (p is not null && p.Encoder.Guid == Encoder.Quality.Guid && p.TryGetIntValue() is int q)
            {
                return Math.Clamp(q, 1, 100);
            }
        }

        return DefaultEncodeQuality;
    }

    private static SKEncodedImageFormat ToSKEncodedImageFormat(ImageCodecInfo encoder)
    {
        if (encoder.FormatID == ImageFormat.Jpeg.Guid ||
            string.Equals(encoder.MimeType, "image/jpeg", StringComparison.OrdinalIgnoreCase))
        {
            return SKEncodedImageFormat.Jpeg;
        }

        if (encoder.FormatID == ImageFormat.Gif.Guid ||
            string.Equals(encoder.MimeType, "image/gif", StringComparison.OrdinalIgnoreCase))
        {
            return SKEncodedImageFormat.Gif;
        }

        if (encoder.FormatID == ImageFormat.Bmp.Guid ||
            string.Equals(encoder.MimeType, "image/bmp", StringComparison.OrdinalIgnoreCase))
        {
            return SKEncodedImageFormat.Bmp;
        }

        if (encoder.FormatID == ImageFormat.Webp.Guid ||
            string.Equals(encoder.MimeType, "image/webp", StringComparison.OrdinalIgnoreCase))
        {
            return SKEncodedImageFormat.Webp;
        }

        if (encoder.FormatID == ImageFormat.Icon.Guid ||
            string.Equals(encoder.MimeType, "image/x-icon", StringComparison.OrdinalIgnoreCase))
        {
            return SKEncodedImageFormat.Ico;
        }

        return SKEncodedImageFormat.Png;
    }

    /// <summary>Returns a thumbnail for this <see cref="Image"/>.</summary>
    public Image GetThumbnailImage(int thumbWidth, int thumbHeight, GetThumbnailImageAbort? callback, IntPtr callbackData)
        => new Bitmap(this, thumbWidth, thumbHeight);

    /// <summary>Rotates, flips, or rotates and flips the <see cref="Image"/>.</summary>
    public void RotateFlip(RotateFlipType rotateFlipType)
    {
        if (NativeBitmap is null || rotateFlipType == RotateFlipType.RotateNoneFlipNone)
        {
            return;
        }

        int rot = (int)rotateFlipType & 3;
        bool flipX = ((int)rotateFlipType & 4) != 0;
        int srcW = NativeBitmap.Width;
        int srcH = NativeBitmap.Height;
        int dstW = (rot % 2 == 1) ? srcH : srcW;
        int dstH = (rot % 2 == 1) ? srcW : srcH;

        var target = new SKBitmap(dstW, dstH, NativeBitmap.ColorType, NativeBitmap.AlphaType);
        using (var canvas = new SKCanvas(target))
        {
            canvas.Translate(dstW * 0.5f, dstH * 0.5f);
            if (flipX)
            {
                canvas.Scale(-1f, 1f);
            }

            if (rot != 0)
            {
                canvas.RotateDegrees(rot * 90f);
            }

            canvas.Translate(-srcW * 0.5f, -srcH * 0.5f);
            canvas.DrawBitmap(NativeBitmap, 0, 0);
        }

        InvalidateCachedImage();
        NativeBitmap.Dispose();
        NativeBitmap = target;
    }

    public static bool IsExtendedPixelFormat(PixelFormat pixfmt) => (pixfmt & PixelFormat.Extended) != 0;
    public static bool IsCanonicalPixelFormat(PixelFormat pixfmt) => (pixfmt & PixelFormat.Canonical) != 0;
    public static bool IsAlphaPixelFormat(PixelFormat pixfmt) => (pixfmt & PixelFormat.Alpha) != 0;
    public static int GetPixelFormatSize(PixelFormat pixfmt) => ((int)pixfmt >> 8) & 0xFF;

    /// <inheritdoc/>
    public abstract object Clone();

    /// <inheritdoc/>
    void ISerializable.GetObjectData(SerializationInfo info, StreamingContext context)
    {
        ArgumentNullException.ThrowIfNull(info);
        using var ms = new MemoryStream();
        Save(ms, ImageFormat.Png);
        info.AddValue("Data", ms.ToArray(), typeof(byte[]));
    }

    /// <summary>Releases all resources used by this <see cref="Image"/>.</summary>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Releases the unmanaged resources used by the <see cref="Image"/> and optionally releases the managed resources.</summary>
    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            InvalidateCachedImage();
            NativeBitmap?.Dispose();
            NativeBitmap = null;
            NativePicture?.Dispose();
            NativePicture = null;
        }
    }

    /// <summary>Allows an object to try to free resources before it is reclaimed by garbage collection.</summary>
    ~Image() => Dispose(false);

    private static SKEncodedImageFormat ToSKEncodedImageFormat(ImageFormat format)
    {
        if (format.Equals(ImageFormat.Jpeg))
        {
            return SKEncodedImageFormat.Jpeg;
        }

        if (format.Equals(ImageFormat.Gif))
        {
            return SKEncodedImageFormat.Gif;
        }

        if (format.Equals(ImageFormat.Bmp) || format.Equals(ImageFormat.MemoryBmp))
        {
            return SKEncodedImageFormat.Bmp;
        }

        if (format.Equals(ImageFormat.Webp))
        {
            return SKEncodedImageFormat.Webp;
        }

        if (format.Equals(ImageFormat.Icon))
        {
            return SKEncodedImageFormat.Ico;
        }

        return SKEncodedImageFormat.Png;
    }
}
