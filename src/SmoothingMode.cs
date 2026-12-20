namespace System.Drawing.Drawing2D;

/// <summary>
/// Specifies whether smoothing (antialiasing) is applied to lines and curves.
/// </summary>
public enum SmoothingMode
{
    Invalid = -1,
    Default = 0,
    HighSpeed = 1,
    HighQuality = 2,
    None = 3,
    AntiAlias = 4
}
