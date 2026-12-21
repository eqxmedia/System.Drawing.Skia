using System.ComponentModel;

namespace System.Drawing.Printing;

/// <summary>
/// Specifies the dimensions of the margins of a printed page.
/// </summary>
[TypeConverter(typeof(MarginsConverter))]
public class Margins : ICloneable
{
    private const int DefaultMarginHundredthsInch = 100;

    private int _left;
    private int _right;
    private int _top;
    private int _bottom;

    /// <summary>Initializes a new instance of the <see cref="Margins"/> class with 1-inch wide margins.</summary>
    public Margins()
        : this(DefaultMarginHundredthsInch, DefaultMarginHundredthsInch, DefaultMarginHundredthsInch, DefaultMarginHundredthsInch)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="Margins"/> class with the specified left, right, top, and bottom margins.</summary>
    public Margins(int left, int right, int top, int bottom)
    {
        Left = left;
        Right = right;
        Top = top;
        Bottom = bottom;
    }

    public int Left
    {
        get => _left;
        set
        {
            ValidateMargin(value, nameof(Left));
            _left = value;
        }
    }

    public int Right
    {
        get => _right;
        set
        {
            ValidateMargin(value, nameof(Right));
            _right = value;
        }
    }

    public int Top
    {
        get => _top;
        set
        {
            ValidateMargin(value, nameof(Top));
            _top = value;
        }
    }

    public int Bottom
    {
        get => _bottom;
        set
        {
            ValidateMargin(value, nameof(Bottom));
            _bottom = value;
        }
    }

    /// <summary>Retrieves a duplicate of this object, member by member.</summary>
    public object Clone() => MemberwiseClone();

    /// <inheritdoc/>
    public override bool Equals(object? obj)
        => obj is Margins other &&
           other._left == _left &&
           other._right == _right &&
           other._top == _top &&
           other._bottom == _bottom;

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(_left, _right, _top, _bottom);

    public static bool operator ==(Margins? m1, Margins? m2)
    {
        if (ReferenceEquals(m1, m2))
        {
            return true;
        }

        if (m1 is null || m2 is null)
        {
            return false;
        }

        return m1.Equals(m2);
    }

    public static bool operator !=(Margins? m1, Margins? m2) => !(m1 == m2);

    /// <inheritdoc/>
    public override string ToString()
        => $"[Margins Left={Left} Right={Right} Top={Top} Bottom={Bottom}]";

    private static void ValidateMargin(int value, string name)
    {
        if (value < 0)
        {
            throw new ArgumentException($"Value of '{value}' is not valid for '{name}'. '{name}' must be greater than or equal to 0.", name);
        }
    }
}
