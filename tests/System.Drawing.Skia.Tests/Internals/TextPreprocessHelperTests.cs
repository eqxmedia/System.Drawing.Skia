using System.Drawing.Internals;
using System.Globalization;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class TextPreprocessHelperTests
{
    [Theory]
    [InlineData('\u200B', true)]
    [InlineData('\u200C', true)]
    [InlineData('\u200D', true)]
    [InlineData('\u200E', true)]
    [InlineData('\u200F', true)]
    [InlineData('\u202A', true)]
    [InlineData('\u202B', true)]
    [InlineData('\u202C', true)]
    [InlineData('\u202D', true)]
    [InlineData('\u202E', true)]
    [InlineData('\u2066', true)]
    [InlineData('\u2067', true)]
    [InlineData('\u2068', true)]
    [InlineData('\u2069', true)]
    [InlineData('\u061C', true)]
    [InlineData('\uFEFF', true)]
    [InlineData('A', false)]
    [InlineData(' ', false)]
    [InlineData('\n', false)]
    public void IsFormatControlChar_ReturnsExpectedResult(char c, bool expected)
    {
        Assert.Equal(expected, TextPreprocessHelper.IsFormatControlChar(c));
    }

    [Theory]
    [InlineData('\u200E', '\u2192')]
    [InlineData('\u200F', '\u2190')]
    [InlineData('\u202A', '\u21B3')]
    [InlineData('\u202B', '\u21B2')]
    [InlineData('\u202C', '\u21A9')]
    [InlineData('\u202D', '\u21D2')]
    [InlineData('\u202E', '\u21D0')]
    [InlineData('\u2066', '\u21B3')]
    [InlineData('\u2067', '\u21B2')]
    [InlineData('\u2068', '\u2194')]
    [InlineData('\u2069', '\u21A9')]
    [InlineData('\u200C', '\u00A6')]
    [InlineData('\u200D', '\u203F')]
    [InlineData('\u200B', '\u00B7')]
    [InlineData('\u061C', '\u2190')]
    [InlineData('\uFEFF', '\u25AF')]
    public void GetVisibleFormatControlGlyph_ReturnsExpectedGlyph(char input, char expected)
    {
        Assert.Equal(expected, TextPreprocessHelper.GetVisibleFormatControlGlyph(input));
    }

    [Theory]
    [InlineData(0x0401, StringDigitSubstitute.None, '\0')]
    [InlineData(0x0401, StringDigitSubstitute.National, '\u0660')]
    [InlineData(0x0429, StringDigitSubstitute.National, '\u06F0')]
    [InlineData(0x0420, StringDigitSubstitute.National, '\u06F0')]
    [InlineData(0x0463, StringDigitSubstitute.National, '\u06F0')]
    [InlineData(0x0439, StringDigitSubstitute.National, '\u0966')]
    [InlineData(0x044E, StringDigitSubstitute.National, '\u0966')]
    [InlineData(0x0461, StringDigitSubstitute.National, '\u0966')]
    [InlineData(0x044F, StringDigitSubstitute.National, '\u0966')]
    [InlineData(0x0445, StringDigitSubstitute.National, '\u09E6')]
    [InlineData(0x044D, StringDigitSubstitute.National, '\u09E6')]
    [InlineData(0x0446, StringDigitSubstitute.National, '\u0A66')]
    [InlineData(0x0447, StringDigitSubstitute.National, '\u0AE6')]
    [InlineData(0x0448, StringDigitSubstitute.National, '\u0B66')]
    [InlineData(0x0449, StringDigitSubstitute.National, '\u0BE6')]
    [InlineData(0x044A, StringDigitSubstitute.National, '\u0C66')]
    [InlineData(0x044B, StringDigitSubstitute.National, '\u0CE6')]
    [InlineData(0x044C, StringDigitSubstitute.National, '\u0D66')]
    [InlineData(0x041E, StringDigitSubstitute.National, '\u0E50')]
    [InlineData(0x0454, StringDigitSubstitute.National, '\u0ED0')]
    [InlineData(0x0451, StringDigitSubstitute.National, '\u0F20')]
    [InlineData(0x0455, StringDigitSubstitute.National, '\u1040')]
    [InlineData(0x0453, StringDigitSubstitute.National, '\u17E0')]
    [InlineData(0x0450, StringDigitSubstitute.National, '\u1810')]
    [InlineData(0x0409, StringDigitSubstitute.National, '\0')]
    [InlineData(0x0401, StringDigitSubstitute.Traditional, '\u0660')]
    public void ResolveDigitZero_ReturnsExpectedDigitZero(int lcid, StringDigitSubstitute method, char expected)
    {
        Assert.Equal(expected, TextPreprocessHelper.ResolveDigitZero(lcid, method));
    }

    [Fact]
    public void ResolveDigitZero_UserMethodAndZeroLanguage_RespectsCurrentCulture()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            Assert.Equal('\0', TextPreprocessHelper.ResolveDigitZero(0, StringDigitSubstitute.User));
            Assert.Equal('\0', TextPreprocessHelper.ResolveDigitZero(0, StringDigitSubstitute.National));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void ShouldSubstituteDigit_EvaluatesMethodAndContext()
    {
        Assert.True(TextPreprocessHelper.ShouldSubstituteDigit("abc123", 3, StringDigitSubstitute.National, false));
        Assert.False(TextPreprocessHelper.ShouldSubstituteDigit("abc123", 3, StringDigitSubstitute.None, true));
        Assert.False(TextPreprocessHelper.ShouldSubstituteDigit("abc123", 3, StringDigitSubstitute.User, true));

        Assert.True(TextPreprocessHelper.ShouldSubstituteDigit("abc 1", 4, StringDigitSubstitute.Traditional, isRtlBase: true));
        Assert.False(TextPreprocessHelper.ShouldSubstituteDigit("abc 1", 4, StringDigitSubstitute.Traditional, isRtlBase: false));
        Assert.True(TextPreprocessHelper.ShouldSubstituteDigit("\u0627\u0644 1", 3, StringDigitSubstitute.Traditional, isRtlBase: false));
        Assert.True(TextPreprocessHelper.ShouldSubstituteDigit("\u0915 1", 2, StringDigitSubstitute.Traditional, isRtlBase: false));
        Assert.False(TextPreprocessHelper.ShouldSubstituteDigit("   1", 3, StringDigitSubstitute.Traditional, isRtlBase: false));
    }

    [Fact]
    public void ContainsFormatControlAndContainsAsciiDigit_DetectExpectedCharacters()
    {
        Assert.False(TextPreprocessHelper.ContainsFormatControl("Hello World!"));
        Assert.True(TextPreprocessHelper.ContainsFormatControl("Hello\u200EWorld"));
        Assert.True(TextPreprocessHelper.ContainsFormatControl("\u061Ctest"));

        Assert.False(TextPreprocessHelper.ContainsAsciiDigit("Hello World!"));
        Assert.True(TextPreprocessHelper.ContainsAsciiDigit("Order 42"));
        Assert.True(TextPreprocessHelper.ContainsAsciiDigit("0"));
        Assert.True(TextPreprocessHelper.ContainsAsciiDigit("9"));
    }
}
