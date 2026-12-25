using System.Drawing.Internals;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class SkiaFontFallbackRegistryTests
{
    [Fact]
    public void GetFallbackFamilies_ReturnsExpectedDefaultFamilies()
    {
        FontFamily[] families = SkiaFontFallbackRegistry.GetFallbackFamilies();
        Assert.NotEmpty(families);
        foreach (FontFamily family in families)
        {
            Assert.False(string.IsNullOrWhiteSpace(family.Name));
            family.Dispose();
        }
    }

    [Fact]
    public void GetOrCreateTypeface_CachesCaseInsensitivelyAndMarksShared()
    {
        SKTypeface t1 = SkiaFontFallbackRegistry.GetOrCreateTypeface("Arial", FontStyle.Regular, "DejaVu Sans");
        SKTypeface t2 = SkiaFontFallbackRegistry.GetOrCreateTypeface("arial", FontStyle.Regular, "DejaVu Sans");
        SKTypeface tBold = SkiaFontFallbackRegistry.GetOrCreateTypeface("Arial", FontStyle.Bold, "DejaVu Sans");

        Assert.NotNull(t1);
        Assert.Same(t1, t2);
        Assert.NotNull(tBold);
        Assert.True(SkiaFontFallbackRegistry.IsSharedTypeface(t1));
        Assert.True(SkiaFontFallbackRegistry.IsSharedTypeface(SKTypeface.Default));
        Assert.False(SkiaFontFallbackRegistry.IsSharedTypeface(null));
    }

    [Fact]
    public void RegisterFallbackMethods_ValidateNullAndHandleFontBytes()
    {
        Assert.Throws<ArgumentNullException>(() => SkiaFontFallbackRegistry.RegisterFallbackFontBytes(null!));
        Assert.Throws<ArgumentNullException>(() => SkiaFontFallbackRegistry.RegisterBrowserFallbackFont(null!, false));

        // Empty arrays are safely ignored without throwing.
        SkiaFontFallbackRegistry.RegisterBrowserFallbackFont([], isBold: false);

        byte[]? fontBytes = TryExtractDefaultTypefaceBytes();
        Assert.NotNull(fontBytes);
        Assert.NotEmpty(fontBytes);

        SkiaFontFallbackRegistry.RegisterFallbackFontBytes(fontBytes, fontBytes);
        SKTypeface? regular = SkiaFontFallbackRegistry.TryGetFallbackTypeface(FontStyle.Regular);
        SKTypeface? bold = SkiaFontFallbackRegistry.TryGetFallbackTypeface(FontStyle.Bold);
        Assert.NotNull(regular);
        Assert.NotNull(bold);
        Assert.True(SkiaFontFallbackRegistry.IsSharedTypeface(regular));
        Assert.True(SkiaFontFallbackRegistry.IsSharedTypeface(bold));

        SkiaFontFallbackRegistry.RegisterBrowserFallbackFont(fontBytes, isBold: false);
        SkiaFontFallbackRegistry.RegisterBrowserFallbackFont(fontBytes, isBold: true);
        Assert.NotNull(SkiaFontFallbackRegistry.TryGetFallbackTypeface(FontStyle.Regular));
        Assert.NotNull(SkiaFontFallbackRegistry.TryGetFallbackTypeface(FontStyle.Bold));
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
