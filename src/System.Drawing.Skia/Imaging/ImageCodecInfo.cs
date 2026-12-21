namespace System.Drawing.Imaging;

/// <summary>
/// Provides the necessary storage members and methods to retrieve all pertinent information about the installed image encoders and decoders (called codecs).
/// </summary>
public sealed class ImageCodecInfo
{
    private const int DefaultCodecVersion = 1;

    internal ImageCodecInfo()
    {
    }

    public Guid Clsid { get; set; }
    public Guid FormatID { get; set; }
    public string? CodecName { get; set; }
    public string? DllName { get; set; }
    public string? FormatDescription { get; set; }
    public string? FilenameExtension { get; set; }
    public string? MimeType { get; set; }
    public ImageCodecFlags Flags { get; set; }
    public int Version { get; set; }
    public byte[][]? SignaturePatterns { get; set; }
    public byte[][]? SignatureMasks { get; set; }

    /// <summary>Returns an array of <see cref="ImageCodecInfo"/> objects that contain information about the image decoders built into GDI+.</summary>
    public static ImageCodecInfo[] GetImageDecoders() => CreateBuiltInCodecs(isEncoder: false);

    /// <summary>Returns an array of <see cref="ImageCodecInfo"/> objects that contain information about the image encoders built into GDI+.</summary>
    public static ImageCodecInfo[] GetImageEncoders() => CreateBuiltInCodecs(isEncoder: true);

    private static ImageCodecInfo[] CreateBuiltInCodecs(bool isEncoder)
    {
        ImageCodecFlags baseFlags = ImageCodecFlags.Builtin | ImageCodecFlags.SupportBitmap |
            (isEncoder ? ImageCodecFlags.Encoder | ImageCodecFlags.SeekableEncode : ImageCodecFlags.Decoder);

        return
        [
            new ImageCodecInfo
            {
                Clsid = new Guid("557cf400-1a04-11d3-9a73-0000f81ef32e"),
                FormatID = ImageFormat.Bmp.Guid,
                CodecName = "Built-in BMP Codec",
                FormatDescription = "BMP",
                FilenameExtension = "*.BMP;*.DIB;*.RLE",
                MimeType = "image/bmp",
                Flags = baseFlags,
                Version = DefaultCodecVersion,
                SignaturePatterns = [[0x42, 0x4D]],
                SignatureMasks = [[0xFF, 0xFF]],
            },
            new ImageCodecInfo
            {
                Clsid = new Guid("557cf401-1a04-11d3-9a73-0000f81ef32e"),
                FormatID = ImageFormat.Jpeg.Guid,
                CodecName = "Built-in JPEG Codec",
                FormatDescription = "JPEG",
                FilenameExtension = "*.JPG;*.JPEG;*.JPE;*.JFIF",
                MimeType = "image/jpeg",
                Flags = baseFlags,
                Version = DefaultCodecVersion,
                SignaturePatterns = [[0xFF, 0xD8]],
                SignatureMasks = [[0xFF, 0xFF]],
            },
            new ImageCodecInfo
            {
                Clsid = new Guid("557cf402-1a04-11d3-9a73-0000f81ef32e"),
                FormatID = ImageFormat.Gif.Guid,
                CodecName = "Built-in GIF Codec",
                FormatDescription = "GIF",
                FilenameExtension = "*.GIF",
                MimeType = "image/gif",
                Flags = baseFlags,
                Version = DefaultCodecVersion,
                SignaturePatterns = [[0x47, 0x49, 0x46, 0x38, 0x39, 0x61], [0x47, 0x49, 0x46, 0x38, 0x37, 0x61]],
                SignatureMasks = [[0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF], [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF]],
            },
            new ImageCodecInfo
            {
                Clsid = new Guid("557cf405-1a04-11d3-9a73-0000f81ef32e"),
                FormatID = ImageFormat.Tiff.Guid,
                CodecName = "Built-in TIFF Codec",
                FormatDescription = "TIFF",
                FilenameExtension = "*.TIF;*.TIFF",
                MimeType = "image/tiff",
                Flags = baseFlags,
                Version = DefaultCodecVersion,
                SignaturePatterns = [[0x49, 0x49], [0x4D, 0x4D]],
                SignatureMasks = [[0xFF, 0xFF], [0xFF, 0xFF]],
            },
            new ImageCodecInfo
            {
                Clsid = new Guid("557cf406-1a04-11d3-9a73-0000f81ef32e"),
                FormatID = ImageFormat.Png.Guid,
                CodecName = "Built-in PNG Codec",
                FormatDescription = "PNG",
                FilenameExtension = "*.PNG",
                MimeType = "image/png",
                Flags = baseFlags,
                Version = DefaultCodecVersion,
                SignaturePatterns = [[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]],
                SignatureMasks = [[0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF]],
            },
            new ImageCodecInfo
            {
                Clsid = new Guid("557cf407-1a04-11d3-9a73-0000f81ef32e"),
                FormatID = ImageFormat.Icon.Guid,
                CodecName = "Built-in ICO Codec",
                FormatDescription = "ICO",
                FilenameExtension = "*.ICO",
                MimeType = "image/x-icon",
                Flags = baseFlags,
                Version = DefaultCodecVersion,
                SignaturePatterns = [[0x00, 0x00, 0x01, 0x00]],
                SignatureMasks = [[0xFF, 0xFF, 0xFF, 0xFF]],
            },
            new ImageCodecInfo
            {
                Clsid = new Guid("557cf408-1a04-11d3-9a73-0000f81ef32e"),
                FormatID = ImageFormat.Webp.Guid,
                CodecName = "Built-in WEBP Codec",
                FormatDescription = "WEBP",
                FilenameExtension = "*.WEBP",
                MimeType = "image/webp",
                Flags = baseFlags,
                Version = DefaultCodecVersion,
                SignaturePatterns = [[0x52, 0x49, 0x46, 0x46]],
                SignatureMasks = [[0xFF, 0xFF, 0xFF, 0xFF]],
            },
        ];
    }
}
