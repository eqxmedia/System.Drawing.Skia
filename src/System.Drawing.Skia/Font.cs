using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Drawing.Internals;
using System.Drawing.Interop;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using SkiaSharp;

namespace System.Drawing;

/// <summary>
/// Defines a particular format for text, including font face, size, and style attributes.
/// </summary>
[Serializable]
[TypeConverter(typeof(FontConverter))]
public sealed class Font : MarshalByRefObject, ICloneable, IDisposable, ISerializable
{
    private const byte DefaultGdiCharSet = 1;
    private const float FallbackLineHeightRatio = 1.2f;
    private const float SyntheticItalicSkewX = -0.25f;
    private static readonly ConcurrentDictionary<(string Name, FontStyle Style), float> s_namedLineHeightRatioCache = new();
    private static readonly ConditionalWeakTable<SKTypeface, StrongBox<float>> s_lineHeightRatioCache = new();

    private readonly string? _originalFontName;
    private readonly string _systemFontName = string.Empty;
    private SKTypeface? _typeface;
    private SkiaFontCache.FontSizeEntry? _defaultSharedEntry;
    private float _scaledSharedDpi;
    private SkiaFontCache.FontSizeEntry? _scaledSharedEntry;
    private SKFont? _skFont;
    private SKFont? _gridFitSkFont;
    private SKFont? _gdiMetricsSkFont;
    private SKFont? _clearTypeMetricsSkFont;
    private SKFont? _linearMetricsSkFont;
    private SKFontMetrics _skFontMetrics;
    private float _cachedSpacing;
    private bool _hasCachedMetrics;
    private float _scaledDpi;
    private SKFont? _scaledSkFont;
    private SKFont? _scaledGridFitSkFont;
    private SKFont? _scaledGdiMetricsSkFont;
    private SKFont? _scaledClearTypeMetricsSkFont;
    private SKFont? _scaledLinearMetricsSkFont;
    private SKFontMetrics _scaledFontMetrics;
    private bool _hasScaledMetrics;
    private bool _disposed;

    /// <summary>
    /// Initializes a new <see cref="Font"/> with the specified attributes.
    /// </summary>
    public Font(string familyName, float emSize, FontStyle style, GraphicsUnit unit, byte gdiCharSet, bool gdiVerticalFont)
        : this(new FontFamily(familyName), emSize, style, unit, gdiCharSet, gdiVerticalFont)
    {
        _originalFontName = familyName;
    }

    /// <summary>
    /// Initializes a new <see cref="Font"/> with the specified attributes.
    /// </summary>
    public Font(string familyName, float emSize, FontStyle style, GraphicsUnit unit, byte gdiCharSet)
        : this(familyName, emSize, style, unit, gdiCharSet, false)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="Font"/> with the specified attributes.
    /// </summary>
    public Font(string familyName, float emSize, FontStyle style, GraphicsUnit unit)
        : this(familyName, emSize, style, unit, DefaultGdiCharSet, false)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="Font"/> with the specified family name, size, and unit.
    /// </summary>
    public Font(string familyName, float emSize, GraphicsUnit unit)
        : this(familyName, emSize, FontStyle.Regular, unit, DefaultGdiCharSet, false)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="Font"/> with the specified family name, size, and style.
    /// </summary>
    public Font(string familyName, float emSize, FontStyle style)
        : this(familyName, emSize, style, GraphicsUnit.Point, DefaultGdiCharSet, false)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="Font"/> with the specified family name and size.
    /// </summary>
    public Font(string familyName, float emSize)
        : this(familyName, emSize, FontStyle.Regular, GraphicsUnit.Point, DefaultGdiCharSet, false)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="Font"/> with the specified <see cref="FontFamily"/>, size, style, unit, and GDI parameters.
    /// </summary>
    public Font(FontFamily family, float emSize, FontStyle style, GraphicsUnit unit, byte gdiCharSet, bool gdiVerticalFont)
    {
        ArgumentNullException.ThrowIfNull(family);
        if (emSize <= 0f || float.IsNaN(emSize) || float.IsInfinity(emSize))
        {
            throw new ArgumentException("Font size must be a positive finite number.", nameof(emSize));
        }

        FontFamily = family;
        Size = emSize;
        Style = style;
        Unit = unit;
        GdiCharSet = gdiCharSet;
        GdiVerticalFont = gdiVerticalFont;
    }

