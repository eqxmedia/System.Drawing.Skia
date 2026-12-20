namespace System.Drawing.Drawing2D;

/// <summary>Specifies the algorithm that is used when images are scaled or rotated.</summary>
public enum InterpolationMode
{
    Invalid = -1,
    Default = 0,
    Low = 1,
    High = 2,
    Bilinear = 3,
    Bicubic = 4,
    NearestNeighbor = 5,
    HighQualityBilinear = 6,
    HighQualityBicubic = 7,
}
