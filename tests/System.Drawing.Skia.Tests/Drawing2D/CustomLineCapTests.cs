using System.Drawing;
using System.Drawing.Drawing2D;
using Xunit;

namespace System.Drawing.Skia.Tests.Drawing2D;

public sealed class CustomLineCapTests
{
    [Fact]
    public void TwoArgConstructor_SetsDefaultsAndClonesPaths()
    {
        using var fillPath = new GraphicsPath();
        fillPath.AddPolygon([new PointF(0, 0), new PointF(2, -4), new PointF(-2, -4)]);
        using var strokePath = new GraphicsPath();
        strokePath.AddLine(0, 0, 0, -4);

        using var cap = new CustomLineCap(fillPath, strokePath);

        Assert.Equal(LineCap.Flat, cap.BaseCap);
        Assert.Equal(0f, cap.BaseInset);
        Assert.Equal(LineJoin.Miter, cap.StrokeJoin);
        Assert.Equal(1f, cap.WidthScale);

        cap.GetStrokeCaps(out LineCap startCap, out LineCap endCap);
        Assert.Equal(LineCap.Flat, startCap);
        Assert.Equal(LineCap.Flat, endCap);
    }

    [Fact]
    public void ThreeAndFourArgConstructors_SetBaseCapAndInset()
    {
        using var cap3 = new CustomLineCap(null, null, LineCap.Round);
        Assert.Equal(LineCap.Round, cap3.BaseCap);
        Assert.Equal(0f, cap3.BaseInset);

        using var cap4 = new CustomLineCap(null, null, LineCap.Triangle, 2.5f);
        Assert.Equal(LineCap.Triangle, cap4.BaseCap);
        Assert.Equal(2.5f, cap4.BaseInset);
        Assert.Equal(1f, cap4.WidthScale);
    }

    [Fact]
    public void PropertiesAndStrokeCaps_CanBeModified()
    {
        using var cap = new CustomLineCap(null, null);

        cap.BaseCap = LineCap.Square;
        cap.BaseInset = 3.25f;
        cap.StrokeJoin = LineJoin.Bevel;
        cap.WidthScale = 2.5f;
        cap.SetStrokeCaps(LineCap.Round, LineCap.Triangle);

        Assert.Equal(LineCap.Square, cap.BaseCap);
        Assert.Equal(3.25f, cap.BaseInset);
        Assert.Equal(LineJoin.Bevel, cap.StrokeJoin);
        Assert.Equal(2.5f, cap.WidthScale);

        cap.GetStrokeCaps(out LineCap startCap, out LineCap endCap);
        Assert.Equal(LineCap.Round, startCap);
        Assert.Equal(LineCap.Triangle, endCap);
    }

    [Fact]
    public void Clone_CopiesAllPropertiesIndependently()
    {
        using var fillPath = new GraphicsPath();
        fillPath.AddRectangle(new RectangleF(-1, -1, 2, 2));
        using var cap = new CustomLineCap(fillPath, null, LineCap.Round, 1.5f)
        {
            StrokeJoin = LineJoin.Round,
            WidthScale = 3f,
        };
        cap.SetStrokeCaps(LineCap.Square, LineCap.DiamondAnchor);

        using var clone = (CustomLineCap)cap.Clone();

        Assert.NotSame(cap, clone);
        Assert.Equal(LineCap.Round, clone.BaseCap);
        Assert.Equal(1.5f, clone.BaseInset);
        Assert.Equal(LineJoin.Round, clone.StrokeJoin);
        Assert.Equal(3f, clone.WidthScale);

        clone.GetStrokeCaps(out LineCap startCap, out LineCap endCap);
        Assert.Equal(LineCap.Square, startCap);
        Assert.Equal(LineCap.DiamondAnchor, endCap);

        clone.WidthScale = 5f;
        Assert.Equal(3f, cap.WidthScale);
    }

    [Fact]
    public void Dispose_CanBeCalledMultipleTimes()
    {
        var cap = new CustomLineCap(null, null);
        cap.Dispose();
        cap.Dispose();

        Assert.Equal(LineCap.Flat, cap.BaseCap);
    }
}
