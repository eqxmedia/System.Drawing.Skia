using System.ComponentModel;
using System.Drawing.Internals;
using System.Runtime.Serialization;
using SkiaSharp;

namespace System.Drawing;

/// <summary>
/// Represents a Windows icon, which is a small bitmap image that is used to represent an object.
/// </summary>
[Serializable]
[TypeConverter(typeof(IconConverter))]
public sealed class Icon : MarshalByRefObject, ICloneable, IDisposable, ISerializable
{
    private const int DefaultIconSize = 32;

    private readonly SKBitmap _bitmap;
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="Icon"/> class from the specified file name.</summary>
    public Icon(string fileName)
        : this(fileName, DefaultIconSize, DefaultIconSize)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="Icon"/> class of the specified size from the specified file.</summary>
    public Icon(string fileName, Size size)
        : this(fileName, size.Width, size.Height)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="Icon"/> class with the specified width and height from the specified file.</summary>
    public Icon(string fileName, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        SKBitmap decoded = SKBitmap.Decode(fileName)
            ?? throw new ArgumentException($"Unable to decode icon from '{fileName}'.", nameof(fileName));
        _bitmap = ResizeIfRequested(decoded, width, height);
    }

    /// <summary>Initializes a new instance of the <see cref="Icon"/> class and attempts to find a version of the icon that matches the requested size.</summary>
    public Icon(Icon original, Size size)
        : this(original, size.Width, size.Height)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="Icon"/> class and attempts to find a version of the icon that matches the requested size.</summary>
    public Icon(Icon original, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(original);
        _bitmap = ResizeIfRequested(SkiaBitmapCopy.Copy(original._bitmap), width, height);
    }

    /// <summary>Initializes a new instance of the <see cref="Icon"/> class from a resource in the specified assembly.</summary>
    public Icon(Type type, string resource)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(resource);

        using Stream stream = type.Assembly.GetManifestResourceStream(type, resource)
            ?? type.Assembly.GetManifestResourceStream(resource)
            ?? throw new ArgumentException($"Resource '{resource}' cannot be found in class '{type.FullName}'.", nameof(resource));

