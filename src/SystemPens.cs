using System.Collections.Concurrent;

namespace System.Drawing;

/// <summary>
/// Each property of the <see cref="SystemPens"/> class is a <see cref="Pen"/> that is the color of a Windows display element and that has a width of 1 pixel.
/// </summary>
public static class SystemPens
{
    private static readonly ConcurrentDictionary<Color, Pen> s_cache = new();

    public static Pen ActiveBorder => FromSystemColor(SystemColors.ActiveBorder);
    public static Pen ActiveCaption => FromSystemColor(SystemColors.ActiveCaption);
    public static Pen ActiveCaptionText => FromSystemColor(SystemColors.ActiveCaptionText);
    public static Pen AppWorkspace => FromSystemColor(SystemColors.AppWorkspace);
    public static Pen ButtonFace => FromSystemColor(SystemColors.ButtonFace);
    public static Pen ButtonHighlight => FromSystemColor(SystemColors.ButtonHighlight);
    public static Pen ButtonShadow => FromSystemColor(SystemColors.ButtonShadow);
    public static Pen Control => FromSystemColor(SystemColors.Control);
    public static Pen ControlText => FromSystemColor(SystemColors.ControlText);
    public static Pen ControlDark => FromSystemColor(SystemColors.ControlDark);
    public static Pen ControlDarkDark => FromSystemColor(SystemColors.ControlDarkDark);
    public static Pen ControlLight => FromSystemColor(SystemColors.ControlLight);
    public static Pen ControlLightLight => FromSystemColor(SystemColors.ControlLightLight);
    public static Pen Desktop => FromSystemColor(SystemColors.Desktop);
    public static Pen GradientActiveCaption => FromSystemColor(SystemColors.GradientActiveCaption);
    public static Pen GradientInactiveCaption => FromSystemColor(SystemColors.GradientInactiveCaption);
    public static Pen GrayText => FromSystemColor(SystemColors.GrayText);
    public static Pen Highlight => FromSystemColor(SystemColors.Highlight);
    public static Pen HighlightText => FromSystemColor(SystemColors.HighlightText);
    public static Pen HotTrack => FromSystemColor(SystemColors.HotTrack);
    public static Pen InactiveBorder => FromSystemColor(SystemColors.InactiveBorder);
    public static Pen InactiveCaption => FromSystemColor(SystemColors.InactiveCaption);
    public static Pen InactiveCaptionText => FromSystemColor(SystemColors.InactiveCaptionText);
    public static Pen Info => FromSystemColor(SystemColors.Info);
    public static Pen InfoText => FromSystemColor(SystemColors.InfoText);
    public static Pen Menu => FromSystemColor(SystemColors.Menu);
    public static Pen MenuBar => FromSystemColor(SystemColors.MenuBar);
    public static Pen MenuHighlight => FromSystemColor(SystemColors.MenuHighlight);
    public static Pen MenuText => FromSystemColor(SystemColors.MenuText);
    public static Pen ScrollBar => FromSystemColor(SystemColors.ScrollBar);
    public static Pen Window => FromSystemColor(SystemColors.Window);
    public static Pen WindowFrame => FromSystemColor(SystemColors.WindowFrame);
    public static Pen WindowText => FromSystemColor(SystemColors.WindowText);

    /// <summary>Creates a <see cref="Pen"/> from the specified <see cref="Color"/>.</summary>
    public static Pen FromSystemColor(Color c)
    {
        if (!c.IsSystemColor)
        {
            throw new ArgumentException($"The color {c} is not a system color.", nameof(c));
        }

        return s_cache.GetOrAdd(c, static color => new Pen(color));
    }
}
