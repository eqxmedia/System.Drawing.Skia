namespace System.Drawing.Imaging;

/// <summary>
/// Specifies the attributes of a bitmap image.
/// </summary>
public sealed class BitmapData
{
    /// <summary>Initializes a new instance of the <see cref="BitmapData"/> class.</summary>
    public BitmapData()
    {
    }

    /// <summary>Gets or sets the pixel width of the <see cref="Bitmap"/> object.</summary>
    public int Width { get; set; }

    /// <summary>Gets or sets the pixel height of the <see cref="Bitmap"/> object.</summary>
    public int Height { get; set; }

    /// <summary>Gets or sets the stride width (also called scan width) of the <see cref="Bitmap"/> object.</summary>
    public int Stride { get; set; }

    /// <summary>Gets or sets the format of the pixel information in the <see cref="Bitmap"/> object that returned this <see cref="BitmapData"/> object.</summary>
    public PixelFormat PixelFormat { get; set; }

    /// <summary>Gets or sets the address of the first pixel data in the bitmap.</summary>
    public IntPtr Scan0 { get; set; }

    /// <summary>Reserved. Do not use.</summary>
    public int Reserved { get; set; }
}
