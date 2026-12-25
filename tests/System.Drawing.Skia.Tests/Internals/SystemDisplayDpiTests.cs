using System.Drawing.Internals;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class SystemDisplayDpiTests
{
    [Fact]
    public void GetDisplayDpi_ReturnsFiniteValuesWithinValidRange()
    {
        (float dpiX, float dpiY) = SystemDisplayDpi.GetDisplayDpi();

        Assert.True(float.IsFinite(dpiX));
        Assert.True(float.IsFinite(dpiY));
        Assert.InRange(dpiX, 48f, 480f);
        Assert.InRange(dpiY, 48f, 480f);
    }

    [Fact]
    public void DpiXAndDpiY_MatchGetDisplayDpi()
    {
        (float dpiX, float dpiY) = SystemDisplayDpi.GetDisplayDpi();

        Assert.Equal(dpiX, SystemDisplayDpi.DpiX);
        Assert.Equal(dpiY, SystemDisplayDpi.DpiY);
    }

    [Theory]
    [InlineData("Xft.dpi: 96", 96f)]
    [InlineData("Xft.dpi: 144.5", 144.5f)]
    [InlineData("  xft.dpi :  192  \n", 192f)]
    [InlineData("*customization: -color\nXft.antialias: 1\nXft.dpi: 120\nXft.hinting: 1", 120f)]
    [InlineData("Xft.dpi: 48", 48f)]
    [InlineData("Xft.dpi: 480", 480f)]
    [InlineData("Xft.dpi: 144\r\n", 144f)]
    public void TryParseXftDpi_ValidContent_ReturnsTrueAndParsedDpi(string xrdbContent, float expected)
    {
        bool parsed = SystemDisplayDpi.TryParseXftDpi(xrdbContent, out float dpi);

        Assert.True(parsed);
        Assert.Equal(expected, dpi);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Xft.antialias: 1\nXft.rgba: rgb")]
    [InlineData("Xft.dpi 120")]
    [InlineData("Xft.dpi: not-a-number")]
    [InlineData("Xft.dpi: 47.9")]
    [InlineData("Xft.dpi: 480.1")]
    [InlineData("Xft.dpi: NaN")]
    [InlineData("Xft.dpi: Infinity")]
    [InlineData("Xft.dpi: -96")]
    public void TryParseXftDpi_InvalidOrMissingContent_ReturnsFalseAndFallbackDpi(string xrdbContent)
    {
        bool parsed = SystemDisplayDpi.TryParseXftDpi(xrdbContent, out float dpi);

        Assert.False(parsed);
        Assert.Equal(SkiaExtensions.DefaultDpi, dpi);
    }

    [Fact]
    public void TryParseXftDpi_SkipsInvalidLineAndParsesSubsequentValidLine()
    {
        const string content = "Xft.dpi: invalid\nXft.dpi: 168";

        bool parsed = SystemDisplayDpi.TryParseXftDpi(content, out float dpi);

        Assert.True(parsed);
        Assert.Equal(168f, dpi);
    }
}
