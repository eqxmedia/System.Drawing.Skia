using System.ComponentModel;

namespace System.Drawing.Imaging;

/// <summary>
/// Specifies the file format of the image. Not inheritable.
/// </summary>
[TypeConverter(typeof(ImageFormatConverter))]
public sealed class ImageFormat
{
    private static readonly ImageFormat s_memoryBmp = new(new Guid("{b96b3caa-0728-11d3-9d7b-0000f81ef32e}"));
    private static readonly ImageFormat s_bmp = new(new Guid("{b96b3cab-0728-11d3-9d7b-0000f81ef32e}"));
    private static readonly ImageFormat s_emf = new(new Guid("{b96b3cac-0728-11d3-9d7b-0000f81ef32e}"));
    private static readonly ImageFormat s_wmf = new(new Guid("{b96b3cad-0728-11d3-9d7b-0000f81ef32e}"));
    private static readonly ImageFormat s_jpeg = new(new Guid("{b96b3cae-0728-11d3-9d7b-0000f81ef32e}"));
    private static readonly ImageFormat s_png = new(new Guid("{b96b3caf-0728-11d3-9d7b-0000f81ef32e}"));
    private static readonly ImageFormat s_gif = new(new Guid("{b96b3cb0-0728-11d3-9d7b-0000f81ef32e}"));
    private static readonly ImageFormat s_tiff = new(new Guid("{b96b3cb1-0728-11d3-9d7b-0000f81ef32e}"));
    private static readonly ImageFormat s_exif = new(new Guid("{b96b3cb2-0728-11d3-9d7b-0000f81ef32e}"));
    private static readonly ImageFormat s_icon = new(new Guid("{b96b3cb5-0728-11d3-9d7b-0000f81ef32e}"));
    private static readonly ImageFormat s_heif = new(new Guid("{b96b3cb6-0728-11d3-9d7b-0000f81ef32e}"));
    private static readonly ImageFormat s_webp = new(new Guid("{b96b3cb7-0728-11d3-9d7b-0000f81ef32e}"));

    /// <summary>Initializes a new instance of the <see cref="ImageFormat"/> class by using the specified <see cref="Guid"/> structure.</summary>
    public ImageFormat(Guid guid)
    {
        Guid = guid;
    }

    /// <summary>Gets a <see cref="Guid"/> structure that represents this <see cref="ImageFormat"/> object.</summary>
    public Guid Guid { get; }

    public static ImageFormat MemoryBmp => s_memoryBmp;
    public static ImageFormat Bmp => s_bmp;
    public static ImageFormat Emf => s_emf;
    public static ImageFormat Wmf => s_wmf;
    public static ImageFormat Gif => s_gif;
    public static ImageFormat Jpeg => s_jpeg;
    public static ImageFormat Png => s_png;
    public static ImageFormat Tiff => s_tiff;
    public static ImageFormat Exif => s_exif;
    public static ImageFormat Icon => s_icon;
    public static ImageFormat Heif => s_heif;
    public static ImageFormat Webp => s_webp;

    /// <inheritdoc/>
    public override bool Equals(object? o) => o is ImageFormat other && Guid == other.Guid;

    /// <inheritdoc/>
    public override int GetHashCode() => Guid.GetHashCode();

    /// <inheritdoc/>
    public override string ToString()
    {
        if (Equals(s_memoryBmp))
        {
            return "MemoryBMP";
        }

        if (Equals(s_bmp))
        {
            return "Bmp";
        }

        if (Equals(s_emf))
        {
            return "Emf";
        }

        if (Equals(s_wmf))
        {
            return "Wmf";
        }

        if (Equals(s_gif))
        {
            return "Gif";
        }

        if (Equals(s_jpeg))
        {
            return "Jpeg";
        }

        if (Equals(s_png))
        {
            return "Png";
        }

        if (Equals(s_tiff))
        {
            return "Tiff";
        }

        if (Equals(s_exif))
        {
            return "Exif";
        }

        if (Equals(s_icon))
        {
            return "Icon";
        }

        if (Equals(s_heif))
        {
            return "Heif";
        }

        if (Equals(s_webp))
        {
            return "Webp";
        }

        return $"[ImageFormat: {Guid}]";
    }
}
