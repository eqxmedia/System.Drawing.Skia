namespace System.Drawing.Imaging;

/// <summary>Identifies the available algorithms for dithering when a bitmap is converted.</summary>
public enum DitherType
{
    None = 0,
    Solid = 1,
    Ordered4x4 = 2,
    Ordered8x8 = 3,
    Ordered16x16 = 4,
    Spiral4x4 = 5,
    Spiral8x8 = 6,
    DualSpiral4x4 = 7,
    DualSpiral8x8 = 8,
    ErrorDiffusion = 9,
}
