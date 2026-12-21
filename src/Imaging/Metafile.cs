using SkiaSharp;

namespace System.Drawing.Imaging;

/// <summary>
/// Defines a graphic metafile. A metafile contains records that describe a sequence of graphics operations that can be recorded (constructed) and played back (displayed).
/// </summary>
[Serializable]
public sealed class Metafile : Image
{
    private readonly MetafileHeader _header;
    private readonly IntPtr _nativeHandle;

    public Metafile(IntPtr hmetafile, WmfPlaceableFileHeader wmfHeader)
        : this(hmetafile, wmfHeader, deleteWmf: false)
    {
    }

    public Metafile(IntPtr hmetafile, WmfPlaceableFileHeader wmfHeader, bool deleteWmf)
    {
        _nativeHandle = hmetafile;
        Rectangle bounds = wmfHeader is not null
            ? Rectangle.FromLTRB(wmfHeader.BboxLeft, wmfHeader.BboxTop, wmfHeader.BboxRight, wmfHeader.BboxBottom)
            : new Rectangle(0, 0, 1, 1);
        _header = new MetafileHeader(MetafileType.WmfPlaceable, bounds);
        EnsureBackingBitmap(bounds);
    }

    public Metafile(IntPtr henhmetafile, bool deleteEmf)
    {
        _nativeHandle = henhmetafile;
        _header = new MetafileHeader(MetafileType.Emf);
        EnsureBackingBitmap(new Rectangle(0, 0, 1, 1));
    }

    public Metafile(string filename)
    {
        ArgumentNullException.ThrowIfNull(filename);
        _header = new MetafileHeader(MetafileType.EmfPlusDual);
        EnsureBackingBitmap(new Rectangle(0, 0, 1, 1));
    }

    public Metafile(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        _header = new MetafileHeader(MetafileType.EmfPlusDual);
        EnsureBackingBitmap(new Rectangle(0, 0, 1, 1));
    }

    public Metafile(IntPtr referenceHdc, Rectangle frameRect)
        : this(referenceHdc, (RectangleF)frameRect, MetafileFrameUnit.GdiCompatible, EmfType.EmfPlusDual, null)
    {
    }

    public Metafile(IntPtr referenceHdc, EmfType emfType)
        : this(referenceHdc, RectangleF.Empty, MetafileFrameUnit.GdiCompatible, emfType, null)
    {
    }

    public Metafile(IntPtr referenceHdc, EmfType emfType, string? description)
        : this(referenceHdc, RectangleF.Empty, MetafileFrameUnit.GdiCompatible, emfType, description)
    {
    }

    public Metafile(IntPtr referenceHdc, RectangleF frameRect)
        : this(referenceHdc, frameRect, MetafileFrameUnit.GdiCompatible, EmfType.EmfPlusDual, null)
    {
    }

    public Metafile(IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit)
        : this(referenceHdc, frameRect, frameUnit, EmfType.EmfPlusDual, null)
    {
    }

    public Metafile(IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit, EmfType type)
        : this(referenceHdc, frameRect, frameUnit, type, null)
    {
    }

    public Metafile(IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit, EmfType type, string? description)
    {
        var bounds = Rectangle.Round(frameRect);
        _header = new MetafileHeader(ToMetafileType(type), bounds);
        EnsureBackingBitmap(bounds);
    }

    public Metafile(IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit)
        : this(referenceHdc, (RectangleF)frameRect, frameUnit, EmfType.EmfPlusDual, null)
    {
    }

    public Metafile(IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit, EmfType type)
        : this(referenceHdc, (RectangleF)frameRect, frameUnit, type, null)
    {
    }

    public Metafile(IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit, EmfType type, string? desc)
        : this(referenceHdc, (RectangleF)frameRect, frameUnit, type, desc)
    {
    }

    public Metafile(string fileName, IntPtr referenceHdc)
        : this(fileName, referenceHdc, RectangleF.Empty, MetafileFrameUnit.GdiCompatible, EmfType.EmfPlusDual, null)
    {
    }

