namespace System.Drawing.Imaging;

/// <summary>Specifies the type of color data in the system palette.</summary>
[Flags]
public enum PaletteFlags
{
    HasAlpha = 1,
    GrayScale = 2,
    Halftone = 4,
}
