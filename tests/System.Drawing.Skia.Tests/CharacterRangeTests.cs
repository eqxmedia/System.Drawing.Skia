using Xunit;

namespace System.Drawing.Skia.Tests;

public sealed class CharacterRangeTests
{
    [Fact]
    public void DefaultValue_InitializesFirstAndLengthToZero()
    {
        CharacterRange range = default;

        Assert.Equal(0, range.First);
        Assert.Equal(0, range.Length);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(3, 7)]
    [InlineData(-1, 5)]
    [InlineData(10, -2)]
    public void Constructor_SetsFirstAndLength(int first, int length)
    {
        var range = new CharacterRange(first, length);

        Assert.Equal(first, range.First);
        Assert.Equal(length, range.Length);
    }

    [Fact]
    public void Properties_GetAndSet_UpdateValues()
    {
        var range = new CharacterRange(1, 2)
        {
            First = 12,
            Length = 24,
        };

        Assert.Equal(12, range.First);
        Assert.Equal(24, range.Length);
    }

    [Fact]
    public void Equals_TypedAndObject_ReturnsExpectedResults()
    {
        var a = new CharacterRange(4, 9);
        var b = new CharacterRange(4, 9);
        var diffFirst = new CharacterRange(5, 9);
        var diffLength = new CharacterRange(4, 10);

        Assert.True(a.Equals(b));
        Assert.True(a.Equals((object)b));
        Assert.False(a.Equals(diffFirst));
        Assert.False(a.Equals(diffLength));
        Assert.False(a.Equals((object)diffFirst));
        Assert.False(a.Equals(null));
        Assert.False(a.Equals("4..9"));
    }

    [Fact]
    public void EqualityAndInequalityOperators_ReturnExpectedResults()
    {
        var a = new CharacterRange(2, 6);
        var b = new CharacterRange(2, 6);
        var c = new CharacterRange(2, 7);

        Assert.True(a == b);
        Assert.False(a != b);
        Assert.False(a == c);
        Assert.True(a != c);
    }

    [Fact]
    public void GetHashCode_EqualInstancesMatchAndSwappedDiffer()
    {
        var a = new CharacterRange(3, 8);
        var b = new CharacterRange(3, 8);
        var swapped = new CharacterRange(8, 3);

        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a.GetHashCode(), swapped.GetHashCode());
    }

    [Fact]
    public void ImplementsIEquatableOfCharacterRange()
    {
        IEquatable<CharacterRange> equatable = new CharacterRange(1, 5);

        Assert.True(equatable.Equals(new CharacterRange(1, 5)));
        Assert.False(equatable.Equals(new CharacterRange(1, 6)));
    }
}
