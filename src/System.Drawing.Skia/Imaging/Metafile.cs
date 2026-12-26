using System.Drawing.Internals;
using System.Runtime.Serialization;
using SkiaSharp;

namespace System.Drawing.Imaging;

/// <summary>
/// Defines a graphic metafile. A metafile contains records that describe a sequence of graphics operations that can be recorded (constructed) and played back (displayed).
/// </summary>
[Serializable]
public sealed class Metafile : Image, ISerializable
{
    private const int DefaultRecordingDimension = 512;

#pragma warning disable IDE1006 // [ThreadStatic] fields use t_ prefix per dotnet/runtime coding style
    [ThreadStatic]
    private static MetafilePlaybackContext? t_activePlaybackContext;
#pragma warning restore IDE1006

    private readonly MetafileHeader _header;
    private readonly List<MetafileRecordEntry> _records = [];
    private readonly List<byte[]> _comments = [];
    private readonly Stream? _recordingStream;
    private readonly string? _recordingFileName;
    private readonly string? _description;
    [NonSerialized]
    private nint _nativeHandle;
    private readonly bool _isRecording;
    private bool _recordingFlushed;

    public Metafile(IntPtr hmetafile, WmfPlaceableFileHeader wmfHeader)
        : this(hmetafile, wmfHeader, deleteWmf: false)
    {
    }

    public Metafile(IntPtr hmetafile, WmfPlaceableFileHeader wmfHeader, bool deleteWmf)
    {
        byte[]? wmfBytes = MetafileRecordEngine.TryReadWmfHandleBytes(hmetafile);
        if (wmfBytes is not null)
        {
            ParsedMetafileData parsed = MetafileRecordEngine.LoadFromBytes(wmfBytes, wmfHeader);
            _header = parsed.Header;
            NativePicture = parsed.Picture;
            NativeBitmap = parsed.Bitmap;
            PictureWidth = parsed.Bitmap.Width;
            PictureHeight = parsed.Bitmap.Height;
            DpiXValue = parsed.Header.DpiX;
            DpiYValue = parsed.Header.DpiY;
            _records.AddRange(parsed.Records);
        }
        else
        {
            Rectangle bounds = wmfHeader is not null
                ? Rectangle.FromLTRB(wmfHeader.BboxLeft, wmfHeader.BboxTop, wmfHeader.BboxRight, wmfHeader.BboxBottom)
                : new Rectangle(0, 0, 1, 1);
            _header = new MetafileHeader(MetafileType.WmfPlaceable, bounds);
            EnsureBackingBitmap(bounds);
        }

        if (deleteWmf)
        {
            MetafileRecordEngine.DeleteNativeWmf(hmetafile);
        }
        else
        {
            _nativeHandle = hmetafile;
        }
    }

    public Metafile(IntPtr henhmetafile, bool deleteEmf)
    {
        byte[]? emfBytes = MetafileRecordEngine.TryReadEnhMetafileBytes(henhmetafile);
        if (emfBytes is not null)
        {
            ParsedMetafileData parsed = MetafileRecordEngine.LoadFromBytes(emfBytes);
            _header = parsed.Header;
            NativePicture = parsed.Picture;
            NativeBitmap = parsed.Bitmap;
            PictureWidth = parsed.Bitmap.Width;
            PictureHeight = parsed.Bitmap.Height;
            DpiXValue = parsed.Header.DpiX;
            DpiYValue = parsed.Header.DpiY;
            _records.AddRange(parsed.Records);
        }
        else
        {
            _header = new MetafileHeader(MetafileType.Emf, new Rectangle(0, 0, 1, 1));
            EnsureBackingBitmap(new Rectangle(0, 0, 1, 1));
        }

        if (deleteEmf)
        {
            MetafileRecordEngine.DeleteNativeEnhMetafile(henhmetafile);
        }
        else
        {
            _nativeHandle = henhmetafile;
        }
    }

    public Metafile(string filename)
    {
        ArgumentNullException.ThrowIfNull(filename);
        byte[] bytes = File.ReadAllBytes(filename);
        ParsedMetafileData parsed = MetafileRecordEngine.LoadFromBytes(bytes);
        _header = parsed.Header;
        NativePicture = parsed.Picture;
        NativeBitmap = parsed.Bitmap;
        PictureWidth = parsed.Bitmap.Width;
        PictureHeight = parsed.Bitmap.Height;
        DpiXValue = parsed.Header.DpiX;
        DpiYValue = parsed.Header.DpiY;
        _records.AddRange(parsed.Records);
        RawFormat = _header.IsWmf() ? ImageFormat.Wmf : ImageFormat.Emf;
    }

