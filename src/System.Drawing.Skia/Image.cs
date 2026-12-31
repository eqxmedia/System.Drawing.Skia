using System.Buffers.Binary;
using System.ComponentModel;
using System.Drawing.Imaging;
using System.Drawing.Internals;
using System.Runtime.InteropServices;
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
    private const int PropertyTagFrameDelay = 0x5100;
    private const int PropertyTagLoopCount = 0x5101;
    private const short PropertyTypeShort = 3;
    private const short PropertyTypeLong = 4;

    /// <summary>Provides a callback method for determining when the <see cref="GetThumbnailImage"/> method should prematurely cancel execution.</summary>
    public delegate bool GetThumbnailImageAbort();

    private SKImage? _cachedImage;
    private bool _cachedImageIsOpaque;
    private bool _hasKnownOpacity;
    private bool _knownBitmapIsOpaque;
    private Dictionary<int, PropertyItem>? _propertyItems;
    private SKBitmap[]? _frames;
    private int[]? _frameDurationsMs;
    private int _activeFrameIndex;
    private Guid _frameDimensionGuid = FrameDimension.Time.Guid;
    private ImageFormat _rawFormat = ImageFormat.MemoryBmp;
    private MultiFrameSaveSession? _multiFrameSession;

    private protected Image()
    {
        (float dpiX, float dpiY) = SystemDisplayDpi.GetDisplayDpi();
        DpiXValue = dpiX;
        DpiYValue = dpiY;
    }

    /// <summary>Initializes a new instance of the <see cref="Image"/> class with serialized data.</summary>
    protected Image(SerializationInfo info, StreamingContext context)
        : this()
    {
        ArgumentNullException.ThrowIfNull(info);
    }

    internal SKBitmap? NativeBitmap { get; set; }
    internal SKPicture? NativePicture { get; set; }
    internal int PictureWidth { get; set; }
    internal int PictureHeight { get; set; }

    internal bool CanAnimateInternal
        => _frames is { Length: > 1 } && _frameDimensionGuid == FrameDimension.Time.Guid;

    internal int FrameCountInternal => _frames?.Length ?? 1;

    internal int ActiveFrameIndexInternal => _activeFrameIndex;

    internal int GetFrameDurationMs(int frameIndex)
    {
        if (_frameDurationsMs is not null && (uint)frameIndex < (uint)_frameDurationsMs.Length)
        {
            return Math.Max(10, _frameDurationsMs[frameIndex]);
        }

        return 100;
    }

    internal void ApplyDecodedResult(DecodedImageResult decoded)
    {
        NativeBitmap = decoded.PrimaryBitmap;
        _frames = decoded.Frames;
        _frameDurationsMs = decoded.FrameDurationsMs;
        _activeFrameIndex = 0;
        _frameDimensionGuid = decoded.FrameDimensionGuid;
        _rawFormat = decoded.RawFormat;
        if (decoded.DpiX is float dpiX && decoded.DpiY is float dpiY)
        {
            DpiXValue = dpiX;
            DpiYValue = dpiY;
        }

        if (decoded.FrameDurationsMs is { Length: > 1 } durations)
        {
            var delayBytes = new byte[durations.Length * 4];
            for (int i = 0; i < durations.Length; i++)
            {
                uint centiseconds = (uint)Math.Max(1, (durations[i] + 5) / 10);
                BinaryPrimitives.WriteUInt32LittleEndian(delayBytes.AsSpan(i * 4, 4), centiseconds);
            }

            SetPropertyItem(new PropertyItem
            {
                Id = PropertyTagFrameDelay,
                Len = delayBytes.Length,
                Type = PropertyTypeLong,
                Value = delayBytes,
            });

            var loopBytes = new byte[2];
            BinaryPrimitives.WriteUInt16LittleEndian(loopBytes, (ushort)Math.Max((short)0, decoded.LoopCount));
            SetPropertyItem(new PropertyItem
            {
                Id = PropertyTagLoopCount,
                Len = 2,
                Type = PropertyTypeShort,
                Value = loopBytes,
            });
        }
    }

    internal void CopyMetadataAndFramesTo(Image target)
    {
        target.DpiXValue = DpiXValue;
        target.DpiYValue = DpiYValue;
        target._rawFormat = _rawFormat;
        target._frameDimensionGuid = _frameDimensionGuid;
        target._activeFrameIndex = _activeFrameIndex;

        if (_frames is { Length: > 1 })
        {
            var clonedFrames = new SKBitmap[_frames.Length];
            for (int i = 0; i < _frames.Length; i++)
            {
                clonedFrames[i] = i == _activeFrameIndex && target.NativeBitmap is not null
                    ? target.NativeBitmap
                    : SkiaBitmapCopy.Copy(_frames[i]);
            }

            target._frames = clonedFrames;
            target._frameDurationsMs = _frameDurationsMs is not null ? (int[])_frameDurationsMs.Clone() : null;
        }

        if (_propertyItems is not null)
        {
            target._propertyItems = new Dictionary<int, PropertyItem>(_propertyItems.Count);
            foreach (KeyValuePair<int, PropertyItem> kv in _propertyItems)
            {
                target._propertyItems[kv.Key] = new PropertyItem
                {
                    Id = kv.Value.Id,
                    Len = kv.Value.Len,
                    Type = kv.Value.Type,
                    Value = kv.Value.Value is not null ? (byte[])kv.Value.Value.Clone() : null,
                };
            }
        }
    }

    internal bool IsCachedImageOpaque => _cachedImageIsOpaque;

    internal bool IsBitmapGuaranteedOpaque()
    {
        if (_cachedImage is not null)
        {
            return _cachedImageIsOpaque;
        }

        if (_hasKnownOpacity)
        {
            return _knownBitmapIsOpaque;
        }

        if (NativeBitmap is not { } bmp)
        {
            return false;
        }

        _knownBitmapIsOpaque = ComputeBitmapIsOpaque(bmp);
        _hasKnownOpacity = true;
        return _knownBitmapIsOpaque;
    }

    internal SKImage? GetCachedSKImage()
    {
        if (_cachedImage is not null)
        {
            return _cachedImage;
        }

        if (NativeBitmap is { } bmp)
        {
            bool opaque = _hasKnownOpacity ? _knownBitmapIsOpaque : ComputeBitmapIsOpaque(bmp);
            _knownBitmapIsOpaque = opaque;
            _hasKnownOpacity = true;
            _cachedImage = SKImage.FromBitmap(bmp);
            _cachedImageIsOpaque = opaque;
        }

        return _cachedImage;
    }

    internal void InvalidateCachedImage()
    {
        _cachedImage?.Dispose();
        _cachedImage = null;
        _cachedImageIsOpaque = false;
        _hasKnownOpacity = false;
        _knownBitmapIsOpaque = false;
    }

    private static bool ComputeBitmapIsOpaque(SKBitmap bmp)
    {
        if (bmp.AlphaType == SKAlphaType.Opaque)
        {
            return true;
        }

        if (!BitConverter.IsLittleEndian
            || bmp.ColorType is not (SKColorType.Bgra8888 or SKColorType.Rgba8888)
            || bmp.RowBytes != bmp.Width * 4)
        {
            return false;
        }

        ReadOnlySpan<uint> pixels = MemoryMarshal.Cast<byte, uint>(bmp.GetPixelSpan());
        for (int i = 0; i < pixels.Length; i++)
        {
            if (pixels[i] < 0xFF000000u)
            {
                return false;
            }
        }

        return pixels.Length > 0;
    }

    internal float DpiXValue { get; set; }
    internal float DpiYValue { get; set; }

    internal virtual SizeF GetPhysicalDimension() => new(Width, Height);

    /// <summary>Gets or sets an object that provides additional data about the image.</summary>
    public object? Tag { get; set; }

    /// <summary>Gets the width and height of this image.</summary>
    public SizeF PhysicalDimension => GetPhysicalDimension();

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
    public ImageFormat RawFormat
    {
        get => _rawFormat;
        internal set => _rawFormat = value;
    }

    /// <summary>Gets IDs of the property items stored in this <see cref="Image"/>.</summary>
    public int[] PropertyIdList => _propertyItems is null ? [] : [.. _propertyItems.Keys];

    /// <summary>Gets all the property items (pieces of metadata) stored in this <see cref="Image"/>.</summary>
    public PropertyItem[] PropertyItems => _propertyItems is null ? [] : [.. _propertyItems.Values];

    /// <summary>Gets or sets the color palette used for this <see cref="Image"/>.</summary>
    public ColorPalette Palette { get; set; } = new([]);

    /// <summary>Gets an array of GUIDs that represent the dimensions of frames within this <see cref="Image"/>.</summary>
    public Guid[] FrameDimensionsList => [_frameDimensionGuid];

    /// <summary>Creates an <see cref="Image"/> from the specified file.</summary>
    public static Image FromFile(string filename) => FromFile(filename, useEmbeddedColorManagement: false);

    /// <summary>Creates an <see cref="Image"/> from the specified file using embedded color management information in that file.</summary>
    public static Image FromFile(string filename, bool useEmbeddedColorManagement)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filename);
        if (MetafileRecordEngine.IsMetafileFile(filename))
        {
            return new Metafile(filename);
        }

        return new Bitmap(filename, useEmbeddedColorManagement);
    }

    /// <summary>Creates an <see cref="Image"/> from the specified data stream.</summary>
    public static Image FromStream(Stream stream) => FromStream(stream, useEmbeddedColorManagement: false, validateImageData: true);

    /// <summary>Creates an <see cref="Image"/> from the specified data stream, optionally using embedded color management information in that stream.</summary>
    public static Image FromStream(Stream stream, bool useEmbeddedColorManagement)
        => FromStream(stream, useEmbeddedColorManagement, validateImageData: true);

    /// <summary>Creates an <see cref="Image"/> from the specified data stream, optionally using embedded color management information and validating the image data.</summary>
    public static Image FromStream(Stream stream, bool useEmbeddedColorManagement, bool validateImageData)
    {
        ArgumentNullException.ThrowIfNull(stream);
        return new Bitmap(stream, useEmbeddedColorManagement);
    }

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
        if (format.Equals(ImageFormat.Tiff))
        {
            SaveTiffCore(stream);
            return;
        }

        if (format.Equals(ImageFormat.Emf) || format.Equals(ImageFormat.Wmf))
        {
            SaveMetafileCore(stream);
            return;
        }

        SaveCore(stream, ToSKEncodedImageFormat(format), DefaultEncodeQuality);
    }

    /// <summary>Saves this <see cref="Image"/> to the specified file, with the specified encoder and image-encoder parameters.</summary>
    public void Save(string filename, ImageCodecInfo encoder, EncoderParameters? encoderParams)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filename);
        ArgumentNullException.ThrowIfNull(encoder);
        if (HasEncoderFlag(encoderParams, EncoderValue.MultiFrame))
        {
            FileStream fs = File.Create(filename);
            StartMultiFrameSave(fs, ownsStream: true, encoderParams);
            return;
        }

        using FileStream singleFs = File.Create(filename);
        Save(singleFs, encoder, encoderParams);
    }

    /// <summary>Saves this image to the specified stream, with the specified encoder and image-encoder parameters.</summary>
    public void Save(Stream stream, ImageCodecInfo encoder, EncoderParameters? encoderParams)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(encoder);
        if (HasEncoderFlag(encoderParams, EncoderValue.MultiFrame))
        {
            StartMultiFrameSave(stream, ownsStream: false, encoderParams);
            return;
        }

        if (IsTiffEncoder(encoder))
        {
            bool compress = !HasCompressionFlag(encoderParams, EncoderValue.CompressionNone);
            SKBitmap bmp = EnsureRasterizedBitmap();
            IReadOnlyList<SKBitmap> pages = _frames is { Length: > 1 } && _frameDimensionGuid == FrameDimension.Page.Guid
                ? _frames
                : [bmp];
            MultiFrameImageCodec.WriteTiff(stream, pages, compress, DpiXValue, DpiYValue);
            return;
        }

        int quality = ExtractQuality(encoderParams);
        SaveCore(stream, ToSKEncodedImageFormat(encoder), quality);
    }

    /// <summary>Adds a frame to the file or stream specified in a previous call to the <see cref="Save(string, ImageCodecInfo, EncoderParameters?)"/> method.</summary>
    public void SaveAdd(EncoderParameters? encoderParams)
    {
        if (_multiFrameSession is null)
        {
            throw new InvalidOperationException("SaveAdd requires an active multi-frame Save session started with EncoderValue.MultiFrame.");
        }

        if (HasEncoderFlag(encoderParams, EncoderValue.Flush) || HasEncoderFlag(encoderParams, EncoderValue.LastFrame))
        {
            _multiFrameSession.FlushAndClose();
            _multiFrameSession.Dispose();
            _multiFrameSession = null;
            return;
        }

        if (HasFrameDimensionFlag(encoderParams))
        {
            _multiFrameSession.AddPage(EnsureRasterizedBitmap());
        }
    }

    /// <summary>Adds a frame to the file or stream specified in a previous call to the <see cref="Save(string, ImageCodecInfo, EncoderParameters?)"/> method.</summary>
    public void SaveAdd(Image image, EncoderParameters? encoderParams)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (_multiFrameSession is null)
        {
            throw new InvalidOperationException("SaveAdd requires an active multi-frame Save session started with EncoderValue.MultiFrame.");
        }

        _multiFrameSession.AddPage(image.EnsureRasterizedBitmap());

        if (HasEncoderFlag(encoderParams, EncoderValue.Flush) || HasEncoderFlag(encoderParams, EncoderValue.LastFrame))
        {
            _multiFrameSession.FlushAndClose();
            _multiFrameSession.Dispose();
            _multiFrameSession = null;
        }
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
        if (_frames is { Length: > 1 } && dimension.Guid == _frameDimensionGuid)
        {
            return _frames.Length;
        }

        return 1;
    }

    /// <summary>Selects the frame specified by the dimension and index.</summary>
    public int SelectActiveFrame(FrameDimension dimension, int frameIndex)
    {
        ArgumentNullException.ThrowIfNull(dimension);
        int count = GetFrameCount(dimension);
        if ((uint)frameIndex >= (uint)count)
        {
            throw new ArgumentOutOfRangeException(nameof(frameIndex));
        }

        if (_frames is { Length: > 1 } && dimension.Guid == _frameDimensionGuid && _activeFrameIndex != frameIndex)
        {
            SKBitmap? previous = NativeBitmap;
            bool previousWasSharedFrame = false;
            if (previous is not null)
            {
                for (int i = 0; i < _frames.Length; i++)
                {
                    if (ReferenceEquals(_frames[i], previous))
                    {
                        previousWasSharedFrame = true;
                        break;
                    }
                }
            }

            _activeFrameIndex = frameIndex;
            NativeBitmap = _frames[frameIndex];
            InvalidateCachedImage();

            if (previous is not null && !previousWasSharedFrame)
            {
                previous.Dispose();
            }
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

    internal SKBitmap EnsureRasterizedBitmap()
    {
        if (NativeBitmap is not null)
        {
            return NativeBitmap;
        }

        if (NativePicture is not null)
        {
            int w = Math.Max(1, PictureWidth);
            int h = Math.Max(1, PictureHeight);
            var raster = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
            using (var canvas = new SKCanvas(raster))
            {
                canvas.Clear(SKColors.Transparent);
                canvas.DrawPicture(NativePicture);
            }

            NativeBitmap = raster;
            return raster;
        }

        throw new InvalidOperationException("No image data available.");
    }

    private void StartMultiFrameSave(Stream stream, bool ownsStream, EncoderParameters? encoderParams)
    {
        _multiFrameSession?.Dispose();
        bool compress = !HasCompressionFlag(encoderParams, EncoderValue.CompressionNone);
        _multiFrameSession = new MultiFrameSaveSession(
            stream,
            ownsStream,
            compress,
            DpiXValue,
            DpiYValue,
            EnsureRasterizedBitmap());
    }

    private void SaveTiffCore(Stream stream)
    {
        SKBitmap bmp = EnsureRasterizedBitmap();
        IReadOnlyList<SKBitmap> pages = _frames is { Length: > 1 } && _frameDimensionGuid == FrameDimension.Page.Guid
            ? _frames
            : [bmp];
        MultiFrameImageCodec.WriteTiff(stream, pages, compress: true, DpiXValue, DpiYValue);
    }

    private void SaveMetafileCore(Stream stream)
    {
        SKBitmap bmp = EnsureRasterizedBitmap();
        MetafileRecordEngine.WriteBitmapAsEmf(stream, bmp, DpiXValue, DpiYValue, description: null, comments: null);
    }

    private void SaveCore(Stream stream, SKEncodedImageFormat skFormat, int quality)
    {
        ArgumentNullException.ThrowIfNull(stream);
        SKBitmap bmp = EnsureRasterizedBitmap();

        if (skFormat == SKEncodedImageFormat.Png)
        {
            using SKData pngData = EncodeFastPng(bmp);
            byte[] pngWithDpi = ImageResolutionMetadata.EmbedResolution(pngData.AsSpan(), SKEncodedImageFormat.Png, DpiXValue, DpiYValue);
            stream.Write(pngWithDpi, 0, pngWithDpi.Length);
            return;
        }

        if (skFormat == SKEncodedImageFormat.Bmp)
        {
            MultiFrameImageCodec.WriteBmp(stream, bmp, DpiXValue, DpiYValue);
            return;
        }

        int clampedQuality = Math.Clamp(quality, 1, 100);
        using SKData data = bmp.Encode(skFormat, clampedQuality)
            ?? EncodeFastPng(bmp);
        if (skFormat == SKEncodedImageFormat.Jpeg)
        {
            byte[] encodedWithDpi = ImageResolutionMetadata.EmbedResolution(data.AsSpan(), skFormat, DpiXValue, DpiYValue);
            stream.Write(encodedWithDpi, 0, encodedWithDpi.Length);
            return;
        }

        data.SaveTo(stream);
    }

    private static bool IsTiffEncoder(ImageCodecInfo encoder)
        => encoder.FormatID == ImageFormat.Tiff.Guid
            || string.Equals(encoder.MimeType, "image/tiff", StringComparison.OrdinalIgnoreCase);

    private static bool HasEncoderFlag(EncoderParameters? encoderParams, EncoderValue expected)
    {
        if (encoderParams?.Param is null)
        {
            return false;
        }

        foreach (EncoderParameter? p in encoderParams.Param)
        {
            if (p is not null && p.Encoder.Guid == Encoder.SaveFlag.Guid && p.TryGetIntValue() == (int)expected)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasFrameDimensionFlag(EncoderParameters? encoderParams)
        => HasEncoderFlag(encoderParams, EncoderValue.FrameDimensionPage)
            || HasEncoderFlag(encoderParams, EncoderValue.FrameDimensionTime)
            || HasEncoderFlag(encoderParams, EncoderValue.FrameDimensionResolution);

    private static bool HasCompressionFlag(EncoderParameters? encoderParams, EncoderValue expected)
    {
        if (encoderParams?.Param is null)
        {
            return false;
        }

        foreach (EncoderParameter? p in encoderParams.Param)
        {
            if (p is not null && p.Encoder.Guid == Encoder.Compression.Guid && p.TryGetIntValue() == (int)expected)
            {
                return true;
            }
        }

        return false;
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
        SKBitmap old = NativeBitmap;
        NativeBitmap = target;
        if (_frames is not null && (uint)_activeFrameIndex < (uint)_frames.Length && ReferenceEquals(_frames[_activeFrameIndex], old))
        {
            _frames[_activeFrameIndex] = target;
        }

        old.Dispose();
    }

    public static bool IsExtendedPixelFormat(PixelFormat pixfmt) => ((int)pixfmt & (int)PixelFormat.Extended) != 0;
    public static bool IsCanonicalPixelFormat(PixelFormat pixfmt) => ((int)pixfmt & (int)PixelFormat.Canonical) != 0;
    public static bool IsAlphaPixelFormat(PixelFormat pixfmt) => ((int)pixfmt & (int)PixelFormat.Alpha) != 0;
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
            _multiFrameSession?.Dispose();
            _multiFrameSession = null;
            InvalidateCachedImage();

            SKBitmap? active = NativeBitmap;
            NativeBitmap = null;
            bool activeDisposed = false;
            if (_frames is not null)
            {
                for (int i = 0; i < _frames.Length; i++)
                {
                    if (ReferenceEquals(_frames[i], active))
                    {
                        activeDisposed = true;
                    }

                    _frames[i]?.Dispose();
                }

                _frames = null;
            }

            if (!activeDisposed)
            {
                active?.Dispose();
            }

            NativePicture?.Dispose();
            NativePicture = null;
        }
    }

    /// <summary>Allows an object to try to free resources before it is reclaimed by garbage collection.</summary>
    ~Image() => Dispose(false);
}
