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
    public int[] PropertyIdList => [];

    /// <summary>Gets all the property items (pieces of metadata) stored in this <see cref="Image"/>.</summary>
    public PropertyItem[] PropertyItems => [];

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
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(format);
        if (NativeBitmap is null)
        {
            throw new InvalidOperationException("No image data available.");
        }

        SKEncodedImageFormat skFormat = ToSKEncodedImageFormat(format);
        using SKData data = NativeBitmap.Encode(skFormat, DefaultEncodeQuality)
            ?? NativeBitmap.Encode(SKEncodedImageFormat.Png, DefaultEncodeQuality);
        data.SaveTo(stream);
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
