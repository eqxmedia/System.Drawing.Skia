using System.Drawing.Text;
using Xunit;

namespace System.Drawing.Skia.Tests;

public sealed class FontFamilyTests
{
    [Fact]
    public void Constructors_GenericFamiliesAndName_SetExpectedNames()
    {
        using var sans = new FontFamily(GenericFontFamilies.SansSerif);
        using var serif = new FontFamily(GenericFontFamilies.Serif);
        using var mono = new FontFamily(GenericFontFamilies.Monospace);
        using var fallback = new FontFamily((GenericFontFamilies)999);
        using var named = new FontFamily("Arial");
        using var withNullCollection = new FontFamily("Arial", null);

        Assert.Equal(FontFamily.GenericSansSerif.Name, sans.Name);
        Assert.Equal(FontFamily.GenericSerif.Name, serif.Name);
        Assert.Equal(FontFamily.GenericMonospace.Name, mono.Name);
        Assert.Equal(FontFamily.GenericSansSerif.Name, fallback.Name);
        Assert.Equal("Arial", named.Name);
        Assert.Equal("Arial", withNullCollection.Name);
        Assert.False(named.IsPrivateCollection);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_NullOrWhitespaceName_ThrowsArgumentException(string? invalidName)
    {
        Assert.ThrowsAny<ArgumentException>(() => new FontFamily(invalidName!));
        Assert.ThrowsAny<ArgumentException>(() => new FontFamily(invalidName!, null));
    }

    [Fact]
    public void StaticGenericProperties_ReturnExpectedNames()
    {
        using FontFamily sans = FontFamily.GenericSansSerif;
        using FontFamily serif = FontFamily.GenericSerif;
        using FontFamily mono = FontFamily.GenericMonospace;

        Assert.False(string.IsNullOrWhiteSpace(sans.Name));
        Assert.False(string.IsNullOrWhiteSpace(serif.Name));
        Assert.False(string.IsNullOrWhiteSpace(mono.Name));
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal("Microsoft Sans Serif", sans.Name);
            Assert.Equal("Times New Roman", serif.Name);
            Assert.Equal("Courier New", mono.Name);
        }
    }

    [Fact]
    public void FamiliesAndGetFamilies_ReturnNonEmptyArrays()
    {
        FontFamily[] families = FontFamily.Families;
        Assert.NotEmpty(families);
        foreach (FontFamily family in families)
        {
            Assert.False(string.IsNullOrWhiteSpace(family.Name));
            family.Dispose();
        }

        using var bmp = new Bitmap(16, 16);
        using Graphics g = Graphics.FromImage(bmp);
#pragma warning disable CS0618 // Testing obsolete System.Drawing.Common API compatibility
        FontFamily[] gFamilies = FontFamily.GetFamilies(g);
        Assert.NotEmpty(gFamilies);
        foreach (FontFamily family in gFamilies)
        {
            family.Dispose();
        }

        Assert.Throws<ArgumentNullException>(() => FontFamily.GetFamilies(null!));
#pragma warning restore CS0618
    }

    [Theory]
    [InlineData(FontStyle.Regular)]
    [InlineData(FontStyle.Bold)]
    [InlineData(FontStyle.Italic)]
    [InlineData(FontStyle.Bold | FontStyle.Italic)]
    [InlineData(FontStyle.Underline)]
    [InlineData(FontStyle.Strikeout)]
    public void MetricsAndStyleAvailability_ReturnPositiveValues(FontStyle style)
    {
        using FontFamily family = FontFamily.GenericSansSerif;

        Assert.True(family.IsStyleAvailable(style));
        int emHeight = family.GetEmHeight(style);
        int cellAscent = family.GetCellAscent(style);
        int cellDescent = family.GetCellDescent(style);
        int lineSpacing = family.GetLineSpacing(style);

        Assert.True(emHeight > 0);
        Assert.True(cellAscent > 0);
        Assert.True(cellDescent >= 0);
        Assert.True(lineSpacing > 0);
        Assert.Equal(family.Name, family.GetName(0));
    }

    [Fact]
    public void EqualsGetHashCodeToStringDispose_BehaveCorrectly()
    {
        using var f1 = new FontFamily("Arial");
        using var f2 = new FontFamily("arial");
        using var f3 = new FontFamily("Tahoma");

        Assert.Equal(f1, f2);
        Assert.Equal(f1.GetHashCode(), f2.GetHashCode());
        Assert.NotEqual(f1, f3);
        Assert.False(f1.Equals(null));
        Assert.False(f1.Equals("Arial"));
        Assert.Equal("[FontFamily: Name=Arial]", f1.ToString());

        Assert.False(f1.IsDisposed);
        f1.Dispose();
        Assert.True(f1.IsDisposed);
    }
}
