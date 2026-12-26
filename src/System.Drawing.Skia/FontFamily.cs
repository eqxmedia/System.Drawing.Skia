using System.Collections.Concurrent;
using System.Drawing.Internals;
using System.Drawing.Text;
using SkiaSharp;

namespace System.Drawing;

/// <summary>
/// Defines a group of type faces having a similar basic design and certain variations in styles.
/// </summary>
public sealed class FontFamily : MarshalByRefObject, IDisposable
{
    private const string DefaultSansSerifFamily = "DejaVu Sans";
    private const string DefaultSerifFamily = "DejaVu Serif";
    private const string DefaultMonospaceFamily = "DejaVu Sans Mono";
    private static readonly ConcurrentDictionary<(string Name, FontStyle Style), TrueTypeMetricsCache.DesignMetrics> s_designMetricsCache = new();

    private readonly PrivateFontCollection? _privateCollection;
    private bool _disposed;

    /// <summary>
    /// Initializes a new <see cref="FontFamily"/> from the specified font family name.
    /// </summary>
    public FontFamily(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;

        // No unmanaged state: the finalizer exists only for System.Drawing.Common binary compatibility.
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Initializes a new <see cref="FontFamily"/> in the specified <see cref="FontCollection"/> with the specified name.
    /// </summary>
    public FontFamily(string name, FontCollection? fontCollection)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
        _privateCollection = fontCollection as PrivateFontCollection;
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Initializes a new <see cref="FontFamily"/> from the specified generic font family.
    /// </summary>
    public FontFamily(GenericFontFamilies genericFamily)
    {
        Name = genericFamily switch
        {
            GenericFontFamilies.Serif => DefaultSerifFamily,
            GenericFontFamilies.SansSerif => DefaultSansSerifFamily,
            GenericFontFamilies.Monospace => DefaultMonospaceFamily,
            _ => DefaultSansSerifFamily,
        };
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Gets the name of this <see cref="FontFamily"/>.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets a generic sans serif <see cref="FontFamily"/> object.
    /// </summary>
    public static FontFamily GenericSansSerif => new(DefaultSansSerifFamily);

    /// <summary>
    /// Gets a generic serif <see cref="FontFamily"/> object.
    /// </summary>
    public static FontFamily GenericSerif => new(DefaultSerifFamily);

    /// <summary>
    /// Gets a generic monospace <see cref="FontFamily"/> object.
    /// </summary>
    public static FontFamily GenericMonospace => new(DefaultMonospaceFamily);

    /// <summary>
    /// Returns an array that contains all the <see cref="FontFamily"/> objects available for the current graphics context.
    /// </summary>
    public static FontFamily[] Families
    {
        get
        {
            SKFontManager manager = SKFontManager.Default;
            var count = manager.FontFamilyCount;
            if (count == 0)
            {
                return SkiaFontFallbackRegistry.GetFallbackFamilies();
            }

            var families = new FontFamily[count];
            for (int i = 0; i < count; i++)
            {
                families[i] = new FontFamily(manager.GetFamilyName(i));
            }
            return families;
        }
    }

    /// <summary>
    /// Returns an array that contains all the <see cref="FontFamily"/> objects associated with the specified graphics context.
    /// </summary>
    [Obsolete("FontFamily.GetFamilies has been deprecated. Use Families instead.")]
    public static FontFamily[] GetFamilies(Graphics graphics)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        return Families;
    }

    /// <summary>
    /// Indicates whether the specified <see cref="FontStyle"/> is available.
    /// </summary>
    public bool IsStyleAvailable(FontStyle style)
    {
        SKTypeface? typeface = CreateTypeface(style);
        try
        {
            return typeface is not null;
        }
        finally
        {
            DisposeIfOwned(typeface);
        }
    }

    /// <summary>
    /// Gets the height of the em square for the specified style in font design units.
    /// </summary>
    public int GetEmHeight(FontStyle style) => GetDesignMetrics(style).EmHeight;

    /// <summary>
    /// Returns the cell ascent, in design units, of the <see cref="FontFamily"/> of the specified style.
    /// </summary>
    public int GetCellAscent(FontStyle style) => GetDesignMetrics(style).CellAscent;

    /// <summary>
    /// Returns the cell descent, in design units, of the <see cref="FontFamily"/> of the specified style.
    /// </summary>
    public int GetCellDescent(FontStyle style) => GetDesignMetrics(style).CellDescent;

    /// <summary>
    /// Returns the line spacing, in design units, of the <see cref="FontFamily"/> of the specified style.
    /// </summary>
    public int GetLineSpacing(FontStyle style) => GetDesignMetrics(style).LineSpacing;

    private TrueTypeMetricsCache.DesignMetrics GetDesignMetrics(FontStyle style)
    {
        FontStyle styleKey = style & (FontStyle.Bold | FontStyle.Italic);
        if (_privateCollection is null)
        {
            (string Name, FontStyle styleKey) key = (Name, styleKey);
            if (s_designMetricsCache.TryGetValue(key, out TrueTypeMetricsCache.DesignMetrics? cached))
            {
                return cached;
            }

            TrueTypeMetricsCache.DesignMetrics computed = ComputeDesignMetrics(styleKey);
            s_designMetricsCache.TryAdd(key, computed);
            return computed;
        }

        return ComputeDesignMetrics(styleKey);
    }

    private TrueTypeMetricsCache.DesignMetrics ComputeDesignMetrics(FontStyle style)
    {
        SKTypeface typeface = CreateTypeface(style);
        try
        {
            return TrueTypeMetricsCache.GetMetrics(typeface);
        }
        finally
        {
            DisposeIfOwned(typeface);
        }
    }

    /// <summary>
    /// Returns the name, in the specified language, of this <see cref="FontFamily"/>.
    /// </summary>
    public string GetName(int language) => Name;

    internal bool IsPrivateCollection => _privateCollection is not null;

    internal SKTypeface CreateTypeface(FontStyle style)
    {
        SKTypeface? privateTf = _privateCollection?.CreateTypeface(Name, style);
        if (privateTf is not null)
        {
            return privateTf;
        }

        return SkiaFontFallbackRegistry.GetOrCreateTypeface(Name, style, DefaultSansSerifFamily);
    }

    private static void DisposeIfOwned(SKTypeface? typeface)
    {
        if (typeface is not null && !SkiaFontFallbackRegistry.IsSharedTypeface(typeface))
        {
            typeface.Dispose();
        }
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
        => obj is FontFamily other && string.Equals(Name, other.Name, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc/>
    public override int GetHashCode()
        => StringComparer.OrdinalIgnoreCase.GetHashCode(Name);

    /// <inheritdoc/>
    public override string ToString()
        => $"[FontFamily: Name={Name}]";

    /// <summary>Allows an object to try to free resources and perform other cleanup operations before it is reclaimed by garbage collection.</summary>
    ~FontFamily() => Dispose();

    /// <summary>
    /// Releases all resources used by this <see cref="FontFamily"/>.
    /// </summary>
    public void Dispose()
    {
        _disposed = true;
        GC.SuppressFinalize(this);
    }

    internal bool IsDisposed => _disposed;
}
