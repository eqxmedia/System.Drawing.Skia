using System.Drawing.Printing;

namespace System.Drawing.Internals;

internal interface IPrintSpoolerBackend
{
    string[] GetInstalledPrinters();

    string GetDefaultPrinterName();

    IPrintBackendSession? TryCreatePrintSession(PrintDocument document, string printerName);
}
