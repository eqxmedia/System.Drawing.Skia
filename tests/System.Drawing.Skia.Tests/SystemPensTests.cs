using System.Drawing;
using Xunit;

namespace System.Drawing.Skia.Tests;

public sealed class SystemPensTests
{
    [Fact]
    public void AllSystemPens_HaveExpectedColorsAndAreCached()
    {
        (Pen Pen, Color Expected)[] entries =
        [
            (SystemPens.ActiveBorder, SystemColors.ActiveBorder),
            (SystemPens.ActiveCaption, SystemColors.ActiveCaption),
            (SystemPens.ActiveCaptionText, SystemColors.ActiveCaptionText),
            (SystemPens.AppWorkspace, SystemColors.AppWorkspace),
            (SystemPens.ButtonFace, SystemColors.ButtonFace),
            (SystemPens.ButtonHighlight, SystemColors.ButtonHighlight),
            (SystemPens.ButtonShadow, SystemColors.ButtonShadow),
            (SystemPens.Control, SystemColors.Control),
            (SystemPens.ControlText, SystemColors.ControlText),
            (SystemPens.ControlDark, SystemColors.ControlDark),
            (SystemPens.ControlDarkDark, SystemColors.ControlDarkDark),
            (SystemPens.ControlLight, SystemColors.ControlLight),
            (SystemPens.ControlLightLight, SystemColors.ControlLightLight),
            (SystemPens.Desktop, SystemColors.Desktop),
            (SystemPens.GradientActiveCaption, SystemColors.GradientActiveCaption),
            (SystemPens.GradientInactiveCaption, SystemColors.GradientInactiveCaption),
            (SystemPens.GrayText, SystemColors.GrayText),
            (SystemPens.Highlight, SystemColors.Highlight),
            (SystemPens.HighlightText, SystemColors.HighlightText),
            (SystemPens.HotTrack, SystemColors.HotTrack),
            (SystemPens.InactiveBorder, SystemColors.InactiveBorder),
            (SystemPens.InactiveCaption, SystemColors.InactiveCaption),
            (SystemPens.InactiveCaptionText, SystemColors.InactiveCaptionText),
            (SystemPens.Info, SystemColors.Info),
            (SystemPens.InfoText, SystemColors.InfoText),
            (SystemPens.Menu, SystemColors.Menu),
            (SystemPens.MenuBar, SystemColors.MenuBar),
            (SystemPens.MenuHighlight, SystemColors.MenuHighlight),
            (SystemPens.MenuText, SystemColors.MenuText),
            (SystemPens.ScrollBar, SystemColors.ScrollBar),
            (SystemPens.Window, SystemColors.Window),
            (SystemPens.WindowFrame, SystemColors.WindowFrame),
            (SystemPens.WindowText, SystemColors.WindowText),
        ];

        foreach ((Pen pen, Color expected) in entries)
        {
            Assert.NotNull(pen);
            Assert.Equal(expected, pen.Color);
            Assert.Equal(1f, pen.Width);
        }

        Assert.Same(SystemPens.WindowText, SystemPens.FromSystemColor(SystemColors.WindowText));
    }

    [Fact]
    public void FromSystemColor_NonSystemColor_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => SystemPens.FromSystemColor(Color.Blue));
    }
}
