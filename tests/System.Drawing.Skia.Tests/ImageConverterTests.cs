using System.ComponentModel;
using System.Globalization;
using Xunit;

namespace System.Drawing.Skia.Tests;

public sealed class ImageConverterTests
{
    [Fact]
    public void CanConvertFromAndTo_ReturnsExpectedValues()
    {
        var converter = new ImageConverter();

        Assert.True(converter.CanConvertFrom(null, typeof(byte[])));
        Assert.False(converter.CanConvertFrom(null, typeof(int)));

        Assert.True(converter.CanConvertTo(null, typeof(byte[])));
        Assert.True(converter.CanConvertTo(null, typeof(string)));
        Assert.False(converter.CanConvertTo(null, typeof(int)));
    }

    [Fact]
    public void ConvertToAndFromByteArray_RoundTripsImage()
    {
        var converter = new ImageConverter();
        using var source = new Bitmap(10, 8);
        source.SetPixel(2, 3, Color.MediumSeaGreen);

        byte[] bytes = Assert.IsType<byte[]>(converter.ConvertTo(null, CultureInfo.InvariantCulture, source, typeof(byte[])));
        Assert.NotEmpty(bytes);

        using var restored = Assert.IsType<Bitmap>(converter.ConvertFrom(null, CultureInfo.InvariantCulture, bytes));
        Assert.Equal(10, restored.Width);
        Assert.Equal(8, restored.Height);
        Assert.Equal(Color.MediumSeaGreen.ToArgb(), restored.GetPixel(2, 3).ToArgb());
    }

    [Fact]
    public void ConvertTo_NullValue_ReturnsExpectedDefaults()
    {
        var converter = new ImageConverter();

        Assert.Equal("(none)", converter.ConvertTo(null, CultureInfo.InvariantCulture, null, typeof(string)));
        byte[] empty = Assert.IsType<byte[]>(converter.ConvertTo(null, CultureInfo.InvariantCulture, null, typeof(byte[])));
        Assert.Empty(empty);
    }

    [Fact]
    public void ConvertTo_String_ReturnsImageToString()
    {
        var converter = new ImageConverter();
        using var bmp = new Bitmap(4, 4);

        object? text = converter.ConvertTo(null, CultureInfo.InvariantCulture, bmp, typeof(string));
        Assert.Equal(bmp.ToString(), text);
    }

    [Fact]
    public void GetProperties_IsSupportedAndReturnsImageProperties()
    {
        var converter = new ImageConverter();
        using var bmp = new Bitmap(4, 4);

        Assert.True(converter.GetPropertiesSupported(null));
        PropertyDescriptorCollection props = converter.GetProperties(null, bmp, null);

        Assert.NotNull(props);
        Assert.NotNull(props["Width"]);
        Assert.NotNull(props["Height"]);
    }

    [Fact]
    public void UnsupportedConversions_ThrowExpectedExceptions()
    {
        var converter = new ImageConverter();
        using var bmp = new Bitmap(4, 4);

        Assert.Throws<ArgumentNullException>(() => converter.ConvertTo(null, CultureInfo.InvariantCulture, bmp, null!));
        Assert.Throws<NotSupportedException>(() => converter.ConvertFrom(null, CultureInfo.InvariantCulture, 123));
        Assert.Throws<NotSupportedException>(() => converter.ConvertTo(null, CultureInfo.InvariantCulture, bmp, typeof(int)));
    }
}
