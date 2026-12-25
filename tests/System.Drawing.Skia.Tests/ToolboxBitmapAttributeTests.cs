using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Skia.Tests;

public sealed class ToolboxBitmapAttributeTests
{
    [Fact]
    public void Default_HasNoImagesAndEqualsSelf()
    {
        Assert.NotNull(ToolboxBitmapAttribute.Default);
        Assert.True(ToolboxBitmapAttribute.Default.Equals(ToolboxBitmapAttribute.Default));
        Assert.Null(ToolboxBitmapAttribute.Default.GetImage((object?)null));
        Assert.Null(ToolboxBitmapAttribute.Default.GetImage(typeof(ToolboxBitmapAttributeTests)));
    }

    [Fact]
    public void Constructor_FromFile_LoadsSmallAndLargeImages()
    {
        string path = Path.Combine(Path.GetTempPath(), $"toolbox_{Guid.NewGuid():N}.png");
        try
        {
            using (var bmp = new Bitmap(16, 16))
            {
                using Graphics g = Graphics.FromImage(bmp);
                g.Clear(Color.CornflowerBlue);
                bmp.Save(path, ImageFormat.Png);
            }

            var attr = new ToolboxBitmapAttribute(path);

            using Image? small = attr.GetImage(this);
            using Image? large = attr.GetImage(this, large: true);

            Assert.NotNull(small);
            Assert.Equal(16, small.Width);
            Assert.Equal(16, small.Height);

            Assert.NotNull(large);
            Assert.Equal(32, large.Width);
            Assert.Equal(32, large.Height);
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    [Fact]
    public void EqualsAndGetHashCode_CompareTypeNameAndFile()
    {
        var a1 = new ToolboxBitmapAttribute(typeof(ToolboxBitmapAttributeTests), "Sample.bmp");
        var a2 = new ToolboxBitmapAttribute(typeof(ToolboxBitmapAttributeTests), "Sample.bmp");
        var b = new ToolboxBitmapAttribute(typeof(ToolboxBitmapAttributeTests), "Other.bmp");
        var c = new ToolboxBitmapAttribute(typeof(ToolboxBitmapAttributeTests));
        var f1 = new ToolboxBitmapAttribute("sample.png");
        var f2 = new ToolboxBitmapAttribute("sample.png");

        Assert.Equal(a1, a2);
        Assert.Equal(a1.GetHashCode(), a2.GetHashCode());
        Assert.NotEqual(a1, b);
        Assert.NotEqual(a1, c);
        Assert.Equal(f1, f2);
        Assert.Equal(f1.GetHashCode(), f2.GetHashCode());
        Assert.False(a1.Equals("not-an-attribute"));
    }

    [Fact]
    public void GetImageFromResource_ValidatesTypeAndReturnsNullWhenMissing()
    {
        Assert.Throws<ArgumentNullException>(() => ToolboxBitmapAttribute.GetImageFromResource(null!, "res", large: false));
        Assert.Null(ToolboxBitmapAttribute.GetImageFromResource(typeof(ToolboxBitmapAttributeTests), "NonExistentResource", large: false));
        Assert.Null(ToolboxBitmapAttribute.GetImageFromResource(typeof(ToolboxBitmapAttributeTests), null, large: true));
    }
}
