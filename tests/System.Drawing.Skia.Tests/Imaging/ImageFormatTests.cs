using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Skia.Tests.Imaging;

public sealed class ImageFormatTests
{
    [Fact]
    public void BuiltInFormats_HaveDistinctGuidsAndExpectedToString()
    {
        (ImageFormat Format, string ExpectedName)[] builtIns =
        [
            (ImageFormat.MemoryBmp, "MemoryBMP"),
            (ImageFormat.Bmp, "Bmp"),
            (ImageFormat.Emf, "Emf"),
            (ImageFormat.Wmf, "Wmf"),
            (ImageFormat.Gif, "Gif"),
            (ImageFormat.Jpeg, "Jpeg"),
            (ImageFormat.Png, "Png"),
            (ImageFormat.Tiff, "Tiff"),
            (ImageFormat.Exif, "Exif"),
            (ImageFormat.Icon, "Icon"),
            (ImageFormat.Heif, "Heif"),
            (ImageFormat.Webp, "Webp"),
        ];

        var seenGuids = new HashSet<Guid>();
        foreach ((ImageFormat format, string expectedName) in builtIns)
        {
            Assert.NotEqual(Guid.Empty, format.Guid);
            Assert.True(seenGuids.Add(format.Guid));
            Assert.Equal(expectedName, format.ToString());
        }
    }

    [Fact]
    public void EqualityAndCustomFormat_WorkByGuid()
    {
        var samePng = new ImageFormat(ImageFormat.Png.Guid);
        Assert.Equal(ImageFormat.Png, samePng);
        Assert.Equal(ImageFormat.Png.GetHashCode(), samePng.GetHashCode());
        Assert.Equal("Png", samePng.ToString());

        Guid customGuid = new("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        var custom1 = new ImageFormat(customGuid);
        var custom2 = new ImageFormat(customGuid);

        Assert.Equal(custom1, custom2);
        Assert.Equal(custom1.GetHashCode(), custom2.GetHashCode());
        Assert.Equal($"[ImageFormat: {customGuid}]", custom1.ToString());
        Assert.NotEqual(ImageFormat.Png, custom1);
        Assert.False(custom1.Equals("not-a-format"));
    }
}
