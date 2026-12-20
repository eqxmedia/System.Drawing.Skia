namespace System.Drawing.Printing;

/// <summary>
/// Specifies a series of conversion methods that are useful when interoperating with the Win32 printing API. This class cannot be inherited.
/// </summary>
public sealed class PrinterUnitConvert
{
    private PrinterUnitConvert()
    {
    }

    public static double Convert(double value, PrinterUnit fromUnit, PrinterUnit toUnit)
    {
        double unitsFrom = UnitsPerDisplay(fromUnit);
        double unitsTo = UnitsPerDisplay(toUnit);
        return value * unitsTo / unitsFrom;
    }

    public static int Convert(int value, PrinterUnit fromUnit, PrinterUnit toUnit)
        => (int)Math.Round(Convert((double)value, fromUnit, toUnit));

    public static Point Convert(Point value, PrinterUnit fromUnit, PrinterUnit toUnit)
        => new(Convert(value.X, fromUnit, toUnit), Convert(value.Y, fromUnit, toUnit));

    public static Size Convert(Size value, PrinterUnit fromUnit, PrinterUnit toUnit)
        => new(Convert(value.Width, fromUnit, toUnit), Convert(value.Height, fromUnit, toUnit));

    public static Rectangle Convert(Rectangle value, PrinterUnit fromUnit, PrinterUnit toUnit)
        => new(
            Convert(value.X, fromUnit, toUnit),
            Convert(value.Y, fromUnit, toUnit),
            Convert(value.Width, fromUnit, toUnit),
            Convert(value.Height, fromUnit, toUnit));

    public static Margins Convert(Margins value, PrinterUnit fromUnit, PrinterUnit toUnit)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new Margins(
            Convert(value.Left, fromUnit, toUnit),
            Convert(value.Right, fromUnit, toUnit),
            Convert(value.Top, fromUnit, toUnit),
            Convert(value.Bottom, fromUnit, toUnit));
    }

    private static double UnitsPerDisplay(PrinterUnit unit) => unit switch
    {
        PrinterUnit.Display => 1.0,
        PrinterUnit.ThousandthsOfAnInch => 10.0,
        PrinterUnit.HundredthsOfAMillimeter => 25.4,
        PrinterUnit.TenthsOfAMillimeter => 2.54,
        _ => 1.0,
    };
}