    /// <summary>
    /// Initializes a new <see cref="Font"/> with the specified <see cref="FontFamily"/>, size, style, unit, and GDI character set.
    /// </summary>
    public Font(FontFamily family, float emSize, FontStyle style, GraphicsUnit unit, byte gdiCharSet)
        : this(family, emSize, style, unit, gdiCharSet, false)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="Font"/> with the specified <see cref="FontFamily"/>, size, style, and unit.
    /// </summary>
    public Font(FontFamily family, float emSize, FontStyle style, GraphicsUnit unit)
        : this(family, emSize, style, unit, DefaultGdiCharSet, false)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="Font"/> with the specified <see cref="FontFamily"/>, size, and unit.
    /// </summary>
    public Font(FontFamily family, float emSize, GraphicsUnit unit)
        : this(family, emSize, FontStyle.Regular, unit, DefaultGdiCharSet, false)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="Font"/> with the specified <see cref="FontFamily"/>, size, and style.
    /// </summary>
    public Font(FontFamily family, float emSize, FontStyle style)
        : this(family, emSize, style, GraphicsUnit.Point, DefaultGdiCharSet, false)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="Font"/> with the specified <see cref="FontFamily"/> and size.
    /// </summary>
    public Font(FontFamily family, float emSize)
        : this(family, emSize, FontStyle.Regular, GraphicsUnit.Point, DefaultGdiCharSet, false)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="Font"/> based on an existing <see cref="Font"/> with a new <see cref="FontStyle"/>.
    /// </summary>
    public Font(Font prototype, FontStyle newStyle)
        : this((prototype ?? throw new ArgumentNullException(nameof(prototype))).FontFamily,
               prototype.Size, newStyle, prototype.Unit, prototype.GdiCharSet, prototype.GdiVerticalFont)
    {
    }

    private Font(SerializationInfo info, StreamingContext context)
    {
        ArgumentNullException.ThrowIfNull(info);
        string name = info.GetString("Name")
            ?? throw new SerializationException("Serialized font name is missing.");
        float size = info.GetSingle("Size");
        if (size <= 0f || float.IsNaN(size) || float.IsInfinity(size))
        {
            throw new SerializationException("Serialized font size must be a positive finite number.");
        }

        if (info.GetValue("Style", typeof(FontStyle)) is not FontStyle style)
        {
            throw new SerializationException("Serialized font style is missing.");
        }

        if (info.GetValue("Unit", typeof(GraphicsUnit)) is not GraphicsUnit unit)
        {
            throw new SerializationException("Serialized font unit is missing.");
        }

        FontFamily = new FontFamily(name);
        Size = size;
        Style = style;
        Unit = unit;
        GdiCharSet = DefaultGdiCharSet;
        GdiVerticalFont = false;
        _originalFontName = name;
    }

    /// <summary>Gets the <see cref="FontFamily"/> associated with this <see cref="Font"/>.</summary>
    public FontFamily FontFamily { get; }

    /// <summary>Gets the em-size of this <see cref="Font"/> measured in the units specified by <see cref="Unit"/>.</summary>
    public float Size { get; }

    /// <summary>Gets the em-size, in points, of this <see cref="Font"/>.</summary>
    public float SizeInPoints
    {
        get
        {
            if (Unit == GraphicsUnit.Point)
            {
                return Size;
            }

            float dpi = SystemDisplayDpi.DpiY;
            return SkiaExtensions.ToPixels(Size, Unit, dpi) * SkiaExtensions.PointsPerInch / dpi;
        }
    }

    /// <summary>Gets style information for this <see cref="Font"/>.</summary>
    public FontStyle Style { get; }

    /// <summary>Gets the unit of measure for this <see cref="Font"/>.</summary>
    public GraphicsUnit Unit { get; }

    /// <summary>Gets a byte value that specifies the GDI character set that this <see cref="Font"/> uses.</summary>
    public byte GdiCharSet { get; }

    /// <summary>Gets a value indicating whether this <see cref="Font"/> is derived from a GDI vertical font.</summary>
    public bool GdiVerticalFont { get; }