    public Metafile(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        ParsedMetafileData parsed = MetafileRecordEngine.LoadFromBytes(ms.ToArray());
        _header = parsed.Header;
        NativePicture = parsed.Picture;
        NativeBitmap = parsed.Bitmap;
        PictureWidth = parsed.Bitmap.Width;
        PictureHeight = parsed.Bitmap.Height;
        DpiXValue = parsed.Header.DpiX;
        DpiYValue = parsed.Header.DpiY;
        _records.AddRange(parsed.Records);
        RawFormat = _header.IsWmf() ? ImageFormat.Wmf : ImageFormat.Emf;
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
        (_, _, float dpiX, float dpiY) = GdiHandleInterop.GetHdcMetrics(referenceHdc);
        DpiXValue = dpiX;
        DpiYValue = dpiY;
        Rectangle bounds = ResolveRecordingBounds(frameRect, frameUnit, dpiX, dpiY);
        _header = new MetafileHeader(ToMetafileType(type), bounds, dpiX, dpiY);
        _description = description;
        _isRecording = true;
        RawFormat = ImageFormat.Emf;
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
        (_, _, float dpiX, float dpiY) = GdiHandleInterop.GetHdcMetrics(referenceHdc);
        DpiXValue = dpiX;
        DpiYValue = dpiY;
        Rectangle bounds = ResolveRecordingBounds(frameRect, frameUnit, dpiX, dpiY);
        _header = new MetafileHeader(ToMetafileType(type), bounds, dpiX, dpiY);
        _recordingFileName = fileName;
        _description = description;
        _isRecording = true;
        RawFormat = ImageFormat.Emf;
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
        (_, _, float dpiX, float dpiY) = GdiHandleInterop.GetHdcMetrics(referenceHdc);
        DpiXValue = dpiX;
        DpiYValue = dpiY;
        Rectangle bounds = ResolveRecordingBounds(frameRect, frameUnit, dpiX, dpiY);
        _header = new MetafileHeader(ToMetafileType(type), bounds, dpiX, dpiY);
        _recordingStream = stream;
        _description = description;
        _isRecording = true;
        RawFormat = ImageFormat.Emf;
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

    private Metafile(MetafileHeader header, SKBitmap? bitmap, IReadOnlyList<MetafileRecordEntry> records)
    {
        _header = header;
        NativeBitmap = bitmap;
        PictureWidth = bitmap?.Width ?? Math.Max(1, header.Bounds.Width);
        PictureHeight = bitmap?.Height ?? Math.Max(1, header.Bounds.Height);
        DpiXValue = header.DpiX;
        DpiYValue = header.DpiY;
        _records.AddRange(records);
        RawFormat = header.IsWmf() ? ImageFormat.Wmf : ImageFormat.Emf;
    }

    private Metafile(SerializationInfo info, StreamingContext context)
        : base(info, context)
    {
        ArgumentNullException.ThrowIfNull(info);
        if (info.GetValue("Data", typeof(byte[])) is not byte[] data || data.Length == 0)
        {
            throw new SerializationException("Serialized metafile data is missing or empty.");
        }

        ParsedMetafileData parsed = MetafileRecordEngine.LoadFromBytes(data);
        _header = parsed.Header;
        NativePicture = parsed.Picture;
        NativeBitmap = parsed.Bitmap;
        PictureWidth = parsed.Bitmap.Width;
        PictureHeight = parsed.Bitmap.Height;
        DpiXValue = parsed.Header.DpiX;
        DpiYValue = parsed.Header.DpiY;
        _records.AddRange(parsed.Records);
        RawFormat = _header.IsWmf() ? ImageFormat.Wmf : ImageFormat.Emf;
    }

    internal Metafile(SKPicture picture, int width, int height, float dpiX, float dpiY)
    {
        _header = new MetafileHeader(MetafileType.EmfPlusOnly, new Rectangle(0, 0, width, height), dpiX, dpiY);
        NativePicture = picture;
        PictureWidth = Math.Max(1, width);
        PictureHeight = Math.Max(1, height);
        DpiXValue = dpiX;
        DpiYValue = dpiY;
        RawFormat = ImageFormat.Emf;
    }

    internal static MetafilePlaybackContext? ActivePlaybackContext
    {
        get => t_activePlaybackContext;
        set => t_activePlaybackContext = value;
    }

    internal IReadOnlyList<MetafileRecordEntry> EnsureRecords()
    {
        FlushRecordingIfNeeded();
        if (_records.Count == 0 && (NativeBitmap is not null || NativePicture is not null))
        {
            using var temp = new MemoryStream();
            List<MetafileRecordEntry> generated = MetafileRecordEngine.WriteBitmapAsEmf(
                temp,
                EnsureRasterizedBitmap(),
                DpiXValue,
                DpiYValue,
                _description,
                _comments);
            _records.AddRange(generated);
            _header.MetafileSize = (int)temp.Length;
        }

        return _records;
    }

    internal void AddCommentInternal(byte[] data)
    {
        _comments.Add((byte[])data.Clone());
    }

    internal void FlushRecordingIfNeeded()
    {
        if (!_isRecording || _recordingFlushed)
        {
            return;
        }

        _recordingFlushed = true;
        SKBitmap bmp = EnsureRasterizedBitmap();
        using var emfBuffer = new MemoryStream();
        List<MetafileRecordEntry> entries = MetafileRecordEngine.WriteBitmapAsEmf(
            emfBuffer,
            bmp,
            DpiXValue,
            DpiYValue,
            _description,
            _comments);

        _records.Clear();
        _records.AddRange(entries);
        byte[] emfBytes = emfBuffer.ToArray();
        _header.MetafileSize = emfBytes.Length;

        if (_recordingStream is not null && _recordingStream.CanWrite)
        {
            _recordingStream.Write(emfBytes, 0, emfBytes.Length);
            _recordingStream.Flush();
        }
        else if (!string.IsNullOrWhiteSpace(_recordingFileName))
        {
            File.WriteAllBytes(_recordingFileName, emfBytes);
        }
    }

    /// <summary>Plays an individual metafile record.</summary>
    public void PlayRecord(EmfPlusRecordType recordType, int flags, int dataSize, byte[]? data)
    {
        int actualLen = data is null ? 0 : Math.Clamp(dataSize, 0, data.Length);
        ReadOnlySpan<byte> payload = data is null ? ReadOnlySpan<byte>.Empty : data.AsSpan(0, actualLen);

        if (t_activePlaybackContext is { } activeCtx)
        {
            activeCtx.PlayRecord(recordType, flags, payload);
            return;
        }

        SKBitmap bmp = EnsureRasterizedBitmap();
        using var canvas = new SKCanvas(bmp);
        using var standaloneCtx = new MetafilePlaybackContext(canvas, SKMatrix.Identity, _header.Bounds);
        standaloneCtx.PlayRecord(recordType, flags, payload);
        InvalidateCachedImage();
    }

    /// <summary>Returns the <see cref="MetafileHeader"/> associated with the specified <see cref="Metafile"/>.</summary>
    public static MetafileHeader GetMetafileHeader(IntPtr hmetafile, WmfPlaceableFileHeader wmfHeader)
    {
        byte[]? wmfBytes = MetafileRecordEngine.TryReadWmfHandleBytes(hmetafile);
        if (wmfBytes is not null)
        {
            return MetafileRecordEngine.LoadFromBytes(wmfBytes, wmfHeader).Header;
        }

        Rectangle bounds = wmfHeader is not null
            ? Rectangle.FromLTRB(wmfHeader.BboxLeft, wmfHeader.BboxTop, wmfHeader.BboxRight, wmfHeader.BboxBottom)
            : Rectangle.Empty;
        return new MetafileHeader(MetafileType.WmfPlaceable, bounds);
    }

    /// <summary>Returns the <see cref="MetafileHeader"/> associated with the specified <see cref="Metafile"/>.</summary>
    public static MetafileHeader GetMetafileHeader(IntPtr henhmetafile)
    {
        byte[]? emfBytes = MetafileRecordEngine.TryReadEnhMetafileBytes(henhmetafile);
        return emfBytes is not null
            ? MetafileRecordEngine.ParseHeaderOnly(emfBytes)
            : new MetafileHeader(MetafileType.Emf);
    }

    /// <summary>Returns the <see cref="MetafileHeader"/> associated with the specified <see cref="Metafile"/>.</summary>
    public static MetafileHeader GetMetafileHeader(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        byte[] bytes = File.ReadAllBytes(fileName);
        return MetafileRecordEngine.ParseHeaderOnly(bytes);
    }

    /// <summary>Returns the <see cref="MetafileHeader"/> associated with the specified <see cref="Metafile"/>.</summary>
    public static MetafileHeader GetMetafileHeader(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        long prevPos = stream.CanSeek ? stream.Position : -1;
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        if (prevPos >= 0 && stream.CanSeek)
        {
            stream.Position = prevPos;
        }

        return MetafileRecordEngine.ParseHeaderOnly(ms.ToArray());
    }

    /// <summary>Returns the <see cref="MetafileHeader"/> associated with this <see cref="Metafile"/>.</summary>
    public MetafileHeader GetMetafileHeader()
    {
        FlushRecordingIfNeeded();
        return _header;
    }

    /// <summary>Returns a Windows handle to an enhanced <see cref="Metafile"/>.</summary>
    public IntPtr GetHenhmetafile()
    {
        FlushRecordingIfNeeded();
        if (_nativeHandle != 0)
        {
            return _nativeHandle;
        }

        using var ms = new MemoryStream();
        MetafileRecordEngine.WriteBitmapAsEmf(ms, EnsureRasterizedBitmap(), DpiXValue, DpiYValue, _description, _comments);
        _nativeHandle = MetafileRecordEngine.RegisterEnhMetafileBytes(ms.ToArray());
        return _nativeHandle;
    }

    internal override SizeF GetPhysicalDimension()
    {
        float dx = DpiXValue > 0f ? DpiXValue : 96f;
        float dy = DpiYValue > 0f ? DpiYValue : 96f;
        return new SizeF(Width * 2540f / dx, Height * 2540f / dy);
    }

    /// <inheritdoc/>
    public override object Clone()
    {
        FlushRecordingIfNeeded();
        return new Metafile(_header, (NativeBitmap is { } nativeBitmap ? SkiaBitmapCopy.Copy(nativeBitmap) : null), _records);
    }

    /// <inheritdoc/>
    void ISerializable.GetObjectData(SerializationInfo info, StreamingContext context)
    {
        ArgumentNullException.ThrowIfNull(info);
        FlushRecordingIfNeeded();
        using var ms = new MemoryStream();
        Save(ms, ImageFormat.Emf);
        info.AddValue("Data", ms.ToArray(), typeof(byte[]));
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            FlushRecordingIfNeeded();
        }

        base.Dispose(disposing);
    }

