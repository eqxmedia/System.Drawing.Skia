namespace TypographyStudio.Core;

public sealed class TypographyParameters
{
    public string FontFamilyName { get; set; } = "Arial";
    public float FontSize { get; set; } = 16f;
    public float Angle { get; set; } = 18f;
    public float ColumnWidth { get; set; } = 215f;
    public float StrokeWidth { get; set; } = 2.0f;
    public int TrimmingIndex { get; set; } = 3; // EllipsisCharacter
    public int HotkeyIndex { get; set; } = 1; // Show
    public int ThemeIndex { get; set; } = 0; // Editorial Light
    public bool ShowMetricsOverlay { get; set; } = true;
    public bool UseTypographic { get; set; } = false;
    public bool LineLimit { get; set; } = true;
    public bool RightToLeft { get; set; } = true;
    public bool VerticalFlow { get; set; } = true;

    public TypographyParameters Clone() => (TypographyParameters)MemberwiseClone();
}