    /// <summary>Gets the face name of this <see cref="Font"/>.</summary>
    public string Name => FontFamily.Name;

    /// <summary>Gets the name of the font originally specified.</summary>
    public string? OriginalFontName => _originalFontName;

    /// <summary>Gets the name of the system font if <see cref="IsSystemFont"/> returns <c>true</c>.</summary>
    public string SystemFontName => _systemFontName;

    /// <summary>Gets a value indicating whether this <see cref="Font"/> is a member of <see cref="SystemFonts"/>.</summary>
    public bool IsSystemFont => !string.IsNullOrEmpty(_systemFontName);

    /// <summary>Gets a value indicating whether this <see cref="Font"/> is bold.</summary>
    public bool Bold => Style.HasFlag(FontStyle.Bold);

    /// <summary>Gets a value indicating whether this <see cref="Font"/> has italic style applied.</summary>
    public bool Italic => Style.HasFlag(FontStyle.Italic);

    /// <summary>Gets a value indicating whether this <see cref="Font"/> is underlined.</summary>
    public bool Underline => Style.HasFlag(FontStyle.Underline);

    /// <summary>Gets a value indicating whether this <see cref="Font"/> has a horizontal line through the font.</summary>
    public bool Strikeout => Style.HasFlag(FontStyle.Strikeout);

    /// <summary>Gets the line spacing of this font.</summary>
    public int Height => (int)Math.Ceiling(GetHeight());

    /// <summary>Creates a GDI logical font (LOGFONT) structure from this <see cref="Font"/>.</summary>
    public void ToLogFont(object logFont) => ToLogFont(logFont, null);

    /// <summary>Creates a GDI logical font (LOGFONT) structure from this <see cref="Font"/>.</summary>
    public void ToLogFont(object logFont, Graphics? graphics)
    {
        ArgumentNullException.ThrowIfNull(logFont);
        Type type = logFont.GetType();
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        float dpi = graphics?.DpiY ?? SystemDisplayDpi.DpiY;
        int lfHeight = -(int)MathF.Round(SkiaExtensions.ToPixels(Size, Unit, dpi));

        SetLogFontField(type, logFont, "lfHeight", lfHeight, Flags);
        SetLogFontField(type, logFont, "lfWidth", 0, Flags);
        SetLogFontField(type, logFont, "lfEscapement", 0, Flags);
        SetLogFontField(type, logFont, "lfOrientation", 0, Flags);
        SetLogFontField(type, logFont, "lfWeight", Bold ? 700 : 400, Flags);
        SetLogFontField(type, logFont, "lfItalic", (byte)(Italic ? 1 : 0), Flags);
        SetLogFontField(type, logFont, "lfUnderline", (byte)(Underline ? 1 : 0), Flags);
        SetLogFontField(type, logFont, "lfStrikeOut", (byte)(Strikeout ? 1 : 0), Flags);
        SetLogFontField(type, logFont, "lfCharSet", GdiCharSet, Flags);
        SetLogFontField(type, logFont, "lfFaceName", GdiVerticalFont ? "@" + Name : Name, Flags);
    }

    /// <summary>Creates a GDI <see cref="LOGFONT"/> structure from this <see cref="Font"/>.</summary>
    public void ToLogFont(out LOGFONT logFont) => ToLogFont(out logFont, null);

    /// <summary>Creates a GDI <see cref="LOGFONT"/> structure from this <see cref="Font"/>.</summary>
    public void ToLogFont(out LOGFONT logFont, Graphics? graphics)
    {
        logFont = default;
        float dpi = graphics?.DpiY ?? SystemDisplayDpi.DpiY;
        logFont.lfHeight = -(int)MathF.Round(SkiaExtensions.ToPixels(Size, Unit, dpi));
        logFont.lfWeight = Bold ? 700 : 400;
        logFont.lfItalic = Italic ? (byte)1 : (byte)0;
        logFont.lfUnderline = Underline ? (byte)1 : (byte)0;
        logFont.lfStrikeOut = Strikeout ? (byte)1 : (byte)0;
        logFont.lfCharSet = GdiCharSet;
        Span<char> span = logFont.lfFaceName;
        int len = Math.Min(Name.Length, span.Length - 1);
        Name.AsSpan(0, len).CopyTo(span);
        span[len] = '\0';
    }

