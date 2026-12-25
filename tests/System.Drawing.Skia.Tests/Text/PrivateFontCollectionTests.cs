using System.Drawing.Text;
using System.Runtime.InteropServices;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Text;

public sealed class PrivateFontCollectionTests
{
    [Fact]
    public void EmptyCollection_HasNoFamilies()
    {
        using var collection = new PrivateFontCollection();
        Assert.Empty(collection.Families);
    }

    [Fact]
    public void AddFontFile_ValidationErrors_ThrowExpectedExceptions()
    {
        using var collection = new PrivateFontCollection();

        Assert.Throws<ArgumentNullException>(() => collection.AddFontFile(null!));
        Assert.Throws<FileNotFoundException>(() => collection.AddFontFile(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".ttf")));

        string badFile = Path.Combine(Path.GetTempPath(), $"invalid_font_{Guid.NewGuid():N}.ttf");
        try
        {
            File.WriteAllBytes(badFile, [1, 2, 3, 4, 5, 6, 7, 8]);
            Assert.Throws<ArgumentException>(() => collection.AddFontFile(badFile));
        }
        finally
        {
            if (File.Exists(badFile))
            {
                File.Delete(badFile);
            }
        }
    }

    [Fact]
    public void AddMemoryFont_ValidationErrors_ThrowExpectedExceptions()
    {
        using var collection = new PrivateFontCollection();

        Assert.Throws<ArgumentException>(() => collection.AddMemoryFont(IntPtr.Zero, 16));

        IntPtr dummyPtr = Marshal.AllocHGlobal(16);
        try
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => collection.AddMemoryFont(dummyPtr, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => collection.AddMemoryFont(dummyPtr, -4));

            byte[] invalidBytes = [0xDE, 0xAD, 0xBE, 0xEF, 0x00, 0x01, 0x02, 0x03];
            Marshal.Copy(invalidBytes, 0, dummyPtr, invalidBytes.Length);
            Assert.Throws<ArgumentException>(() => collection.AddMemoryFont(dummyPtr, invalidBytes.Length));
        }
        finally
        {
            Marshal.FreeHGlobal(dummyPtr);
        }
    }

    [Fact]
    public void AddFontFile_ValidFontFile_LoadsFamilyAndDeduplicates()
    {
        byte[]? fontBytes = TryExtractDefaultTypefaceBytes();
        Assert.NotNull(fontBytes);
        Assert.NotEmpty(fontBytes);

        string tempPath = Path.Combine(Path.GetTempPath(), $"valid_font_{Guid.NewGuid():N}.ttf");
        try
        {
            File.WriteAllBytes(tempPath, fontBytes);
            using var collection = new PrivateFontCollection();
            collection.AddFontFile(tempPath);
            collection.AddFontFile(tempPath);

            FontFamily[] families = collection.Families;
            Assert.Single(families);
            Assert.True(families[0].IsPrivateCollection);

            using SKTypeface? exact = collection.CreateTypeface(families[0].Name, FontStyle.Regular);
            using SKTypeface? fallback = collection.CreateTypeface(families[0].Name, FontStyle.Bold | FontStyle.Italic);
            SKTypeface? missing = collection.CreateTypeface("NonExistentFamilyNameXYZ", FontStyle.Regular);

            Assert.NotNull(exact);
            Assert.NotNull(fallback);
            Assert.Null(missing);

            families[0].Dispose();
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    [Fact]
    public void AddMemoryFont_ValidFontBytes_LoadsFamilyAndCreatesFont()
    {
        byte[]? fontBytes = TryExtractDefaultTypefaceBytes();
        Assert.NotNull(fontBytes);
        Assert.NotEmpty(fontBytes);

        using var collection = new PrivateFontCollection();
        IntPtr ptr = Marshal.AllocHGlobal(fontBytes.Length);
        try
        {
            Marshal.Copy(fontBytes, 0, ptr, fontBytes.Length);
            collection.AddMemoryFont(ptr, fontBytes.Length);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }

        FontFamily[] families = collection.Families;
        Assert.Single(families);
        using FontFamily family = families[0];
        using var font = new Font(family, 12f, FontStyle.Regular);
        Assert.Equal(family.Name, font.Name);
        Assert.True(font.GetHeight() > 0f);
    }

    [Fact]
    public void Dispose_SubsequentOperations_ThrowObjectDisposedException()
    {
        var collection = new PrivateFontCollection();
        collection.Dispose();
        collection.Dispose();

        Assert.Throws<ObjectDisposedException>(() => _ = collection.Families);
        Assert.Throws<ObjectDisposedException>(() => collection.AddFontFile("font.ttf"));
        Assert.Throws<ObjectDisposedException>(() => collection.AddMemoryFont(new IntPtr(1), 16));
    }

    private static byte[]? TryExtractDefaultTypefaceBytes()
    {
        using SKStreamAsset? stream = SKTypeface.Default.OpenStream();
        if (stream is null || stream.Length <= 0)
        {
            return null;
        }

        byte[] buffer = new byte[stream.Length];
        int read = stream.Read(buffer, buffer.Length);
        return read == buffer.Length ? buffer : null;
    }
}
