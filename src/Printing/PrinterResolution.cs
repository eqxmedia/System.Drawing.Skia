namespace System.Drawing.Printing;

/// <summary>
/// Represents the resolution supported by a printer.
/// </summary>
public class PrinterResolution
{
    /// <summary>Initializes a new instance of the <see cref="PrinterResolution"/> class.</summary>
    public PrinterResolution()
    {
        Kind = PrinterResolutionKind.Custom;
    }

    internal PrinterResolution(PrinterResolutionKind kind, int x, int y)
    {
        Kind = kind;
        X = x;
        Y = y;
    }

    public PrinterResolutionKind Kind { get; set; }
    public int X { get; set; }
    public int Y { get; set; }

    /// <inheritdoc/>
    public override string ToString()
        => Kind != PrinterResolutionKind.Custom
            ? $"[PrinterResolution {Kind}]"
            : $"[PrinterResolution X={X} Y={Y}]";
}
