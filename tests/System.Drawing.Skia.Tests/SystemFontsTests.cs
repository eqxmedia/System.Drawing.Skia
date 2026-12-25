using Xunit;

namespace System.Drawing.Skia.Tests;

public sealed class SystemFontsTests
{
    [Fact]
    public void StaticFontProperties_ReturnValidFonts()
    {
        Font[] fonts =
        [
            SystemFonts.DefaultFont,
            SystemFonts.MessageBoxFont,
            SystemFonts.CaptionFont,
            SystemFonts.SmallCaptionFont,
            SystemFonts.MenuFont,
            SystemFonts.StatusFont,
            SystemFonts.DialogFont,
            SystemFonts.IconTitleFont,
        ];

        foreach (Font font in fonts)
        {
            using (font)
            {
                Assert.False(string.IsNullOrWhiteSpace(font.Name));
                Assert.True(font.Size > 0f);
                Assert.Equal(FontStyle.Regular, font.Style);
            }
        }
    }

    [Theory]
    [InlineData(nameof(SystemFonts.CaptionFont))]
    [InlineData(nameof(SystemFonts.DefaultFont))]
    [InlineData(nameof(SystemFonts.DialogFont))]
    [InlineData(nameof(SystemFonts.IconTitleFont))]
    [InlineData(nameof(SystemFonts.MenuFont))]
    [InlineData(nameof(SystemFonts.MessageBoxFont))]
    [InlineData(nameof(SystemFonts.SmallCaptionFont))]
    [InlineData(nameof(SystemFonts.StatusFont))]
    public void GetFontByName_KnownSystemFontNames_ReturnFont(string systemFontName)
    {
        using Font? font = SystemFonts.GetFontByName(systemFontName);
        Assert.NotNull(font);
        Assert.True(font.Size > 0f);
    }

    [Theory]
    [InlineData("UnknownFont")]
    [InlineData("")]
    [InlineData("defaultfont")]
    public void GetFontByName_UnknownNames_ReturnNull(string unknownName)
    {
        Font? font = SystemFonts.GetFontByName(unknownName);
        Assert.Null(font);
    }
}
