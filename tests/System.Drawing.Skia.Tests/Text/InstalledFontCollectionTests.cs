using System.Drawing.Text;
using Xunit;

namespace System.Drawing.Skia.Tests.Text;

public sealed class InstalledFontCollectionTests
{
    [Fact]
    public void Families_ReturnsNonEmptyInstalledFamilies()
    {
        using var collection = new InstalledFontCollection();
        FontFamily[] families = collection.Families;

        Assert.NotNull(families);
        Assert.NotEmpty(families);
        foreach (FontFamily family in families)
        {
            Assert.False(string.IsNullOrWhiteSpace(family.Name));
            family.Dispose();
        }
    }

    [Fact]
    public void Dispose_SubsequentFamiliesAccess_ThrowsObjectDisposedException()
    {
        var collection = new InstalledFontCollection();
        collection.Dispose();
        collection.Dispose();

        Assert.Throws<ObjectDisposedException>(() => _ = collection.Families);
    }
}
