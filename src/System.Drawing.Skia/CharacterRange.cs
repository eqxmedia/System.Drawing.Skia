namespace System.Drawing;

/// <summary>
/// Specifies a range of character positions within a string.
/// </summary>
public struct CharacterRange : IEquatable<CharacterRange>
{
    /// <summary>Initializes a new instance of the <see cref="CharacterRange"/> structure, specifying a range of character positions within a string.</summary>
    public CharacterRange(int First, int Length)
    {
        this.First = First;
        this.Length = Length;
    }

    /// <summary>Gets or sets the position in the string of the first character of this <see cref="CharacterRange"/>.</summary>
    public int First { get; set; }

    /// <summary>Gets or sets the number of positions in this <see cref="CharacterRange"/>.</summary>
    public int Length { get; set; }

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is CharacterRange other && Equals(other);

    /// <inheritdoc/>
    public bool Equals(CharacterRange other) => First == other.First && Length == other.Length;

    public static bool operator ==(CharacterRange cr1, CharacterRange cr2) => cr1.Equals(cr2);

    public static bool operator !=(CharacterRange cr1, CharacterRange cr2) => !cr1.Equals(cr2);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(First, Length);
}
