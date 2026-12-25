using System.Collections;
using System.ComponentModel;
using System.ComponentModel.Design.Serialization;
using System.Globalization;
using Xunit;

namespace System.Drawing.Skia.Tests;

public sealed class FontConverterTests
{
    private const string ArialFamily = "Arial";

    [Fact]
    public void CanConvertFromAndCanConvertTo_ReturnExpectedValues()
    {
        var converter = new FontConverter();

        Assert.True(converter.CanConvertFrom(typeof(string)));
        Assert.False(converter.CanConvertFrom(typeof(int)));
        Assert.True(converter.CanConvertTo(typeof(string)));
        Assert.True(converter.CanConvertTo(typeof(InstanceDescriptor)));
        Assert.False(converter.CanConvertTo(typeof(int)));
    }

    [Theory]
    [InlineData("Arial, 12pt", 12f, GraphicsUnit.Point, FontStyle.Regular)]
    [InlineData("Arial, 14px", 14f, GraphicsUnit.Pixel, FontStyle.Regular)]
    [InlineData("Arial, 1.5in", 1.5f, GraphicsUnit.Inch, FontStyle.Regular)]
    [InlineData("Arial, 4mm", 4f, GraphicsUnit.Millimeter, FontStyle.Regular)]
    [InlineData("Arial, 50doc", 50f, GraphicsUnit.Document, FontStyle.Regular)]
    [InlineData("Arial, 10world", 10f, GraphicsUnit.World, FontStyle.Regular)]
    [InlineData("Arial, 10display", 10f, GraphicsUnit.Display, FontStyle.Regular)]
    [InlineData("Arial, 12pt, style=Bold, Italic", 12f, GraphicsUnit.Point, FontStyle.Bold | FontStyle.Italic)]
    [InlineData("Arial, 12pt, Underline, Strikeout", 12f, GraphicsUnit.Point, FontStyle.Underline | FontStyle.Strikeout)]
    [InlineData("Arial", 8.25f, GraphicsUnit.Point, FontStyle.Regular)]
    [InlineData("Arial, notanumber", 8.25f, GraphicsUnit.Point, FontStyle.Regular)]
    public void ConvertFrom_ValidStrings_ReturnsExpectedFont(
        string input,
        float expectedSize,
        GraphicsUnit expectedUnit,
        FontStyle expectedStyle)
    {
        var converter = new FontConverter();
        using var font = (Font?)converter.ConvertFrom(null, CultureInfo.InvariantCulture, input);

        Assert.NotNull(font);
        Assert.Equal(ArialFamily, font.Name);
        Assert.Equal(expectedSize, font.Size, precision: 2);
        Assert.Equal(expectedUnit, font.Unit);
        Assert.Equal(expectedStyle, font.Style);
    }

    [Fact]
    public void ConvertFrom_EmptyStringAndUnsupportedType_BehaveCorrectly()
    {
        var converter = new FontConverter();

        Assert.Null(converter.ConvertFrom(null, CultureInfo.InvariantCulture, "   "));
        Assert.Throws<NotSupportedException>(() => converter.ConvertFrom(null, CultureInfo.InvariantCulture, 123));
    }

    [Theory]
    [InlineData(GraphicsUnit.Point, "pt")]
    [InlineData(GraphicsUnit.Pixel, "px")]
    [InlineData(GraphicsUnit.Inch, "in")]
    [InlineData(GraphicsUnit.Millimeter, "mm")]
    [InlineData(GraphicsUnit.Document, "doc")]
    [InlineData(GraphicsUnit.Display, "display")]
    [InlineData(GraphicsUnit.World, "world")]
    public void ConvertTo_String_FormatsUnitAndStyle(GraphicsUnit unit, string expectedUnitSuffix)
    {
        var converter = new FontConverter();
        using var regularFont = new Font(ArialFamily, 12f, FontStyle.Regular, unit);
        string? regularStr = converter.ConvertTo(null, CultureInfo.InvariantCulture, regularFont, typeof(string)) as string;

        Assert.NotNull(regularStr);
        Assert.Contains(ArialFamily, regularStr);
        Assert.Contains("12" + expectedUnitSuffix, regularStr);
        Assert.DoesNotContain("style=", regularStr);

        using var styledFont = new Font(ArialFamily, 12f, FontStyle.Bold | FontStyle.Italic, unit);
        string? styledStr = converter.ConvertTo(null, CultureInfo.InvariantCulture, styledFont, typeof(string)) as string;

        Assert.NotNull(styledStr);
        Assert.Contains("style=", styledStr);
        Assert.Contains("Bold", styledStr);
        Assert.Contains("Italic", styledStr);
    }

