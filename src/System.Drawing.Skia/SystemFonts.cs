namespace System.Drawing;

/// <summary>
/// Specifies the fonts used to display text in Windows display elements.
/// </summary>
public static class SystemFonts
{
    private const string DefaultFontFamilyName = "Tahoma";
    private const float DefaultFontSizePoints = 8.25f;

    /// <summary>Gets the default font that applications can use for dialog boxes and forms.</summary>
    public static Font DefaultFont => new(DefaultFontFamilyName, DefaultFontSizePoints, FontStyle.Regular);

    /// <summary>Gets the font used in message boxes.</summary>
    public static Font MessageBoxFont => new(DefaultFontFamilyName, DefaultFontSizePoints, FontStyle.Regular);

    /// <summary>Gets the font used to display text in the title bars of windows.</summary>
    public static Font CaptionFont => new(DefaultFontFamilyName, DefaultFontSizePoints, FontStyle.Regular);

    /// <summary>Gets the font used to display text in the title bars of small windows.</summary>
    public static Font SmallCaptionFont => new(DefaultFontFamilyName, DefaultFontSizePoints, FontStyle.Regular);

    /// <summary>Gets the font used for menus.</summary>
    public static Font MenuFont => new(DefaultFontFamilyName, DefaultFontSizePoints, FontStyle.Regular);

    /// <summary>Gets the font used to display text in status bars.</summary>
    public static Font StatusFont => new(DefaultFontFamilyName, DefaultFontSizePoints, FontStyle.Regular);

    /// <summary>Gets the font used by dialog boxes.</summary>
    public static Font DialogFont => new(DefaultFontFamilyName, DefaultFontSizePoints, FontStyle.Regular);

    /// <summary>Gets the font used for icon titles.</summary>
    public static Font IconTitleFont => new(DefaultFontFamilyName, DefaultFontSizePoints, FontStyle.Regular);

    /// <summary>Returns a font object that corresponds to the specified system font name.</summary>
    public static Font? GetFontByName(string systemFontName)
    {
        return systemFontName switch
        {
            nameof(CaptionFont) => CaptionFont,
            nameof(DefaultFont) => DefaultFont,
            nameof(DialogFont) => DialogFont,
            nameof(IconTitleFont) => IconTitleFont,
            nameof(MenuFont) => MenuFont,
            nameof(MessageBoxFont) => MessageBoxFont,
            nameof(SmallCaptionFont) => SmallCaptionFont,
            nameof(StatusFont) => StatusFont,
            _ => null,
        };
    }
}
