using System.Collections;
using System.ComponentModel.Design.Serialization;
using System.Drawing.Printing;
using System.Globalization;
using Xunit;

namespace System.Drawing.Skia.Tests.Printing;

public sealed class MarginsConverterTests
{
    [Fact]
    public void CanConvertFromAndCanConvertTo_ReturnExpected()
    {
        var converter = new MarginsConverter();

        Assert.True(converter.CanConvertFrom(typeof(string)));
        Assert.False(converter.CanConvertFrom(typeof(int)));
        Assert.True(converter.CanConvertTo(typeof(string)));
        Assert.True(converter.CanConvertTo(typeof(InstanceDescriptor)));
        Assert.True(converter.GetCreateInstanceSupported());
    }

    [Fact]
    public void ConvertFromAndConvertTo_StringRoundTrip_Works()
    {
        var converter = new MarginsConverter();
        CultureInfo culture = CultureInfo.InvariantCulture;

        var margins = Assert.IsType<Margins>(converter.ConvertFrom(null, culture, "10, 20, 30, 40"));
        Assert.Equal(new Margins(10, 20, 30, 40), margins);

        string? text = converter.ConvertTo(null, culture, margins, typeof(string)) as string;
        Assert.Equal("10, 20, 30, 40", text);

        Assert.Null(converter.ConvertFrom(null, culture, "   "));
    }

    [Fact]
    public void ConvertFrom_InvalidInput_Throws()
    {
        var converter = new MarginsConverter();

        Assert.Throws<ArgumentException>(() => converter.ConvertFrom(null, CultureInfo.InvariantCulture, "10, 20"));
        Assert.Throws<NotSupportedException>(() => converter.ConvertFrom(null, CultureInfo.InvariantCulture, 123));
    }

    [Fact]
    public void ConvertTo_InstanceDescriptor_ReturnsValidDescriptor()
    {
        var converter = new MarginsConverter();
        var margins = new Margins(5, 15, 25, 35);

        var descriptor = Assert.IsType<InstanceDescriptor>(
            converter.ConvertTo(null, CultureInfo.InvariantCulture, margins, typeof(InstanceDescriptor)));
        var recreated = Assert.IsType<Margins>(descriptor.Invoke());
        Assert.Equal(margins, recreated);

        Assert.Throws<ArgumentNullException>(() => converter.ConvertTo(null, CultureInfo.InvariantCulture, margins, null!));
    }

    [Fact]
    public void CreateInstance_ValidAndInvalidDictionaries_BehavesAsExpected()
    {
        var converter = new MarginsConverter();
        var values = new Hashtable
        {
            ["Left"] = 12,
            ["Right"] = 34,
            ["Top"] = 56,
            ["Bottom"] = 78,
        };

        var created = Assert.IsType<Margins>(converter.CreateInstance(null, values));
        Assert.Equal(new Margins(12, 34, 56, 78), created);

        Assert.Throws<ArgumentNullException>(() => converter.CreateInstance(null, null!));
        Assert.Throws<ArgumentException>(() => converter.CreateInstance(null, new Hashtable { ["Left"] = "bad" }));
    }
}