    public Metafile(string fileName, IntPtr referenceHdc, EmfType type)
        : this(fileName, referenceHdc, RectangleF.Empty, MetafileFrameUnit.GdiCompatible, type, null)
    {
    }

    public Metafile(string fileName, IntPtr referenceHdc, EmfType type, string? description)
        : this(fileName, referenceHdc, RectangleF.Empty, MetafileFrameUnit.GdiCompatible, type, description)
    {
    }

    public Metafile(string fileName, IntPtr referenceHdc, RectangleF frameRect)
        : this(fileName, referenceHdc, frameRect, MetafileFrameUnit.GdiCompatible, EmfType.EmfPlusDual, null)
    {
    }

    public Metafile(string fileName, IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit)
        : this(fileName, referenceHdc, frameRect, frameUnit, EmfType.EmfPlusDual, null)
    {
    }

    public Metafile(string fileName, IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit, EmfType type)
        : this(fileName, referenceHdc, frameRect, frameUnit, type, null)
    {
    }

    public Metafile(string fileName, IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit, string? desc)
        : this(fileName, referenceHdc, frameRect, frameUnit, EmfType.EmfPlusDual, desc)
    {
    }

    public Metafile(string fileName, IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit, EmfType type, string? description)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        var bounds = Rectangle.Round(frameRect);
        _header = new MetafileHeader(ToMetafileType(type), bounds);
        EnsureBackingBitmap(bounds);
    }

    public Metafile(string fileName, IntPtr referenceHdc, Rectangle frameRect)
        : this(fileName, referenceHdc, (RectangleF)frameRect, MetafileFrameUnit.GdiCompatible, EmfType.EmfPlusDual, null)
    {
    }

    public Metafile(string fileName, IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit)
        : this(fileName, referenceHdc, (RectangleF)frameRect, frameUnit, EmfType.EmfPlusDual, null)
    {
    }

    public Metafile(string fileName, IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit, EmfType type)
        : this(fileName, referenceHdc, (RectangleF)frameRect, frameUnit, type, null)
    {
    }

    public Metafile(string fileName, IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit, string? description)
        : this(fileName, referenceHdc, (RectangleF)frameRect, frameUnit, EmfType.EmfPlusDual, description)
    {
    }

    public Metafile(string fileName, IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit, EmfType type, string? description)
        : this(fileName, referenceHdc, (RectangleF)frameRect, frameUnit, type, description)
    {
    }

    public Metafile(Stream stream, IntPtr referenceHdc)
        : this(stream, referenceHdc, RectangleF.Empty, MetafileFrameUnit.GdiCompatible, EmfType.EmfPlusDual, null)
    {
    }

    public Metafile(Stream stream, IntPtr referenceHdc, EmfType type)
        : this(stream, referenceHdc, RectangleF.Empty, MetafileFrameUnit.GdiCompatible, type, null)
    {
    }

    public Metafile(Stream stream, IntPtr referenceHdc, EmfType type, string? description)
        : this(stream, referenceHdc, RectangleF.Empty, MetafileFrameUnit.GdiCompatible, type, description)
    {
    }

    public Metafile(Stream stream, IntPtr referenceHdc, RectangleF frameRect)
        : this(stream, referenceHdc, frameRect, MetafileFrameUnit.GdiCompatible, EmfType.EmfPlusDual, null)
    {
    }

    public Metafile(Stream stream, IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit)
        : this(stream, referenceHdc, frameRect, frameUnit, EmfType.EmfPlusDual, null)
    {
    }

    public Metafile(Stream stream, IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit, EmfType type)
        : this(stream, referenceHdc, frameRect, frameUnit, type, null)
    {
    }

    public Metafile(Stream stream, IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit, EmfType type, string? description)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var bounds = Rectangle.Round(frameRect);
        _header = new MetafileHeader(ToMetafileType(type), bounds);
        EnsureBackingBitmap(bounds);
    }

    public Metafile(Stream stream, IntPtr referenceHdc, Rectangle frameRect)
        : this(stream, referenceHdc, (RectangleF)frameRect, MetafileFrameUnit.GdiCompatible, EmfType.EmfPlusDual, null)
    {
    }

    public Metafile(Stream stream, IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit)
        : this(stream, referenceHdc, (RectangleF)frameRect, frameUnit, EmfType.EmfPlusDual, null)
    {
    }

    public Metafile(Stream stream, IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit, EmfType type)
        : this(stream, referenceHdc, (RectangleF)frameRect, frameUnit, type, null)
    {
    }

    public Metafile(Stream stream, IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit, EmfType type, string? description)
        : this(stream, referenceHdc, (RectangleF)frameRect, frameUnit, type, description)
    {
    }

    private Metafile(MetafileHeader header, SKBitmap? bitmap)
    {
        _header = header;
        NativeBitmap = bitmap;
    }

    internal Metafile(SKPicture picture, int width, int height, float dpiX, float dpiY)
    {
        _header = new MetafileHeader(MetafileType.EmfPlusOnly, new Rectangle(0, 0, width, height));
        NativePicture = picture;
        PictureWidth = Math.Max(1, width);
        PictureHeight = Math.Max(1, height);
        DpiXValue = dpiX;
        DpiYValue = dpiY;
    }

    /// <summary>Plays an EMF+ file.</summary>
    public void PlayRecord(EmfPlusRecordType recordType, int flags, int dataSize, byte[]? data)
    {
    }

    /// <summary>Returns the <see cref="MetafileHeader"/> associated with the specified <see cref="Metafile"/>.</summary>
    public static MetafileHeader GetMetafileHeader(IntPtr hmetafile, WmfPlaceableFileHeader wmfHeader)
    {
        Rectangle bounds = wmfHeader is not null
            ? Rectangle.FromLTRB(wmfHeader.BboxLeft, wmfHeader.BboxTop, wmfHeader.BboxRight, wmfHeader.BboxBottom)
            : Rectangle.Empty;
        return new MetafileHeader(MetafileType.WmfPlaceable, bounds);
    }

    /// <summary>Returns the <see cref="MetafileHeader"/> associated with the specified <see cref="Metafile"/>.</summary>
    public static MetafileHeader GetMetafileHeader(IntPtr henhmetafile) => new(MetafileType.Emf);

    /// <summary>Returns the <see cref="MetafileHeader"/> associated with the specified <see cref="Metafile"/>.</summary>
    public static MetafileHeader GetMetafileHeader(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        return new MetafileHeader(MetafileType.EmfPlusDual);
    }

    /// <summary>Returns the <see cref="MetafileHeader"/> associated with the specified <see cref="Metafile"/>.</summary>
    public static MetafileHeader GetMetafileHeader(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        return new MetafileHeader(MetafileType.EmfPlusDual);
    }

    /// <summary>Returns the <see cref="MetafileHeader"/> associated with this <see cref="Metafile"/>.</summary>
    public MetafileHeader GetMetafileHeader() => _header;

    /// <summary>Returns a Windows handle to an enhanced <see cref="Metafile"/>.</summary>
    public IntPtr GetHenhmetafile() => _nativeHandle;

    /// <inheritdoc/>
    public override object Clone()
        => new Metafile(_header, NativeBitmap?.Copy());

    private void EnsureBackingBitmap(Rectangle bounds)
    {
        int w = Math.Max(1, bounds.Width);
        int h = Math.Max(1, bounds.Height);
        NativeBitmap = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
    }

    private static MetafileType ToMetafileType(EmfType type) => type switch
    {
        EmfType.EmfOnly => MetafileType.Emf,
        EmfType.EmfPlusOnly => MetafileType.EmfPlusOnly,
        EmfType.EmfPlusDual => MetafileType.EmfPlusDual,
        _ => MetafileType.EmfPlusDual,
    };
}
