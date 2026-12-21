namespace System.Drawing.Drawing2D;

/// <summary>Specifies how a texture or gradient is tiled when it is smaller than the area being filled.</summary>
public enum WrapMode
{
    Tile = 0,
    TileFlipX = 1,
    TileFlipY = 2,
    TileFlipXY = 3,
    Clamp = 4,
}
