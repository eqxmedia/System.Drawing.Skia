using System.ComponentModel;
using System.Drawing.Text;

namespace System.Drawing;

/// <summary>
/// Encapsulates text layout information (such as alignment, orientation and tab stops) and display manipulations.
/// </summary>
public sealed class StringFormat : MarshalByRefObject, ICloneable, IDisposable
{
    private StringAlignment _alignment = StringAlignment.Near;
    private StringAlignment _lineAlignment = StringAlignment.Near;
    private StringTrimming _trimming = StringTrimming.Character;
    private HotkeyPrefix _hotkeyPrefix = HotkeyPrefix.None;
    private CharacterRange[]? _measurableRanges;
    private float _firstTabOffset;
    private float[]? _tabStops;
    private bool _isGenericTypographic;
    private bool _disposed;

    /// <summary>Initializes a new <see cref="StringFormat"/> object.</summary>
    public StringFormat()
    {
        // No unmanaged state: the finalizer exists only for System.Drawing.Common binary compatibility.
        GC.SuppressFinalize(this);
    }

    /// <summary>Initializes a new <see cref="StringFormat"/> object with the specified <see cref="StringFormatFlags"/> enumeration.</summary>
    public StringFormat(StringFormatFlags options)
    {
        FormatFlags = options;
        GC.SuppressFinalize(this);
    }

    /// <summary>Initializes a new <see cref="StringFormat"/> object with the specified <see cref="StringFormatFlags"/> enumeration and language.</summary>
    public StringFormat(StringFormatFlags options, int language)
    {
        FormatFlags = options;
        DigitSubstitutionLanguage = language;
        GC.SuppressFinalize(this);
    }

    /// <summary>Initializes a new <see cref="StringFormat"/> object from the specified existing <see cref="StringFormat"/>.</summary>
    public StringFormat(StringFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);
        Alignment = format.Alignment;
        LineAlignment = format.LineAlignment;
        FormatFlags = format.FormatFlags;
        Trimming = format.Trimming;
        HotkeyPrefix = format.HotkeyPrefix;
        DigitSubstitutionLanguage = format.DigitSubstitutionLanguage;
        DigitSubstitutionMethod = format.DigitSubstitutionMethod;
        _isGenericTypographic = format._isGenericTypographic;
        if (format._measurableRanges is not null)
        {
            _measurableRanges = (CharacterRange[])format._measurableRanges.Clone();
        }
        _firstTabOffset = format._firstTabOffset;
        if (format._tabStops is not null)
        {
            _tabStops = (float[])format._tabStops.Clone();
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>Gets or sets horizontal alignment of the string.</summary>
    public StringAlignment Alignment
    {
        get => _alignment;
        set
        {
            if (value is < StringAlignment.Near or > StringAlignment.Far)
            {
                throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(StringAlignment));
            }
            _alignment = value;
        }
    }

    /// <summary>Gets or sets the vertical alignment of the string.</summary>
    public StringAlignment LineAlignment
    {
        get => _lineAlignment;
        set
        {
            if (value is < StringAlignment.Near or > StringAlignment.Far)
            {
                throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(StringAlignment));
            }
            _lineAlignment = value;
        }
    }

    /// <summary>Gets or sets a <see cref="StringFormatFlags"/> enumeration that contains formatting information.</summary>
    public StringFormatFlags FormatFlags { get; set; }

    /// <summary>Gets or sets the <see cref="StringTrimming"/> enumeration for this <see cref="StringFormat"/> object.</summary>
    public StringTrimming Trimming
    {
        get => _trimming;
        set
        {
            if (value is < StringTrimming.None or > StringTrimming.EllipsisPath)
            {
                throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(StringTrimming));
            }
            _trimming = value;
        }
    }

    /// <summary>Gets or sets the <see cref="Text.HotkeyPrefix"/> object for this <see cref="StringFormat"/> object.</summary>
    public HotkeyPrefix HotkeyPrefix
    {
        get => _hotkeyPrefix;
        set
        {
            if (value is < HotkeyPrefix.None or > HotkeyPrefix.Hide)
            {
                throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(HotkeyPrefix));
            }
            _hotkeyPrefix = value;
        }
    }

    /// <summary>Gets the language that is used when local digits are substituted for western digits.</summary>
    public int DigitSubstitutionLanguage { get; private set; }

    /// <summary>Gets the method to be used for digit substitution.</summary>
    public StringDigitSubstitute DigitSubstitutionMethod { get; private set; } = StringDigitSubstitute.User;

    /// <summary>Specifies an array of <see cref="CharacterRange"/> structures that represent the ranges of characters measured by a call to MeasureCharacterRanges.</summary>
    public void SetMeasurableCharacterRanges(CharacterRange[] ranges)
    {
        ArgumentNullException.ThrowIfNull(ranges);
        _measurableRanges = (CharacterRange[])ranges.Clone();
    }

    /// <summary>Specifies the language and method to be used when local digits are substituted for western digits.</summary>
    public void SetDigitSubstitution(int language, StringDigitSubstitute substitute)
    {
        DigitSubstitutionLanguage = language;
        DigitSubstitutionMethod = substitute;
    }

    /// <summary>Sets tab stops for this <see cref="StringFormat"/> object.</summary>
    public void SetTabStops(float firstTabOffset, float[] tabStops)
    {
        ArgumentNullException.ThrowIfNull(tabStops);
        if (firstTabOffset < 0f)
        {
            throw new ArgumentException("First tab offset must be non-negative.", nameof(firstTabOffset));
        }

        _firstTabOffset = firstTabOffset;
        _tabStops = (float[])tabStops.Clone();
    }

    /// <summary>Gets the tab stops for this <see cref="StringFormat"/> object.</summary>
    public float[] GetTabStops(out float firstTabOffset)
    {
        firstTabOffset = _firstTabOffset;
        return _tabStops is not null ? (float[])_tabStops.Clone() : [];
    }

    internal CharacterRange[]? GetMeasurableCharacterRangesInternal() => _measurableRanges;
    internal float FirstTabOffsetInternal => _firstTabOffset;
    internal float[]? TabStopsInternal => _tabStops;
    internal bool IsGenericTypographic => _isGenericTypographic;

    /// <summary>Gets a generic default <see cref="StringFormat"/> object.</summary>
    public static StringFormat GenericDefault => new();

    /// <summary>Gets a generic typographic <see cref="StringFormat"/> object.</summary>
    public static StringFormat GenericTypographic => new()
    {
        FormatFlags = StringFormatFlags.FitBlackBox | StringFormatFlags.LineLimit | StringFormatFlags.NoClip,
        Trimming = StringTrimming.None,
        _isGenericTypographic = true,
    };

    /// <inheritdoc/>
    public object Clone() => new StringFormat(this);

    /// <inheritdoc/>
    public override string ToString() => $"[StringFormat, FormatFlags={FormatFlags}]";

    /// <summary>Allows an object to try to free resources and perform other cleanup operations before it is reclaimed by garbage collection.</summary>
    ~StringFormat() => Dispose();

    /// <summary>Releases all resources used by this <see cref="StringFormat"/> object.</summary>
    public void Dispose()
    {
        _disposed = true;
        GC.SuppressFinalize(this);
    }

    internal bool IsDisposed => _disposed;
}