    [Fact]
    public void ConvertTo_InstanceDescriptorAndNullDestination_BehaveCorrectly()
    {
        var converter = new FontConverter();
        using var font = new Font(ArialFamily, 11f, FontStyle.Bold, GraphicsUnit.Pixel);

        var descriptor = converter.ConvertTo(null, CultureInfo.InvariantCulture, font, typeof(InstanceDescriptor)) as InstanceDescriptor;
        Assert.NotNull(descriptor);
        Assert.NotNull(descriptor.MemberInfo);
        Assert.Equal(4, descriptor.Arguments.Count);

        Assert.Throws<ArgumentNullException>(() => converter.ConvertTo(null, CultureInfo.InvariantCulture, font, null!));
    }

    [Fact]
    public void CreateInstanceAndProperties_WorkAsExpected()
    {
        var converter = new FontConverter();
        Assert.True(converter.GetCreateInstanceSupported(null));
        Assert.True(converter.GetPropertiesSupported(null));

        var values = new Hashtable
        {
            ["Name"] = ArialFamily,
            ["Size"] = 16f,
            ["Unit"] = GraphicsUnit.Pixel,
            ["Bold"] = true,
            ["Italic"] = true,
            ["Underline"] = true,
            ["Strikeout"] = true,
        };

        using var created = (Font)converter.CreateInstance(null, values);
        Assert.Equal(ArialFamily, created.Name);
        Assert.Equal(16f, created.Size);
        Assert.Equal(GraphicsUnit.Pixel, created.Unit);
        Assert.Equal(FontStyle.Bold | FontStyle.Italic | FontStyle.Underline | FontStyle.Strikeout, created.Style);

        using var defaultCreated = (Font)converter.CreateInstance(null, new Hashtable());
        Assert.Equal(8.25f, defaultCreated.Size);
        Assert.Equal(GraphicsUnit.Point, defaultCreated.Unit);

        Assert.Throws<ArgumentNullException>(() => converter.CreateInstance(null, null!));

        PropertyDescriptorCollection props = converter.GetProperties(null, created, null);
        Assert.NotNull(props);
        Assert.True(props.Count >= 3);
    }

    [Fact]
    public void FontNameConverter_StandardValuesAndConversion_WorkAsExpected()
    {
        var converter = new FontConverter.FontNameConverter();
        try
        {
            Assert.True(converter.CanConvertFrom(typeof(string)));
            Assert.False(converter.CanConvertFrom(typeof(int)));
            Assert.Equal(ArialFamily, converter.ConvertFrom(null, CultureInfo.InvariantCulture, ArialFamily));
            Assert.True(converter.GetStandardValuesSupported(null));
            Assert.False(converter.GetStandardValuesExclusive(null));

            TypeConverter.StandardValuesCollection values = converter.GetStandardValues(null);
            Assert.NotNull(values);
            Assert.True(values.Count > 0);
        }
        finally
        {
            ((IDisposable)converter).Dispose();
        }
    }

    [Fact]
    public void FontUnitConverter_GetStandardValues_ExcludesDisplay()
    {
        var converter = new FontConverter.FontUnitConverter();
        TypeConverter.StandardValuesCollection values = converter.GetStandardValues(null);

        Assert.NotNull(values);
        Assert.True(values.Count > 0);
        foreach (object? item in values)
        {
            Assert.NotEqual(GraphicsUnit.Display, item);
        }
    }
}
