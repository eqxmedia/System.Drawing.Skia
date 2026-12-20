namespace System.Drawing.Text;

/// <summary>
/// Specifies the quality of text rendering.
/// </summary>
public enum TextRenderingHint
{
    /// <summary>Each character is drawn using its glyph bitmap, with the system default rendering hint.</summary>
    SystemDefault = 0,

    /// <summary>Each character is drawn using its glyph bitmap. Hinting is used to improve character appearance.</summary>
    SingleBitPerPixelGridFit = 1,

    /// <summary>Each character is drawn using its glyph bitmap. Hinting is not used.</summary>
    SingleBitPerPixel = 2,

    /// <summary>Each character is drawn using its antialiased glyph bitmap with hinting.</summary>
    AntiAliasGridFit = 3,

    /// <summary>Each character is drawn using its antialiased glyph bitmap without hinting.</summary>
    AntiAlias = 4,

    /// <summary>Each character is drawn using its glyph ClearType bitmap with hinting.</summary>
    ClearTypeGridFit = 5,
}
