using System.Collections.Concurrent;
using SkiaSharp;

namespace System.Drawing.Internals;

/// <summary>
/// Caches resolved and fallback <see cref="SKTypeface"/> instances across the process so
/// <see cref="FontFamily"/> and <see cref="Graphics.DrawString(string?, Font, Brush, float, float, StringFormat?)"/> avoid repeated native font lookups
/// and re-parsing font bytes on every call (especially in WebAssembly where no OS fonts exist).
/// </summary>
internal static class SkiaFontFallbackRegistry
{
    private static readonly string[] s_defaultFallbackFamilyNames = ["Inter", "Tahoma", "Arial", "DejaVu Sans"];
#if NET9_0_OR_GREATER
    private static readonly Lock s_syncRoot = new();
#else
    private static readonly object s_syncRoot = new();
#endif
    private static readonly ConcurrentDictionary<(string FamilyName, FontStyle Style), SKTypeface> s_typefaceCache =
        new(new FontCacheKeyComparer());
    private static readonly ConcurrentDictionary<SKTypeface, byte> s_sharedTypefaces =
        new(ReferenceEqualityComparer.Instance);
    private static SKTypeface? s_regularTypeface;
    private static SKTypeface? s_boldTypeface;
    private static int s_hasSystemFonts = -1;

    internal static string GenericSansSerifFamilyName { get; } =
        ResolveFirstInstalledFamily(["Microsoft Sans Serif", "Liberation Sans", "DejaVu Sans", "Arial"], "DejaVu Sans");

    internal static string GenericSerifFamilyName { get; } =
        ResolveFirstInstalledFamily(["Times New Roman", "Liberation Serif", "DejaVu Serif"], "DejaVu Serif");

    internal static string GenericMonospaceFamilyName { get; } =
        ResolveFirstInstalledFamily(["Courier New", "Liberation Mono", "DejaVu Sans Mono"], "DejaVu Sans Mono");

    internal static void RegisterFallbackFontBytes(byte[] regularFontBytes, byte[]? boldFontBytes = null)
    {
        ArgumentNullException.ThrowIfNull(regularFontBytes);
        lock (s_syncRoot)
        {
            s_regularTypeface = CreateTypefaceFromBytes(regularFontBytes);
            s_boldTypeface = boldFontBytes is not null
                ? CreateTypefaceFromBytes(boldFontBytes) ?? s_regularTypeface
                : s_regularTypeface;
            if (s_regularTypeface is not null)
            {
                s_sharedTypefaces[s_regularTypeface] = 0;
            }
            if (s_boldTypeface is not null)
            {
                s_sharedTypefaces[s_boldTypeface] = 0;
            }
            s_typefaceCache.Clear();
        }
    }

    internal static void RegisterBrowserFallbackFont(byte[] fontBytes, bool isBold)
    {
        ArgumentNullException.ThrowIfNull(fontBytes);
        lock (s_syncRoot)
        {
            SKTypeface? typeface = CreateTypefaceFromBytes(fontBytes);
            if (typeface is null)
            {
                return;
            }

            if (isBold)
            {
                s_boldTypeface = typeface;
                s_regularTypeface ??= typeface;
            }
            else
            {
                s_regularTypeface = typeface;
                s_boldTypeface ??= typeface;
            }

            s_sharedTypefaces[typeface] = 0;
            s_typefaceCache.Clear();
        }
    }

    internal static SKTypeface? TryGetFallbackTypeface(FontStyle style)
    {
        bool isBold = (style & FontStyle.Bold) == FontStyle.Bold;
        return isBold ? (s_boldTypeface ?? s_regularTypeface) : s_regularTypeface;
    }

    internal static SKTypeface GetOrCreateTypeface(string familyName, FontStyle style, string defaultSansSerifFamily)
    {
        if (OperatingSystem.IsBrowser() || (s_regularTypeface is not null && !HasSystemFonts()))
        {
            SKTypeface? fallback = TryGetFallbackTypeface(style);
            if (fallback is not null)
            {
                return fallback;
            }
        }

        return s_typefaceCache.GetOrAdd((familyName, style), key =>
        {
            var skStyle = key.Style.ToSKFontStyle();
            SKTypeface? resolved = null;
            if (!OperatingSystem.IsBrowser() && (s_regularTypeface is null || HasSystemFonts()))
            {
                SKFontManager fontMgr = SKFontManager.Default;
                resolved = fontMgr.MatchFamily(key.FamilyName, skStyle)
                    ?? fontMgr.MatchFamily(defaultSansSerifFamily, skStyle)
                    ?? SKTypeface.FromFamilyName(key.FamilyName, skStyle)
                    ?? SKTypeface.FromFamilyName(defaultSansSerifFamily, skStyle);
            }

            resolved ??= TryGetFallbackTypeface(key.Style) ?? SKTypeface.Default;
            s_sharedTypefaces[resolved] = 0;
            return resolved;
        });
    }

    internal static bool IsSharedTypeface(SKTypeface? typeface)
        => typeface is not null &&
           (ReferenceEquals(typeface, s_regularTypeface)
            || ReferenceEquals(typeface, s_boldTypeface)
            || ReferenceEquals(typeface, SKTypeface.Default)
            || s_sharedTypefaces.ContainsKey(typeface));

    internal static FontFamily[] GetFallbackFamilies()
    {
        var families = new FontFamily[s_defaultFallbackFamilyNames.Length];
        for (int i = 0; i < s_defaultFallbackFamilyNames.Length; i++)
        {
            families[i] = new FontFamily(s_defaultFallbackFamilyNames[i]);
        }
        return families;
    }

    private static bool HasSystemFonts()
    {
        int cached = Volatile.Read(ref s_hasSystemFonts);
        if (cached >= 0)
        {
            return cached == 1;
        }

        bool hasFonts = SKFontManager.Default.FontFamilyCount > 0;
        Volatile.Write(ref s_hasSystemFonts, hasFonts ? 1 : 0);
        return hasFonts;
    }

    private static string ResolveFirstInstalledFamily(ReadOnlySpan<string> candidates, string fallback)
    {
        if (OperatingSystem.IsBrowser() || !HasSystemFonts())
        {
            return fallback;
        }

        SKFontManager fontMgr = SKFontManager.Default;
        for (int i = 0; i < candidates.Length; i++)
        {
            using SKTypeface? matched = fontMgr.MatchFamily(candidates[i]);
            if (matched is not null)
            {
                return candidates[i];
            }
        }

        return fallback;
    }

    private static SKTypeface? CreateTypefaceFromBytes(byte[] fontBytes)
    {
        if (fontBytes.Length == 0)
        {
            return null;
        }

        using var data = SKData.CreateCopy(fontBytes);
        return SKTypeface.FromData(data);
    }

    private sealed class FontCacheKeyComparer : IEqualityComparer<(string FamilyName, FontStyle Style)>
    {
        public bool Equals((string FamilyName, FontStyle Style) x, (string FamilyName, FontStyle Style) y)
            => x.Style == y.Style && string.Equals(x.FamilyName, y.FamilyName, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string FamilyName, FontStyle Style) obj)
            => HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(obj.FamilyName), obj.Style);
    }
}
