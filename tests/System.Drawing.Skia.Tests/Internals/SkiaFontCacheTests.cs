using System.Drawing.Internals;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class SkiaFontCacheTests
{
    [Fact]
    public void GetOrCreate_CachesByTypefaceSizeAndSyntheticFlags()
    {
        SKTypeface tf = SKTypeface.Default;

        SkiaFontCache.FontSizeEntry e1 = SkiaFontCache.GetOrCreate(tf, 17.5f, false, false);
        SkiaFontCache.FontSizeEntry e2 = SkiaFontCache.GetOrCreate(tf, 17.5f, false, false);
        SkiaFontCache.FontSizeEntry eBold = SkiaFontCache.GetOrCreate(tf, 17.5f, true, false);
        SkiaFontCache.FontSizeEntry eItalic = SkiaFontCache.GetOrCreate(tf, 17.5f, false, true);
        SkiaFontCache.FontSizeEntry eOtherSize = SkiaFontCache.GetOrCreate(tf, 22.5f, false, false);

        Assert.Same(e1, e2);
        Assert.NotSame(e1, eBold);
        Assert.NotSame(e1, eItalic);
        Assert.NotSame(e1, eOtherSize);

        Assert.Equal(17.5f, e1.ExactSize);
        Assert.Equal(17f, e1.SnappedSize);
        Assert.Equal(22f, eOtherSize.SnappedSize);

        Assert.True(eBold.ExactFont.Embolden);
        Assert.False(e1.ExactFont.Embolden);
        Assert.Equal(-0.25f, eItalic.ExactFont.SkewX);
        Assert.Equal(0f, e1.ExactFont.SkewX);
    }

    [Fact]
    public void FontSizeEntry_VariantPropertiesAndMetrics_ReturnConfiguredFonts()
    {
        SkiaFontCache.FontSizeEntry entry = SkiaFontCache.GetOrCreate(SKTypeface.Default, 15.25f, false, false);

        Assert.Equal(15.25f, entry.ExactFont.Size);
        Assert.Equal(15f, entry.GridFitFont.Size);
        Assert.Equal(SKFontHinting.Full, entry.GridFitFont.Hinting);
        Assert.False(entry.GridFitFont.Subpixel);

        Assert.Equal(SKFontEdging.Alias, entry.GdiMetricsFont.Edging);
        Assert.Equal(SKFontEdging.SubpixelAntialias, entry.ClearTypeMetricsFont.Edging);
        Assert.True(entry.LinearMetricsFont.LinearMetrics);
        Assert.True(entry.LinearMetricsFont.Subpixel);
        Assert.Equal(SKFontHinting.None, entry.LinearMetricsFont.Hinting);

        SKFontMetrics m1 = entry.GetMetrics(out float spacing1);
        SKFontMetrics m2 = entry.GetMetrics(out float spacing2);
        Assert.Equal(spacing1, spacing2);
        Assert.Equal(m1.Ascent, m2.Ascent);
        Assert.True(spacing1 > 0f);
    }

    [Fact]
    public void GetImmutableRenderFont_CoversAllModesAndEdgings()
    {
        SkiaFontCache.FontSizeEntry entry = SkiaFontCache.GetOrCreate(SKTypeface.Default, 14f, false, false);

        SKFont snappedUnhintedAlias = entry.GetImmutableRenderFont(
            useSnappedGridFit: true,
            isRotatedOrSheared: false,
            SKFontEdging.Alias,
            subpixel: false,
            unhintedSnapped: true);
        Assert.Equal(SKFontEdging.Alias, snappedUnhintedAlias.Edging);
        Assert.Equal(SKFontHinting.None, snappedUnhintedAlias.Hinting);

        SKFont snappedAlias = entry.GetImmutableRenderFont(true, false, SKFontEdging.Alias, false);
        Assert.Same(entry.GdiMetricsFont, snappedAlias);

        SKFont snappedClearType = entry.GetImmutableRenderFont(true, false, SKFontEdging.SubpixelAntialias, false);
        Assert.Same(entry.ClearTypeMetricsFont, snappedClearType);

        SKFont snappedAa = entry.GetImmutableRenderFont(true, false, SKFontEdging.Antialias, false);
        Assert.Equal(SKFontEdging.Antialias, snappedAa.Edging);
        Assert.False(snappedAa.Subpixel);

        SKFont snappedAaSubpixel = entry.GetImmutableRenderFont(true, false, SKFontEdging.Antialias, true);
        Assert.Equal(SKFontEdging.Antialias, snappedAaSubpixel.Edging);
        Assert.True(snappedAaSubpixel.Subpixel);

        SKFont rotAlias = entry.GetImmutableRenderFont(false, true, SKFontEdging.Alias, true);
        Assert.Equal(SKFontEdging.Alias, rotAlias.Edging);
        Assert.True(rotAlias.LinearMetrics);

        SKFont rotSubpixel = entry.GetImmutableRenderFont(false, true, SKFontEdging.SubpixelAntialias, true);
        Assert.Equal(SKFontEdging.SubpixelAntialias, rotSubpixel.Edging);
        Assert.True(rotSubpixel.LinearMetrics);

        SKFont rotAa = entry.GetImmutableRenderFont(false, true, SKFontEdging.Antialias, true);
        Assert.Same(entry.LinearMetricsFont, rotAa);

        SKFont fallbackExact = entry.GetImmutableRenderFont(false, false, SKFontEdging.Antialias, false);
        Assert.Same(entry.ExactFont, fallbackExact);
    }
}
