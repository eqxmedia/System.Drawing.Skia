using System.Globalization;

namespace System.Drawing.Internals;

/// <summary>
/// Pure-.NET text preprocessing helpers for <see cref="StringFormatFlags.DisplayFormatControl"/>
/// and <see cref="StringFormat.DigitSubstitutionMethod"/> / <see cref="StringFormat.DigitSubstitutionLanguage"/>.
/// </summary>
internal static class TextPreprocessHelper
{
    /// <summary>
    /// Returns <c>true</c> if <paramref name="c"/> is a Unicode format/BiDi control character
    /// governed by <see cref="StringFormatFlags.DisplayFormatControl"/>.
    /// </summary>
    public static bool IsFormatControlChar(char c)
        => c is '\u200B' or '\u200C' or '\u200D' or '\u200E' or '\u200F'
            or '\u202A' or '\u202B' or '\u202C' or '\u202D' or '\u202E'
            or '\u2066' or '\u2067' or '\u2068' or '\u2069'
            or '\u061C' or '\uFEFF';

    /// <summary>
    /// Maps a Unicode format control character to a visible representative glyph when
    /// <see cref="StringFormatFlags.DisplayFormatControl"/> is enabled.
    /// </summary>
    public static char GetVisibleFormatControlGlyph(char c) => c switch
    {
        '\u200E' => '\u2192', // LRM -> Rightwards arrow
        '\u200F' => '\u2190', // RLM -> Leftwards arrow
        '\u202A' => '\u21B3', // LRE
        '\u202B' => '\u21B2', // RLE
        '\u202C' => '\u21A9', // PDF
        '\u202D' => '\u21D2', // LRO
        '\u202E' => '\u21D0', // RLO
        '\u2066' => '\u21B3', // LRI
        '\u2067' => '\u21B2', // RLI
        '\u2068' => '\u2194', // FSI
        '\u2069' => '\u21A9', // PDI
        '\u200C' => '\u00A6', // ZWNJ
        '\u200D' => '\u203F', // ZWJ
        '\u200B' => '\u00B7', // ZWSP
        '\u061C' => '\u2190', // ALM
        _ => '\u25AF',
    };

    /// <summary>
    /// Resolves the Unicode codepoint for digit <c>'0'</c> under the requested
    /// <see cref="StringDigitSubstitute"/> method and LCID language, or <c>0</c> if ASCII digits should remain unchanged.
    /// </summary>
    public static char ResolveDigitZero(int language, StringDigitSubstitute method)
    {
        if (method == StringDigitSubstitute.None)
        {
            return '\0';
        }

        int effectiveLcid = language;
        if (effectiveLcid == 0)
        {
            effectiveLcid = CultureInfo.CurrentCulture.LCID;
        }

        if (method == StringDigitSubstitute.User)
        {
            // Respect the current culture's native digit shape only when non-Western (e.g. Arabic/Persian/Thai OS locale).
            var nativeDigits = CultureInfo.CurrentCulture.NumberFormat.NativeDigits;
            if (nativeDigits is { Length: 10 } && nativeDigits[0].Length == 1 && nativeDigits[0][0] != '0')
            {
                return nativeDigits[0][0];
            }

            return '\0';
        }

        int primaryLang = effectiveLcid & 0x03FF;
        return primaryLang switch
        {
            0x01 => '\u0660', // Arabic -> Arabic-Indic
            0x29 => '\u06F0', // Persian/Farsi -> Extended Arabic-Indic
            0x20 => '\u06F0', // Urdu -> Extended Arabic-Indic
            0x63 => '\u06F0', // Pashto -> Extended Arabic-Indic
            0x39 => '\u0966', // Hindi (Devanagari)
            0x4E => '\u0966', // Marathi (Devanagari)
            0x61 => '\u0966', // Nepali (Devanagari)
            0x4F => '\u0966', // Sanskrit (Devanagari)
            0x45 => '\u09E6', // Bengali
            0x4D => '\u09E6', // Assamese
            0x46 => '\u0A66', // Punjabi (Gurmukhi)
            0x47 => '\u0AE6', // Gujarati
            0x48 => '\u0B66', // Odia
            0x49 => '\u0BE6', // Tamil
            0x4A => '\u0C66', // Telugu
            0x4B => '\u0CE6', // Kannada
            0x4C => '\u0D66', // Malayalam
            0x1E => '\u0E50', // Thai
            0x54 => '\u0ED0', // Lao
            0x51 => '\u0F20', // Tibetan
            0x55 => '\u1040', // Burmese/Myanmar
            0x53 => '\u17E0', // Khmer
            0x50 => '\u1810', // Mongolian
            _ => '\0',
        };
    }

    /// <summary>
    /// Determines whether digit substitution should be applied for a given digit at index <paramref name="index"/>
    /// inside <paramref name="text"/>. For <see cref="StringDigitSubstitute.National"/>, all Western digits are
    /// substituted; for <see cref="StringDigitSubstitute.Traditional"/>, digits are substituted in RTL/script context.
    /// </summary>
    public static bool ShouldSubstituteDigit(ReadOnlySpan<char> text, int index, StringDigitSubstitute method, bool isRtlBase)
    {
        if (method == StringDigitSubstitute.National)
        {
            return true;
        }

        if (method != StringDigitSubstitute.Traditional)
        {
            return false;
        }

        return isRtlBase || HasPrecedingRtlScriptLetter(text, index);
    }

    private static bool HasPrecedingRtlScriptLetter(ReadOnlySpan<char> text, int index)
    {
        // Look backwards for the nearest strong directional letter.
        for (int i = index - 1; i >= 0; i--)
        {
            char c = text[i];
            if (IsRtlOrIndicScriptChar(c))
            {
                return true;
            }

            if (IsAsciiLetter(c))
            {
                return false;
            }
        }

        return false;
    }

    private static bool IsRtlOrIndicScriptChar(char c)
        => (c >= '\u0590' && c <= '\u08FF')
            || (c >= '\u0900' && c <= '\u18AF')
            || (c >= '\uFB1D' && c <= '\uFDFF')
            || (c >= '\uFE70' && c <= '\uFEFF');

    private static bool IsAsciiLetter(char c)
        => (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');

    /// <summary>
    /// Fast scan checking whether <paramref name="text"/> contains any format control characters.
    /// </summary>
    public static bool ContainsFormatControl(ReadOnlySpan<char> text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] >= '\u061C' && IsFormatControlChar(text[i]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Fast scan checking whether <paramref name="text"/> contains any ASCII digits <c>'0'..'9'</c>.
    /// </summary>
    public static bool ContainsAsciiDigit(ReadOnlySpan<char> text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c >= '0' && c <= '9')
            {
                return true;
            }
        }

        return false;
    }
}
