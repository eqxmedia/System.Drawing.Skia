using System.Drawing.Printing;
#if BROWSER
using System.Runtime.InteropServices.JavaScript;
#endif

namespace System.Drawing.Internals;

internal sealed class BrowserPrintSpoolerBackend : IPrintSpoolerBackend
{
    internal const string SystemQueueName = "Browser System Print";
    internal const string PrintHandlerDataKey = "System.Drawing.Skia.Browser.PrintHandler";

    public string[] GetInstalledPrinters()
    {
#if BROWSER
        if (IsBrowserPrintingAvailable())
        {
            return [SystemQueueName];
        }
#endif

        return [];
    }

    public string GetDefaultPrinterName()
    {
#if BROWSER
        if (IsBrowserPrintingAvailable())
        {
            return SystemQueueName;
        }
#endif

        return string.Empty;
    }

    public IPrintBackendSession? TryCreatePrintSession(PrintDocument document, string printerName)
    {
        ArgumentNullException.ThrowIfNull(document);

#if BROWSER
        if (IsBrowserPrintingAvailable() && !string.IsNullOrWhiteSpace(printerName))
        {
            return BrowserPrintBackendSession.TryCreate(document);
        }
#endif

        return null;
    }

#if BROWSER
    private static bool IsBrowserPrintingAvailable()
    {
        if (!OperatingSystem.IsBrowser())
        {
            return false;
        }

        if (AppContext.GetData(PrintHandlerDataKey) is Action<byte[], string>)
        {
            return true;
        }

        try
        {
            JSObject global = JSHost.GlobalThis;
            return global.HasProperty("document") && global.HasProperty("window");
        }
        catch
        {
            return false;
        }
    }
#endif
}
