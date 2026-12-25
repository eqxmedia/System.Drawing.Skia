using System.Drawing.Imaging;
using System.Runtime.Serialization;
using Xunit;

namespace System.Drawing.Skia.Tests;

public sealed class IconTests
{
    [Fact]
    public void Constructors_FromStreamAndSize_DecodeAndResizeIcon()
    {
        byte[] pngBytes = CreatePngBytes(32, 32, Color.Crimson);

        using var s1 = new MemoryStream(pngBytes);
        using var iconDefault = new Icon(s1);
        Assert.Equal(32, iconDefault.Width);
        Assert.Equal(32, iconDefault.Height);
        Assert.Equal(new Size(32, 32), iconDefault.Size);
        Assert.NotEqual(IntPtr.Zero, iconDefault.Handle);
        Assert.Equal("(Icon)", iconDefault.ToString());

        using var s2 = new MemoryStream(pngBytes);
        using var iconSized = new Icon(s2, new Size(16, 16));
        Assert.Equal(16, iconSized.Width);
        Assert.Equal(16, iconSized.Height);

        using var s3 = new MemoryStream(pngBytes);
        using var iconWH = new Icon(s3, 24, 24);
        Assert.Equal(24, iconWH.Width);
        Assert.Equal(24, iconWH.Height);
    }

    [Fact]
    public void Constructors_FromFile_DecodeAndResizeIcon()
    {
        string path = Path.Combine(Path.GetTempPath(), $"icon_test_{Guid.NewGuid():N}.png");
        try
        {
            File.WriteAllBytes(path, CreatePngBytes(20, 20, Color.ForestGreen));

            using var iconDefault = new Icon(path);
            Assert.Equal(32, iconDefault.Width);
            Assert.Equal(32, iconDefault.Height);

            using var iconSize = new Icon(path, new Size(16, 16));
            Assert.Equal(16, iconSize.Width);
            Assert.Equal(16, iconSize.Height);

            using var iconWH = new Icon(path, 48, 48);
            Assert.Equal(48, iconWH.Width);
            Assert.Equal(48, iconWH.Height);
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
    public void Constructors_FromOriginalIcon_ResizeCorrectly()
    {
        using var sourceStream = new MemoryStream(CreatePngBytes(32, 32, Color.RoyalBlue));
        using var original = new Icon(sourceStream);
        using var resizedBySize = new Icon(original, new Size(16, 16));
        using var resizedByDims = new Icon(original, 24, 24);

        Assert.Equal(new Size(16, 16), resizedBySize.Size);
        Assert.Equal(new Size(24, 24), resizedByDims.Size);
    }

    [Fact]
    public void Save_ToBitmap_AndClone_RoundTripPixels()
    {
        using var sourceStream = new MemoryStream(CreatePngBytes(16, 16, Color.DarkOrange));
        using var icon = new Icon(sourceStream);

        using var outStream = new MemoryStream();
        icon.Save(outStream);
        Assert.True(outStream.Length > 0);

        outStream.Position = 0;
        using var reloaded = new Icon(outStream);
        Assert.Equal(new Size(16, 16), reloaded.Size);

        using Bitmap bmp = reloaded.ToBitmap();
        Assert.Equal(16, bmp.Width);
        Assert.Equal(16, bmp.Height);
        Assert.Equal(Color.DarkOrange.ToArgb(), bmp.GetPixel(8, 8).ToArgb());

        using var cloned = Assert.IsType<Icon>(icon.Clone());
        Assert.NotSame(icon, cloned);
        Assert.Equal(icon.Size, cloned.Size);
    }

    [Fact]
    public void FromHandle_ValidAndZeroHandle_BehavesAsExpected()
    {
        Assert.Throws<ArgumentException>(() => Icon.FromHandle(IntPtr.Zero));

        using Icon fromHandle = Icon.FromHandle(new IntPtr(42));
        Assert.Equal(32, fromHandle.Width);
        Assert.Equal(32, fromHandle.Height);
    }

    [Fact]
    public void ExtractAssociatedIconAndExtractIcon_ValidAndMissingFiles_WorkAsExpected()
    {
        string path = Path.Combine(Path.GetTempPath(), $"extract_icon_{Guid.NewGuid():N}.png");
        string missingPath = Path.Combine(Path.GetTempPath(), $"missing_icon_{Guid.NewGuid():N}.png");

        try
        {
            File.WriteAllBytes(path, CreatePngBytes(24, 24, Color.Purple));

            using Icon? associated = Icon.ExtractAssociatedIcon(path);
            Assert.NotNull(associated);
            Assert.Equal(24, associated.Width);

            using Icon? small = Icon.ExtractIcon(path, 0, smallIcon: true);
            Assert.NotNull(small);
            Assert.Equal(16, small.Width);

            using Icon? custom = Icon.ExtractIcon(path, 0, 40);
            Assert.NotNull(custom);
            Assert.Equal(40, custom.Width);

            Assert.Throws<FileNotFoundException>(() => Icon.ExtractAssociatedIcon(missingPath));
            Assert.Throws<FileNotFoundException>(() => Icon.ExtractIcon(missingPath, 0, 16));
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
    public void GetObjectData_PopulatesIconDataAndSize()
    {
        using var sourceStream = new MemoryStream(CreatePngBytes(20, 20, Color.Navy));
        using var icon = new Icon(sourceStream);
        var info = new SerializationInfo(typeof(Icon), new FormatterConverter());

        ((ISerializable)icon).GetObjectData(info, default);

        byte[]? data = (byte[]?)info.GetValue("IconData", typeof(byte[]));
        object? size = info.GetValue("IconSize", typeof(Size));

        Assert.NotNull(data);
        Assert.True(data.Length > 0);
        Assert.Equal(new Size(20, 20), size);
    }

    [Fact]
    public void InvalidArguments_ThrowExpectedExceptions()
    {
        Assert.Throws<ArgumentNullException>(() => new Icon((string)null!));
        Assert.Throws<ArgumentNullException>(() => new Icon((Stream)null!));
        Assert.Throws<ArgumentNullException>(() => new Icon((Icon)null!, 16, 16));
        Assert.Throws<ArgumentNullException>(() => new Icon((Type)null!, "res"));
        Assert.Throws<ArgumentException>(() => new Icon(typeof(IconTests), "nonexistent.ico"));
        Assert.Throws<ArgumentNullException>(() => Icon.ExtractAssociatedIcon(null!));
        Assert.Throws<ArgumentNullException>(() => Icon.ExtractIcon(null!, 0, 16));
    }

    private static byte[] CreatePngBytes(int width, int height, Color fill)
    {
        using var bmp = new Bitmap(width, height);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.Clear(fill);
        }

        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        return ms.ToArray();
    }
}
