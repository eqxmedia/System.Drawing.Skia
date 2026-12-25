using System.Drawing;
using Xunit;

namespace System.Drawing.Skia.Tests;

public sealed class SystemBrushesTests
{
    [Fact]
    public void AllSystemBrushes_HaveExpectedColorsAndAreCached()
    {
        (Brush Brush, Color Expected)[] entries =
        [
            (SystemBrushes.ActiveBorder, SystemColors.ActiveBorder),
            (SystemBrushes.ActiveCaption, SystemColors.ActiveCaption),
            (SystemBrushes.ActiveCaptionText, SystemColors.ActiveCaptionText),
            (SystemBrushes.AppWorkspace, SystemColors.AppWorkspace),
            (SystemBrushes.ButtonFace, SystemColors.ButtonFace),
            (SystemBrushes.ButtonHighlight, SystemColors.ButtonHighlight),
            (SystemBrushes.ButtonShadow, SystemColors.ButtonShadow),
            (SystemBrushes.Control, SystemColors.Control),
            (SystemBrushes.ControlLightLight, SystemColors.ControlLightLight),
            (SystemBrushes.ControlLight, SystemColors.ControlLight),
            (SystemBrushes.ControlDark, SystemColors.ControlDark),
            (SystemBrushes.ControlDarkDark, SystemColors.ControlDarkDark),
            (SystemBrushes.ControlText, SystemColors.ControlText),
            (SystemBrushes.Desktop, SystemColors.Desktop),
            (SystemBrushes.GradientActiveCaption, SystemColors.GradientActiveCaption),
            (SystemBrushes.GradientInactiveCaption, SystemColors.GradientInactiveCaption),
            (SystemBrushes.GrayText, SystemColors.GrayText),
            (SystemBrushes.Highlight, SystemColors.Highlight),
            (SystemBrushes.HighlightText, SystemColors.HighlightText),
            (SystemBrushes.HotTrack, SystemColors.HotTrack),
            (SystemBrushes.InactiveCaption, SystemColors.InactiveCaption),
            (SystemBrushes.InactiveBorder, SystemColors.InactiveBorder),
            (SystemBrushes.InactiveCaptionText, SystemColors.InactiveCaptionText),
            (SystemBrushes.Info, SystemColors.Info),
            (SystemBrushes.InfoText, SystemColors.InfoText),
            (SystemBrushes.Menu, SystemColors.Menu),
            (SystemBrushes.MenuBar, SystemColors.MenuBar),
            (SystemBrushes.MenuHighlight, SystemColors.MenuHighlight),
            (SystemBrushes.MenuText, SystemColors.MenuText),
            (SystemBrushes.ScrollBar, SystemColors.ScrollBar),
            (SystemBrushes.Window, SystemColors.Window),
            (SystemBrushes.WindowFrame, SystemColors.WindowFrame),
            (SystemBrushes.WindowText, SystemColors.WindowText),
        ];

        foreach ((Brush brush, Color expected) in entries)
        {
            SolidBrush solid = Assert.IsType<SolidBrush>(brush);
            Assert.Equal(expected, solid.Color);
        }

        Assert.Same(SystemBrushes.Window, SystemBrushes.FromSystemColor(SystemColors.Window));
    }

    [Fact]
    public void FromSystemColor_NonSystemColor_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => SystemBrushes.FromSystemColor(Color.Red));
    }
}
