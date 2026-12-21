namespace System.Drawing.Drawing2D;

/// <summary>Specifies the type of point in a <see cref="GraphicsPath"/> object.</summary>
public enum PathPointType
{
    Start = 0,
    Line = 1,
    Bezier = 3,
    PathTypeMask = 7,
    DashMode = 16,
    PathMarker = 32,
    CloseSubpath = 128,
    Bezier3 = 3,
}
