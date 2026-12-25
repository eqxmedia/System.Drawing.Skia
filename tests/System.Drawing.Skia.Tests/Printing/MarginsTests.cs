using System.Drawing.Printing;
using Xunit;

namespace System.Drawing.Skia.Tests.Printing;

public sealed class MarginsTests
{
    [Fact]
    public void DefaultConstructor_SetsOneInchMargins()
    {
        var margins = new Margins();

        Assert.Equal(100, margins.Left);
        Assert.Equal(100, margins.Right);
        Assert.Equal(100, margins.Top);
        Assert.Equal(100, margins.Bottom);
        Assert.Equal("[Margins Left=100 Right=100 Top=100 Bottom=100]", margins.ToString());
    }

    [Fact]
    public void ParameterizedConstructorAndClone_PreserveValues()
    {
        var margins = new Margins(10, 20, 30, 40);
        var clone = Assert.IsType<Margins>(margins.Clone());

        Assert.NotSame(margins, clone);
        Assert.Equal(margins, clone);
        Assert.True(margins == clone);
        Assert.False(margins != clone);
        Assert.Equal(margins.GetHashCode(), clone.GetHashCode());

        clone.Left = 50;
        Assert.NotEqual(margins, clone);
        Assert.True(margins != clone);
        Assert.False(margins == clone);
    }

    [Fact]
    public void EqualityOperators_HandleNullsAndOtherTypes()
    {
        var margins = new Margins(1, 2, 3, 4);
        Margins? nullMargins = null;

        Assert.True(nullMargins == null);
        Assert.False(nullMargins != null);
        Assert.False(margins == null);
        Assert.False(null == margins);
        Assert.True(margins != null);
        Assert.False(margins.Equals("not margins"));
    }

    [Fact]
    public void NegativeValues_ThrowArgumentException()
    {
        Assert.Throws<ArgumentException>(() => new Margins(-1, 0, 0, 0));
        Assert.Throws<ArgumentException>(() => new Margins(0, -1, 0, 0));
        Assert.Throws<ArgumentException>(() => new Margins(0, 0, -1, 0));
        Assert.Throws<ArgumentException>(() => new Margins(0, 0, 0, -1));

        var margins = new Margins();
        Assert.Throws<ArgumentException>(() => margins.Left = -5);
        Assert.Throws<ArgumentException>(() => margins.Right = -5);
        Assert.Throws<ArgumentException>(() => margins.Top = -5);
        Assert.Throws<ArgumentException>(() => margins.Bottom = -5);
    }
}
