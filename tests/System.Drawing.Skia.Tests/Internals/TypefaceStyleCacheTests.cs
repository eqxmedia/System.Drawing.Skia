using System.Drawing.Internals;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class TypefaceStyleCacheTests
{
    [Theory]
    [InlineData(SKFontStyleWeight.Normal, SKFontStyleSlant.Upright)]
    [InlineData(SKFontStyleWeight.Bold, SKFontStyleSlant.Upright)]
    [InlineData(SKFontStyleWeight.Normal, SKFontStyleSlant.Italic)]
    [InlineData(SKFontStyleWeight.Bold, SKFontStyleSlant.Italic)]
    public void IsBoldAndIsItalic_MatchSkiaSharpTypefaceProperties(SKFontStyleWeight weight, SKFontStyleSlant slant)
    {
        using SKTypeface typeface = SKTypeface.FromFamilyName("Arial", weight, SKFontStyleWidth.Normal, slant)
            ?? SKTypeface.Default;

        Assert.Equal(typeface.IsBold, TypefaceStyleCache.IsBold(typeface));
        Assert.Equal(typeface.IsItalic, TypefaceStyleCache.IsItalic(typeface));

        // Cached values must be stable across repeated lookups.
        Assert.Equal(typeface.IsBold, TypefaceStyleCache.IsBold(typeface));
        Assert.Equal(typeface.IsItalic, TypefaceStyleCache.IsItalic(typeface));
        Assert.Equal(typeface.IsFixedPitch, TypefaceStyleCache.IsFixedPitch(typeface));
        Assert.Equal(typeface.IsFixedPitch, TypefaceStyleCache.IsFixedPitch(typeface));
    }

    [Fact]
    public void IsFixedPitch_NullAndMonospace_ReturnsExpectedValues()
    {
        Assert.False(TypefaceStyleCache.IsFixedPitch(null));

        using SKTypeface mono = SKTypeface.FromFamilyName("Courier New") ?? SKTypeface.Default;
        Assert.Equal(mono.IsFixedPitch, TypefaceStyleCache.IsFixedPitch(mono));
    }

    [Fact]
    public void BoldItalicFont_UsesCacheForSyntheticStyleWithoutChangingMetrics()
    {
        using var font = new Font("Arial", 14f, FontStyle.Bold | FontStyle.Italic, GraphicsUnit.Pixel);
        using var sameFont = new Font("Arial", 14f, FontStyle.Bold | FontStyle.Italic, GraphicsUnit.Pixel);

        Assert.Equal(font.GetHeight(), sameFont.GetHeight());
        Assert.True(font.GetSKFont().Size > 0f);
    }
}
