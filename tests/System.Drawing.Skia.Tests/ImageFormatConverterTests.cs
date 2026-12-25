using System.ComponentModel;
using System.ComponentModel.Design.Serialization;
using System.Drawing.Imaging;
using System.Globalization;
using Xunit;

namespace System.Drawing.Skia.Tests;

public sealed class ImageFormatConverterTests
{
    [Fact]
    public void CanConvertFromAndTo_ReturnsExpectedValues()
    {
        var converter = new ImageFormatConverter();

        Assert.True(converter.CanConvertFrom(null, typeof(string)));
        Assert.False(converter.CanConvertFrom(null, typeof(int)));

        Assert.True(converter.CanConvertTo(null, typeof(string)));
        Assert.True(converter.CanConvertTo(null, typeof(InstanceDescriptor)));
        Assert.False(converter.CanConvertTo(null, typeof(int)));
    }

    [Theory]
    [InlineData("Png", "Png")]
    [InlineData(" jpeg ", "Jpeg")]
    [InlineData("BMP", "Bmp")]
    [InlineData("Gif", "Gif")]
    [InlineData("Tiff", "Tiff")]
    [InlineData("Webp", "Webp")]
    [InlineData("Icon", "Icon")]
    [InlineData("MemoryBmp", "MemoryBmp")]
    [InlineData("Emf", "Emf")]
    [InlineData("Wmf", "Wmf")]
    [InlineData("Exif", "Exif")]
    [InlineData("Heif", "Heif")]
    public void ConvertFromAndTo_KnownFormatNames_RoundTrip(string input, string expectedName)
    {
        var converter = new ImageFormatConverter();

        ImageFormat format = Assert.IsType<ImageFormat>(converter.ConvertFrom(null, CultureInfo.InvariantCulture, input));
        string name = Assert.IsType<string>(converter.ConvertTo(null, CultureInfo.InvariantCulture, format, typeof(string)));

        Assert.Equal(expectedName, name);
    }

    [Fact]
    public void ConvertFromAndTo_CustomGuid_RoundTrips()
    {
        var converter = new ImageFormatConverter();
        Guid customGuid = new("12345678-1234-5678-9abc-def012345678");

        ImageFormat format = Assert.IsType<ImageFormat>(converter.ConvertFrom(null, CultureInfo.InvariantCulture, customGuid.ToString()));
        Assert.Equal(customGuid, format.Guid);

        string asString = Assert.IsType<string>(converter.ConvertTo(null, CultureInfo.InvariantCulture, format, typeof(string)));
        Assert.Equal(customGuid.ToString(), asString);
    }

    [Fact]
    public void ConvertTo_InstanceDescriptor_WorksForKnownAndCustomFormats()
    {
        var converter = new ImageFormatConverter();

        InstanceDescriptor knownDesc = Assert.IsType<InstanceDescriptor>(
            converter.ConvertTo(null, CultureInfo.InvariantCulture, ImageFormat.Png, typeof(InstanceDescriptor)));
        Assert.Equal(ImageFormat.Png, knownDesc.Invoke());

        var custom = new ImageFormat(new Guid("87654321-4321-8765-cba9-876543210fed"));
        InstanceDescriptor customDesc = Assert.IsType<InstanceDescriptor>(
            converter.ConvertTo(null, CultureInfo.InvariantCulture, custom, typeof(InstanceDescriptor)));
        Assert.Equal(custom, customDesc.Invoke());
    }

    [Fact]
    public void GetStandardValues_ReturnsAllKnownFormats()
    {
        var converter = new ImageFormatConverter();

        Assert.True(converter.GetStandardValuesSupported(null));
        TypeConverter.StandardValuesCollection values = converter.GetStandardValues(null);

        Assert.Equal(12, values.Count);
        Assert.Contains(ImageFormat.Png, values.Cast<ImageFormat>());
        Assert.Contains(ImageFormat.Tiff, values.Cast<ImageFormat>());
        Assert.Contains(ImageFormat.Webp, values.Cast<ImageFormat>());
    }

    [Fact]
    public void InvalidArguments_ThrowExpectedExceptions()
    {
        var converter = new ImageFormatConverter();

        Assert.Throws<ArgumentNullException>(() => converter.ConvertTo(null, CultureInfo.InvariantCulture, ImageFormat.Png, null!));
        Assert.Throws<NotSupportedException>(() => converter.ConvertFrom(null, CultureInfo.InvariantCulture, "NotAFormatOrGuid"));
        Assert.Throws<NotSupportedException>(() => converter.ConvertTo(null, CultureInfo.InvariantCulture, ImageFormat.Png, typeof(int)));
    }
}
