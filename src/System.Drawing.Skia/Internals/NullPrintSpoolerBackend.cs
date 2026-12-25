using System.Drawing.Printing;

namespace System.Drawing.Internals;

internal sealed class NullPrintSpoolerBackend : IPrintSpoolerBackend
{
    public static NullPrintSpoolerBackend Instance { get; } = new();

    private NullPrintSpoolerBackend()
    {
    }

    public string[] GetInstalledPrinters() => [];

    public string GetDefaultPrinterName() => string.Empty;

    public IPrintBackendSession? TryCreatePrintSession(PrintDocument document, string printerName) => null;
}
