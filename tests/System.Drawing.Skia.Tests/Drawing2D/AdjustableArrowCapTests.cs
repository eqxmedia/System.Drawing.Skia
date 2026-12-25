using System.Drawing.Drawing2D;
using Xunit;

namespace System.Drawing.Skia.Tests.Drawing2D;

public sealed class AdjustableArrowCapTests
{
    [Fact]
    public void TwoArgConstructor_DefaultsToFilledTrue()
    {
        using var cap = new AdjustableArrowCap(5f, 8f);

        Assert.Equal(5f, cap.Width);
        Assert.Equal(8f, cap.Height);
        Assert.True(cap.Filled);
        Assert.Equal(0f, cap.MiddleInset);
        Assert.Equal(LineCap.Flat, cap.BaseCap);
        Assert.Equal(1f, cap.WidthScale);
    }

    [Fact]
    public void ThreeArgConstructor_SetsFilledFlag()
    {
        using var cap = new AdjustableArrowCap(4f, 6f, isFilled: false);

        Assert.Equal(4f, cap.Width);
        Assert.Equal(6f, cap.Height);
        Assert.False(cap.Filled);
    }

    [Fact]
    public void Properties_CanBeUpdated()
    {
        using var cap = new AdjustableArrowCap(2f, 3f, isFilled: true);

        cap.Width = 10f;
        cap.Height = 12f;
        cap.MiddleInset = 1.5f;
        cap.Filled = false;
        cap.BaseInset = 0.5f;
        cap.StrokeJoin = LineJoin.Round;

        Assert.Equal(10f, cap.Width);
        Assert.Equal(12f, cap.Height);
        Assert.Equal(1.5f, cap.MiddleInset);
        Assert.False(cap.Filled);
        Assert.Equal(0.5f, cap.BaseInset);
        Assert.Equal(LineJoin.Round, cap.StrokeJoin);
    }
}