        _bitmap = SKBitmap.Decode(stream)
            ?? throw new ArgumentException($"Unable to decode icon resource '{resource}'.", nameof(resource));
    }

    /// <summary>Initializes a new instance of the <see cref="Icon"/> class from the specified data stream.</summary>
    public Icon(Stream stream)
        : this(stream, 0, 0)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="Icon"/> class of the specified size from the specified stream.</summary>
    public Icon(Stream stream, Size size)
        : this(stream, size.Width, size.Height)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="Icon"/> class from the specified data stream and with the specified width and height.</summary>
    public Icon(Stream stream, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(stream);
        SKBitmap decoded = SKBitmap.Decode(stream)
            ?? throw new ArgumentException("Unable to decode icon from stream.", nameof(stream));
        _bitmap = ResizeIfRequested(decoded, width, height);
    }

    private Icon(SerializationInfo info, StreamingContext context)
    {
        ArgumentNullException.ThrowIfNull(info);
        var data = (byte[]?)info.GetValue("IconData", typeof(byte[]))
            ?? throw new SerializationException("Missing IconData in serialization stream.");
        Size size = info.GetValue("IconSize", typeof(Size)) is Size s ? s : Size.Empty;
        using var stream = new MemoryStream(data, writable: false);
        SKBitmap decoded = SKBitmap.Decode(stream)
            ?? throw new SerializationException("Unable to decode serialized icon data.");
        _bitmap = ResizeIfRequested(decoded, size.Width, size.Height);
    }

    internal Icon(SKBitmap bitmap)
    {
        _bitmap = bitmap ?? throw new ArgumentNullException(nameof(bitmap));
    }

    internal SKBitmap NativeBitmap => _bitmap;

    /// <summary>Gets the Windows handle for this <see cref="Icon"/>.</summary>
    public IntPtr Handle => _bitmap.Handle;

    /// <summary>Gets the height of this <see cref="Icon"/>.</summary>
    public int Height => _bitmap.Height;

    /// <summary>Gets the size of this <see cref="Icon"/>.</summary>
    public Size Size => new(_bitmap.Width, _bitmap.Height);

    /// <summary>Gets the width of this <see cref="Icon"/>.</summary>
    public int Width => _bitmap.Width;

    /// <summary>Clones the <see cref="Icon"/>, creating a duplicate image.</summary>
    public object Clone() => new Icon(SkiaBitmapCopy.Copy(_bitmap));

    /// <summary>Releases all resources used by this <see cref="Icon"/>.</summary>
    public void Dispose()
    {
        if (!_disposed)
        {
            _bitmap?.Dispose();
            _disposed = true;
        }
        GC.SuppressFinalize(this);
    }

    /// <summary>Returns an icon representation of an image that is contained in the specified file.</summary>
    public static Icon? ExtractAssociatedIcon(string filePath)
    {
        ArgumentNullException.ThrowIfNull(filePath);
        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException("File not found.", filePath);
        }

        var decoded = SKBitmap.Decode(filePath);
        return decoded is not null ? new Icon(decoded) : null;
    }

    /// <summary>Extracts the specified icon from the specified file at the requested size.</summary>
    public static Icon? ExtractIcon(string filePath, int id, int size)
    {
        ArgumentNullException.ThrowIfNull(filePath);
        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException("File not found.", filePath);
        }

        var decoded = SKBitmap.Decode(filePath);
        return decoded is not null ? new Icon(ResizeIfRequested(decoded, size, size)) : null;
    }

    /// <summary>Extracts the specified icon from the specified file.</summary>
    public static Icon? ExtractIcon(string filePath, int id, bool smallIcon = false)
        => ExtractIcon(filePath, id, smallIcon ? 16 : DefaultIconSize);

    /// <summary>Creates a GDI+ <see cref="Icon"/> from the specified Windows handle to an icon (HICON).</summary>
    public static Icon FromHandle(IntPtr handle)
    {
        if (handle == IntPtr.Zero)
        {
            throw new ArgumentException("Invalid icon handle.", nameof(handle));
        }

        return new Icon(new SKBitmap(DefaultIconSize, DefaultIconSize, SKColorType.Bgra8888, SKAlphaType.Premul));
    }

    /// <summary>Saves this <see cref="Icon"/> to the specified output <see cref="Stream"/>.</summary>
    public void Save(Stream outputStream)
    {
        ArgumentNullException.ThrowIfNull(outputStream);
        using SKData data = Image.EncodeFastPng(_bitmap);
        data.SaveTo(outputStream);
    }

    /// <summary>Allows an object to try to free resources and perform other cleanup operations before it is reclaimed by garbage collection.</summary>
    ~Icon() => Dispose();

    /// <summary>Converts this <see cref="Icon"/> to a GDI+ <see cref="Bitmap"/>.</summary>
    public Bitmap ToBitmap() => new(SkiaBitmapCopy.Copy(_bitmap));

    /// <summary>Gets a human-readable string that describes the <see cref="Icon"/>.</summary>
    public override string ToString() => "(Icon)";

    void ISerializable.GetObjectData(SerializationInfo si, StreamingContext context)
    {
        ArgumentNullException.ThrowIfNull(si);
        using var stream = new MemoryStream();
        Save(stream);
        si.AddValue("IconData", stream.ToArray(), typeof(byte[]));
        si.AddValue("IconSize", Size, typeof(Size));
    }

    private static SKBitmap ResizeIfRequested(SKBitmap source, int width, int height)
    {
        if (width <= 0 || height <= 0 || (source.Width == width && source.Height == height))
        {
            return source;
        }

        SKBitmap? resized = source.Resize(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul), SKSamplingOptions.Default);
        if (resized is null)
        {
            return source;
        }

        source.Dispose();
        return resized;
    }
}