    /// <summary>Creates a <see cref="Font"/> from the specified GDI logical font (LOGFONT) structure.</summary>
    public static Font FromLogFont(object lf) => FromLogFont(lf, IntPtr.Zero);

    /// <summary>Creates a <see cref="Font"/> from the specified GDI logical font (LOGFONT) structure and device context.</summary>
    public static Font FromLogFont(object lf, IntPtr hdc)
    {
        ArgumentNullException.ThrowIfNull(lf);
        Type type = lf.GetType();
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        string faceName = GetLogFontString(type, lf, "lfFaceName", Flags) ?? "Arial";
        bool vertical = faceName.StartsWith('@');
        if (vertical)
        {
            faceName = faceName[1..];
        }

        int lfHeight = GetLogFontInt(type, lf, "lfHeight", Flags, -12);
        int lfWeight = GetLogFontInt(type, lf, "lfWeight", Flags, 400);
        byte lfItalic = (byte)GetLogFontInt(type, lf, "lfItalic", Flags, 0);
        byte lfUnderline = (byte)GetLogFontInt(type, lf, "lfUnderline", Flags, 0);
        byte lfStrikeOut = (byte)GetLogFontInt(type, lf, "lfStrikeOut", Flags, 0);
        byte lfCharSet = (byte)GetLogFontInt(type, lf, "lfCharSet", Flags, 1);

        FontStyle style = FontStyle.Regular;
        if (lfWeight >= 600)
        {
            style |= FontStyle.Bold;
        }

        if (lfItalic != 0)
        {
            style |= FontStyle.Italic;
        }

        if (lfUnderline != 0)
        {
            style |= FontStyle.Underline;
        }

        if (lfStrikeOut != 0)
        {
            style |= FontStyle.Strikeout;
        }

        float pixelHeight = lfHeight != 0 ? MathF.Abs(lfHeight) : 12f;
        float emSizePoints = pixelHeight * SkiaExtensions.PointsPerInch / SystemDisplayDpi.DpiY;
        return new Font(faceName, emSizePoints, style, GraphicsUnit.Point, lfCharSet, vertical);
    }

    /// <summary>Creates a <see cref="Font"/> from the specified GDI <see cref="LOGFONT"/> structure.</summary>
    public static Font FromLogFont(in LOGFONT logFont) => FromLogFont(in logFont, IntPtr.Zero);