    private void EnsureBackingBitmap(Rectangle bounds)
    {
        int w = Math.Max(1, bounds.Width);
        int h = Math.Max(1, bounds.Height);
        PictureWidth = w;
        PictureHeight = h;
        NativeBitmap = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
    }

    private static Rectangle ResolveRecordingBounds(RectangleF frameRect, MetafileFrameUnit unit, float dpiX, float dpiY)
    {
        if (frameRect.Width <= 0f || frameRect.Height <= 0f)
        {
            return new Rectangle(0, 0, DefaultRecordingDimension, DefaultRecordingDimension);
        }

        (float sx, float sy) = unit switch
        {
            MetafileFrameUnit.Pixel => (1f, 1f),
            MetafileFrameUnit.Point => (dpiX / 72f, dpiY / 72f),
            MetafileFrameUnit.Inch => (dpiX, dpiY),
            MetafileFrameUnit.Document => (dpiX / 300f, dpiY / 300f),
            MetafileFrameUnit.Millimeter => (dpiX / 25.4f, dpiY / 25.4f),
            MetafileFrameUnit.GdiCompatible => (dpiX / 2540f, dpiY / 2540f),
            _ => (1f, 1f),
        };

        int x = (int)MathF.Round(frameRect.X * sx);
        int y = (int)MathF.Round(frameRect.Y * sy);
        int w = Math.Clamp((int)MathF.Round(frameRect.Width * sx), 1, 8192);
        int h = Math.Clamp((int)MathF.Round(frameRect.Height * sy), 1, 8192);
        return new Rectangle(x, y, w, h);
    }

    private static MetafileType ToMetafileType(EmfType type) => type switch
    {
        EmfType.EmfOnly => MetafileType.Emf,
        EmfType.EmfPlusOnly => MetafileType.EmfPlusOnly,
        EmfType.EmfPlusDual => MetafileType.EmfPlusDual,
        _ => MetafileType.EmfPlusDual,
    };
}
