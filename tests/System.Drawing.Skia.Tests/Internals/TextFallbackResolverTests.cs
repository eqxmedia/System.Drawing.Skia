using System.Drawing.Internals;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class TextFallbackResolverTests
{
    [Fact]
    public void ContainsMissingGlyph_DistinguishesControlAndPrintableGlyphs()
    {
        Assert.False(TextFallbackResolver.ContainsMissingGlyph([], []));
        Assert.False(TextFallbackResolver.ContainsMissingGlyph([10, 20, 30], "abc"));
        Assert.False(TextFallbackResolver.ContainsMissingGlyph([0, 0, 15], "\n\u200Ba"));
        Assert.True(TextFallbackResolver.ContainsMissingGlyph([10, 0, 30], "aXb"));
    }

    [Fact]
    public void ResolveFallbackTypeface_ControlCharactersReturnNullAndCacheLookups()
    {
        SKTypeface primary = SKTypeface.Default;

        Assert.Null(TextFallbackResolver.ResolveFallbackTypeface(primary, 0x00));
        Assert.Null(TextFallbackResolver.ResolveFallbackTypeface(primary, 0x20));

        SKTypeface? first = TextFallbackResolver.ResolveFallbackTypeface(primary, 'A');
        SKTypeface? second = TextFallbackResolver.ResolveFallbackTypeface(primary, 'A');
        Assert.Same(first, second);
    }

    [Fact]
    public void SegmentFallbackRuns_HandlesEmptyAsciiAndMixedCodepoints()
    {
        using var font = new SKFont(SKTypeface.Default, 14f);

        Assert.Null(TextFallbackResolver.SegmentFallbackRuns(font, ReadOnlySpan<char>.Empty));
        Assert.Null(TextFallbackResolver.SegmentFallbackRuns(font, "Hello World 123"));

        // Exercise surrogate pair and non-Latin script scanning without throwing.
        string mixed = "Hello \u4E2D\u6587 \U0001F600 World";
        List<(int Start, int Length, SKTypeface Typeface)>? runs = TextFallbackResolver.SegmentFallbackRuns(font, mixed.AsSpan());
        if (runs is not null)
        {
            Assert.NotEmpty(runs);
            int totalLength = 0;
            foreach ((int start, int length, SKTypeface tf) in runs)
            {
                Assert.True(start >= 0);
                Assert.True(length > 0);
                Assert.NotNull(tf);
                totalLength += length;
            }
            Assert.Equal(mixed.Length, totalLength);
        }
    }

    [Fact]
    public void CreateDerivedFont_CopiesAllTemplateProperties()
    {
        using var template = new SKFont(SKTypeface.Default, 18.5f, 1.1f, -0.25f)
        {
            Edging = SKFontEdging.SubpixelAntialias,
            Hinting = SKFontHinting.Full,
            Subpixel = true,
            LinearMetrics = true,
            Embolden = true,
        };

        using SKFont derived = TextFallbackResolver.CreateDerivedFont(template, SKTypeface.Default);
        Assert.Equal(template.Size, derived.Size);
        Assert.Equal(template.ScaleX, derived.ScaleX);
        Assert.Equal(template.SkewX, derived.SkewX);
        Assert.Equal(template.Edging, derived.Edging);
        Assert.Equal(template.Hinting, derived.Hinting);
        Assert.Equal(template.Subpixel, derived.Subpixel);
        Assert.Equal(template.LinearMetrics, derived.LinearMetrics);
        Assert.Equal(template.Embolden, derived.Embolden);
    }
}