    /// <summary>Creates a <see cref="Font"/> from the specified GDI <see cref="LOGFONT"/> structure.</summary>
    public static Font FromLogFont(in LOGFONT logFont, IntPtr hdc)
    {
        LOGFONT copy = logFont;
        Span<char> span = copy.lfFaceName;
        int zero = span.IndexOf('\0');
        string name = (zero >= 0 ? span[..zero] : span).ToString();
        if (string.IsNullOrWhiteSpace(name))
        {
            name = "DejaVu Sans";
        }

        float size = MathF.Max(1f, MathF.Abs(logFont.lfHeight));
        FontStyle style = FontStyle.Regular;
        if (logFont.lfWeight >= 700)
        {
            style |= FontStyle.Bold;
        }

        if (logFont.lfItalic != 0)
        {
            style |= FontStyle.Italic;
        }

        if (logFont.lfUnderline != 0)
        {
            style |= FontStyle.Underline;
        }

        if (logFont.lfStrikeOut != 0)
        {
            style |= FontStyle.Strikeout;
        }

        return new Font(name, size, style, GraphicsUnit.Pixel, logFont.lfCharSet);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "LOGFONT struct/class fields are caller-defined reflection targets matching System.Drawing.Common.")]
    private static void SetLogFontField(Type type, object target, string name, object value, BindingFlags flags)
    {
        FieldInfo? field = type.GetField(name, flags);
        if (field is null)
        {
            return;
        }

        if (field.FieldType == value.GetType())
        {
            field.SetValue(target, value);
        }
        else if (field.FieldType == typeof(int))
        {
            field.SetValue(target, Convert.ToInt32(value));
        }
        else if (field.FieldType == typeof(byte))
        {
            field.SetValue(target, Convert.ToByte(value));
        }
        else if (field.FieldType == typeof(bool))
        {
            field.SetValue(target, Convert.ToInt32(value) != 0);
        }
        else if (field.FieldType == typeof(string))
        {
            field.SetValue(target, Convert.ToString(value) ?? string.Empty);
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "LOGFONT struct/class fields are caller-defined reflection targets matching System.Drawing.Common.")]
    private static int GetLogFontInt(Type type, object source, string name, BindingFlags flags, int defaultValue)
    {
        FieldInfo? field = type.GetField(name, flags);
        if (field?.GetValue(source) is { } val)
        {
            if (val is bool b)
            {
                return b ? 1 : 0;
            }

            return Convert.ToInt32(val);
        }

        return defaultValue;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "LOGFONT struct/class fields are caller-defined reflection targets matching System.Drawing.Common.")]
    private static string? GetLogFontString(Type type, object source, string name, BindingFlags flags)
    {
        FieldInfo? field = type.GetField(name, flags);
        return field?.GetValue(source) as string;
    }

    /// <summary>Returns the line spacing, in pixels, of this font.</summary>
    public float GetHeight() => GetHeight(SystemDisplayDpi.DpiY);

    /// <summary>Returns the line spacing, in pixels, of this font in the context of the specified <see cref="Graphics"/>.</summary>
    public float GetHeight(Graphics graphics)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        return GetHeight(graphics.DpiY);
    }

    /// <summary>Returns the line spacing, in pixels, of this font at the specified DPI.</summary>
    public float GetHeight(float dpi)
    {
        float pixelSize = SkiaExtensions.ToPixels(Size, Unit, dpi);
        if (TryGetDesignLineHeightRatio(out float ratio))
        {
            return pixelSize * ratio;
        }

        EnsureSKFontMetrics();
        if (_cachedSpacing > 0f)
        {
            return !IsDpiDependentUnit(Unit) || MathF.Abs(dpi - SkiaExtensions.DefaultDpi) < 0.01f
                ? _cachedSpacing
                : _cachedSpacing * (dpi / SkiaExtensions.DefaultDpi);
        }

        return pixelSize * FallbackLineHeightRatio;
    }

    private bool TryGetDesignLineHeightRatio(out float ratio)
    {
        if (!FontFamily.IsPrivateCollection)
        {
            FontStyle styleKey = Style & (FontStyle.Bold | FontStyle.Italic);
            (string Name, FontStyle Style) key = (FontFamily.Name, styleKey);
            if (!s_namedLineHeightRatioCache.TryGetValue(key, out ratio))
            {
                SKTypeface? typeface = GetSKFont().Typeface;
                ratio = typeface is not null ? ComputeDesignLineHeightRatio(typeface) : 0f;
                s_namedLineHeightRatioCache.TryAdd(key, ratio);
            }

            return ratio > 0f;
        }

        SKTypeface? privateTypeface = GetSKFont().Typeface;
        if (privateTypeface is null)
        {
            ratio = 0f;
            return false;
        }

        StrongBox<float> ratioBox = s_lineHeightRatioCache.GetValue(
            privateTypeface,
            static tf => new StrongBox<float>(ComputeDesignLineHeightRatio(tf)));
        ratio = ratioBox.Value;
        return ratio > 0f;
    }

    private static float ComputeDesignLineHeightRatio(SKTypeface typeface)
    {
        TrueTypeMetricsCache.DesignMetrics dm = TrueTypeMetricsCache.GetMetrics(typeface);
        return dm.EmHeight > 0 && dm.LineSpacing > 0
            ? (float)dm.LineSpacing / dm.EmHeight
            : 0f;
    }

    internal SKFont GetSKFont() => GetSKFont(SkiaExtensions.DefaultDpi);

    internal SKFont GetSKFont(float dpi)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (TryGetSharedEntry(dpi, out SkiaFontCache.FontSizeEntry? shared))
        {
            return shared.ExactFont;
        }

        if (!IsDpiDependentUnit(Unit) || MathF.Abs(dpi - SkiaExtensions.DefaultDpi) < 0.01f)
        {
            if (_skFont is null)
            {
                _typeface ??= FontFamily.CreateTypeface(Style);
                var pixelSize = SkiaExtensions.ToPixels(Size, Unit);
                _skFont = ApplySyntheticStyle(new SKFont(_typeface, pixelSize), _typeface);
            }
            return _skFont;
        }

        EnsureScaledDpiCache(dpi);
        return _scaledSkFont!;
    }

    internal SKFont GetGridFitSKFont() => GetGridFitSKFont(SkiaExtensions.DefaultDpi);

    internal SKFont GetGridFitSKFont(float dpi)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (TryGetSharedEntry(dpi, out SkiaFontCache.FontSizeEntry? shared))
        {
            return shared.GridFitFont;
        }

        SKFont exact = GetSKFont(dpi);
        // GDI+ grid-fit quantizes half-pixel sizes downward (e.g. 17.5px -> 17px, 22.5px -> 22px).
        float snapped = MathF.Max(1f, MathF.Ceiling(exact.Size - 0.5f));
        if (!IsDpiDependentUnit(Unit) || MathF.Abs(dpi - SkiaExtensions.DefaultDpi) < 0.01f)
        {
            _gridFitSkFont ??= ApplySyntheticStyle(new SKFont(_typeface!, snapped)
            {
                Hinting = SKFontHinting.Full,
                Subpixel = false,
            }, _typeface!);
            return _gridFitSkFont;
        }

        _scaledGridFitSkFont ??= ApplySyntheticStyle(new SKFont(_typeface!, snapped)
        {
            Hinting = SKFontHinting.Full,
            Subpixel = false,
        }, _typeface!);
        return _scaledGridFitSkFont;
    }

    internal SKFont GetGdiMetricsSKFont() => GetGdiMetricsSKFont(SkiaExtensions.DefaultDpi);

    internal SKFont GetGdiMetricsSKFont(float dpi)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (TryGetSharedEntry(dpi, out SkiaFontCache.FontSizeEntry? shared))
        {
            return shared.GdiMetricsFont;
        }

        SKFont gridFit = GetGridFitSKFont(dpi);
        if (!IsDpiDependentUnit(Unit) || MathF.Abs(dpi - SkiaExtensions.DefaultDpi) < 0.01f)
        {
            _gdiMetricsSkFont ??= CreateGdiMetricsFont(_typeface!, gridFit.Size);
            return _gdiMetricsSkFont;
        }

        _scaledGdiMetricsSkFont ??= CreateGdiMetricsFont(_typeface!, gridFit.Size);
        return _scaledGdiMetricsSkFont;
    }

    internal SKFont GetClearTypeMetricsSKFont(float dpi)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (TryGetSharedEntry(dpi, out SkiaFontCache.FontSizeEntry? shared))
        {
            return shared.ClearTypeMetricsFont;
        }

        SKFont gridFit = GetGridFitSKFont(dpi);
        if (!IsDpiDependentUnit(Unit) || MathF.Abs(dpi - SkiaExtensions.DefaultDpi) < 0.01f)
        {
            _clearTypeMetricsSkFont ??= CreateClearTypeMetricsFont(_typeface!, gridFit.Size);
            return _clearTypeMetricsSkFont;
        }

        _scaledClearTypeMetricsSkFont ??= CreateClearTypeMetricsFont(_typeface!, gridFit.Size);
        return _scaledClearTypeMetricsSkFont;
    }

    internal SKFont GetLinearMetricsSKFont(float dpi)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (TryGetSharedEntry(dpi, out SkiaFontCache.FontSizeEntry? shared))
        {
            return shared.LinearMetricsFont;
        }

        SKFont exact = GetSKFont(dpi);
        if (!IsDpiDependentUnit(Unit) || MathF.Abs(dpi - SkiaExtensions.DefaultDpi) < 0.01f)
        {
            _linearMetricsSkFont ??= CreateLinearMetricsFont(_typeface!, exact.Size);
            return _linearMetricsSkFont;
        }

        _scaledLinearMetricsSkFont ??= CreateLinearMetricsFont(_typeface!, exact.Size);
        return _scaledLinearMetricsSkFont;
    }

    internal SKFont? TryGetImmutableRenderSKFont(
        float dpi,
        bool useSnappedGridFit,
        bool isRotatedOrSheared,
        SKFontEdging edging,
        bool subpixel,
        bool unhintedSnapped = false)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return TryGetSharedEntry(dpi, out SkiaFontCache.FontSizeEntry? shared)
            ? shared.GetImmutableRenderFont(useSnappedGridFit, isRotatedOrSheared, edging, subpixel, unhintedSnapped)
            : null;
    }

    internal SKFontMetrics GetSKFontMetrics() => GetSKFontMetrics(SkiaExtensions.DefaultDpi);

    internal SKFontMetrics GetSKFontMetrics(float dpi)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (TryGetSharedEntry(dpi, out SkiaFontCache.FontSizeEntry? shared))
        {
            return shared.GetMetrics(out _);
        }

        if (!IsDpiDependentUnit(Unit) || MathF.Abs(dpi - SkiaExtensions.DefaultDpi) < 0.01f)
        {
            EnsureSKFontMetrics();
            return _skFontMetrics;
        }

        SKFont font = GetSKFont(dpi);
        if (!_hasScaledMetrics)
        {
            _scaledFontMetrics = font.Metrics;
            _hasScaledMetrics = true;
        }
        return _scaledFontMetrics;
    }

    private bool TryGetSharedEntry(float dpi, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out SkiaFontCache.FontSizeEntry? entry)
    {
        if (FontFamily.IsPrivateCollection)
        {
            entry = null;
            return false;
        }

        bool isDefaultDpi = !IsDpiDependentUnit(Unit) || MathF.Abs(dpi - SkiaExtensions.DefaultDpi) < 0.01f;
        if (isDefaultDpi && _defaultSharedEntry is not null)
        {
            entry = _defaultSharedEntry;
            return true;
        }

        if (!isDefaultDpi && _scaledSharedEntry is not null && MathF.Abs(_scaledSharedDpi - dpi) < 0.01f)
        {
            entry = _scaledSharedEntry;
            return true;
        }

        _typeface ??= FontFamily.CreateTypeface(Style);
        if (!SkiaFontFallbackRegistry.IsSharedTypeface(_typeface))
        {
            entry = null;
            return false;
        }

        float effectiveDpi = isDefaultDpi ? SkiaExtensions.DefaultDpi : dpi;
        float pixelSize = SkiaExtensions.ToPixels(Size, Unit, effectiveDpi);
        bool syntheticBold = Bold && !TypefaceStyleCache.IsBold(_typeface);
        bool syntheticItalic = Italic && !TypefaceStyleCache.IsItalic(_typeface);
        entry = SkiaFontCache.GetOrCreate(_typeface, pixelSize, syntheticBold, syntheticItalic);
        if (isDefaultDpi)
        {
            _defaultSharedEntry = entry;
        }
        else
        {
            _scaledSharedDpi = dpi;
            _scaledSharedEntry = entry;
        }

        return true;
    }

    private SKFont ApplySyntheticStyle(SKFont font, SKTypeface typeface)
    {
        if (Bold && !TypefaceStyleCache.IsBold(typeface))
        {
            font.Embolden = true;
        }
        if (Italic && !TypefaceStyleCache.IsItalic(typeface))
        {
            font.SkewX = SyntheticItalicSkewX;
        }
        return font;
    }

    private static bool IsDpiDependentUnit(GraphicsUnit unit)
        => unit is not (GraphicsUnit.Pixel or GraphicsUnit.World);

    private SKFont CreateGdiMetricsFont(SKTypeface typeface, float size)
        => ApplySyntheticStyle(new(typeface, size)
        {
            Edging = SKFontEdging.Alias,
            Hinting = SKFontHinting.Full,
            Subpixel = false,
        }, typeface);

    private SKFont CreateClearTypeMetricsFont(SKTypeface typeface, float size)
        => ApplySyntheticStyle(new(typeface, size)
        {
            Edging = SKFontEdging.SubpixelAntialias,
            Hinting = SKFontHinting.Full,
            Subpixel = false,
        }, typeface);

    private SKFont CreateLinearMetricsFont(SKTypeface typeface, float size)
        => ApplySyntheticStyle(new(typeface, size)
        {
            Edging = SKFontEdging.Antialias,
            Hinting = SKFontHinting.None,
            Subpixel = true,
            LinearMetrics = true,
        }, typeface);

    private void EnsureScaledDpiCache(float dpi)
    {
        if (_scaledSkFont is not null && MathF.Abs(_scaledDpi - dpi) < 0.01f)
        {
            return;
        }

        _defaultSharedEntry = null;
        _scaledSharedEntry = null;
        _scaledSharedDpi = 0f;
        DisposeScaledDpiCache();
        _typeface ??= FontFamily.CreateTypeface(Style);
        _scaledDpi = dpi;
        _scaledSkFont = ApplySyntheticStyle(new SKFont(_typeface, SkiaExtensions.ToPixels(Size, Unit, dpi)), _typeface);
    }

    private void DisposeScaledDpiCache()
    {
        _scaledLinearMetricsSkFont?.Dispose();
        _scaledLinearMetricsSkFont = null;
        _scaledClearTypeMetricsSkFont?.Dispose();
        _scaledClearTypeMetricsSkFont = null;
        _scaledGdiMetricsSkFont?.Dispose();
        _scaledGdiMetricsSkFont = null;
        _scaledGridFitSkFont?.Dispose();
        _scaledGridFitSkFont = null;
        _scaledSkFont?.Dispose();
        _scaledSkFont = null;
        _hasScaledMetrics = false;
        _scaledDpi = 0f;
    }

    private void EnsureSKFontMetrics()
    {
        SKFont font = GetSKFont();
        if (!_hasCachedMetrics)
        {
            _skFontMetrics = font.Metrics;
            _cachedSpacing = font.Spacing;
            _hasCachedMetrics = true;
        }
    }

    /// <summary>Creates an exact copy of this <see cref="Font"/>.</summary>
    public object Clone()
        => new Font(FontFamily, Size, Style, Unit, GdiCharSet, GdiVerticalFont);

    /// <inheritdoc/>
    public override bool Equals(object? obj)
        => obj is Font other
           && FontFamily.Equals(other.FontFamily)
           && MathF.Abs(Size - other.Size) < 1e-6f
           && Style == other.Style
           && Unit == other.Unit;

    /// <inheritdoc/>
    public override int GetHashCode()
        => HashCode.Combine(FontFamily, Size, Style, Unit);

    /// <inheritdoc/>
    public override string ToString()
        => $"[Font: Name={Name}, Size={Size}, Units={(int)Unit}, GdiCharSet={GdiCharSet}, GdiVerticalFont={GdiVerticalFont}]";

    /// <inheritdoc/>
    void ISerializable.GetObjectData(SerializationInfo info, StreamingContext context)
    {
        ArgumentNullException.ThrowIfNull(info);
        info.AddValue("Name", Name);
        info.AddValue("Size", Size);
        info.AddValue("Style", Style);
        info.AddValue("Unit", Unit);
    }

    /// <summary>Creates a <see cref="Font"/> from the specified Windows handle to a device context.</summary>
    public static Font FromHdc(IntPtr hdc) => GdiHandleInterop.FontFromHdc(hdc);

    /// <summary>Creates a <see cref="Font"/> from the specified Windows handle.</summary>
    public static Font FromHfont(IntPtr hfont) => GdiHandleInterop.FontFromHfont(hfont);

    /// <summary>Returns a handle to this <see cref="Font"/>.</summary>
    public IntPtr ToHfont()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return GdiHandleInterop.CreateHfont(this);
    }

    /// <summary>Allows an object to try to free resources and perform other cleanup operations before it is reclaimed by garbage collection.</summary>
    ~Font() => Dispose();

    /// <summary>Releases all resources used by this <see cref="Font"/>.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _defaultSharedEntry = null;
        _scaledSharedEntry = null;
        _scaledSharedDpi = 0f;
        DisposeScaledDpiCache();
        _linearMetricsSkFont?.Dispose();
        _linearMetricsSkFont = null;
        _clearTypeMetricsSkFont?.Dispose();
        _clearTypeMetricsSkFont = null;
        _gdiMetricsSkFont?.Dispose();
        _gdiMetricsSkFont = null;
        _gridFitSkFont?.Dispose();
        _gridFitSkFont = null;
        _skFont?.Dispose();
        _skFont = null;
        if (_typeface is not null && !SkiaFontFallbackRegistry.IsSharedTypeface(_typeface))
        {
            _typeface.Dispose();
        }
        _typeface = null;
        GC.SuppressFinalize(this);
    }
}
