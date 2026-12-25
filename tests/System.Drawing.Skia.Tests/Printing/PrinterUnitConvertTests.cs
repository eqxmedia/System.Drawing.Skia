using System.Drawing;
using System.Drawing.Printing;
using Xunit;

namespace System.Drawing.Skia.Tests.Printing;

public sealed class PrinterUnitConvertTests
{
    [Theory]
    [InlineData(100.0, PrinterUnit.Display, PrinterUnit.ThousandthsOfAnInch, 1000.0)]
    [InlineData(100.0, PrinterUnit.Display, PrinterUnit.HundredthsOfAMillimeter, 2540.0)]
    [InlineData(100.0, PrinterUnit.Display, PrinterUnit.TenthsOfAMillimeter, 254.0)]
    [InlineData(1000.0, PrinterUnit.ThousandthsOfAnInch, PrinterUnit.Display, 100.0)]
    [InlineData(2540.0, PrinterUnit.HundredthsOfAMillimeter, PrinterUnit.Display, 100.0)]
    [InlineData(254.0, PrinterUnit.TenthsOfAMillimeter, PrinterUnit.Display, 100.0)]
    public void Convert_Double_ConvertsBetweenAllUnits(double value, PrinterUnit from, PrinterUnit to, double expected)
    {
        double actual = PrinterUnitConvert.Convert(value, from, to);

        Assert.Equal(expected, actual, precision: 6);
    }

    [Fact]
    public void Convert_IntPointSizeRectangleMargins_ConvertCorrectly()
    {
        Assert.Equal(1000, PrinterUnitConvert.Convert(100, PrinterUnit.Display, PrinterUnit.ThousandthsOfAnInch));
        Assert.Equal(
            new Point(1000, 2000),
            PrinterUnitConvert.Convert(new Point(100, 200), PrinterUnit.Display, PrinterUnit.ThousandthsOfAnInch));
        Assert.Equal(
            new Size(8500, 11000),
            PrinterUnitConvert.Convert(new Size(850, 1100), PrinterUnit.Display, PrinterUnit.ThousandthsOfAnInch));
        Assert.Equal(
            new Rectangle(100, 200, 8500, 11000),
            PrinterUnitConvert.Convert(new Rectangle(10, 20, 850, 1100), PrinterUnit.Display, PrinterUnit.ThousandthsOfAnInch));

        var margins = new Margins(100, 100, 50, 50);
        Margins converted = PrinterUnitConvert.Convert(margins, PrinterUnit.Display, PrinterUnit.TenthsOfAMillimeter);
        Assert.Equal(new Margins(254, 254, 127, 127), converted);
    }

    [Fact]
    public void Convert_NullMargins_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => PrinterUnitConvert.Convert((Margins)null!, PrinterUnit.Display, PrinterUnit.TenthsOfAMillimeter));
    }
}
