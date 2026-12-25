using System.Globalization;
using Xunit;

namespace System.Drawing.Skia.Tests;

public sealed class IconConverterTests
{
    [Fact]
    public void CanConvertFromAndTo_ReturnsExpectedValues()
    {
        var converter = new IconConverter();

        Assert.True(converter.CanConvertFrom(null, typeof(byte[])));
        Assert.False(converter.CanConvertFrom(null, typeof(int)));

        Assert.True(converter.CanConvertTo(null, typeof(Image)));
        Assert.True(converter.CanConvertTo(null, typeof(Bitmap)));
        Assert.True(converter.CanConvertTo(null, typeof(byte[])));
        Assert.True(converter.CanConvertTo(null, typeof(string)));
        Assert.False(converter.CanConvertTo(null, typeof(int)));
    }

    [Fact]
    public void ConvertToAndFromByteArray_RoundTripsIcon()
    {
        var converter = new IconConverter();
        using Icon source = SystemIcons.GetStockIcon(StockIconId.Info, 24);

        byte[] bytes = Assert.IsType<byte[]>(converter.ConvertTo(null, CultureInfo.InvariantCulture, source, typeof(byte[])));
        Assert.NotEmpty(bytes);

        using Icon restored = Assert.IsType<Icon>(converter.ConvertFrom(null, CultureInfo.InvariantCulture, bytes));
        Assert.Equal(24, restored.Width);
        Assert.Equal(24, restored.Height);
    }

    [Fact]
    public void ConvertTo_BitmapImageAndString_ReturnsExpectedValues()
    {
        var converter = new IconConverter();
        using Icon source = SystemIcons.GetStockIcon(StockIconId.Warning, 16);

        using Bitmap asBitmap = Assert.IsType<Bitmap>(converter.ConvertTo(null, CultureInfo.InvariantCulture, source, typeof(Bitmap)));
        Assert.Equal(16, asBitmap.Width);
        Assert.Equal(16, asBitmap.Height);

        using Image asImage = Assert.IsAssignableFrom<Image>(converter.ConvertTo(null, CultureInfo.InvariantCulture, source, typeof(Image)));
        Assert.Equal(16, asImage.Width);

        Assert.Equal("(Icon)", converter.ConvertTo(null, CultureInfo.InvariantCulture, source, typeof(string)));
        Assert.Equal("(none)", converter.ConvertTo(null, CultureInfo.InvariantCulture, null, typeof(string)));
    }

    [Fact]
    public void InvalidArguments_ThrowExpectedExceptions()
    {
        var converter = new IconConverter();
        using Icon source = SystemIcons.GetStockIcon(StockIconId.Error, 16);

        Assert.Throws<ArgumentNullException>(() => converter.ConvertTo(null, CultureInfo.InvariantCulture, source, null!));
        Assert.Throws<NotSupportedException>(() => converter.ConvertFrom(null, CultureInfo.InvariantCulture, 42));
        Assert.Throws<NotSupportedException>(() => converter.ConvertTo(null, CultureInfo.InvariantCulture, source, typeof(int)));
    }
}
