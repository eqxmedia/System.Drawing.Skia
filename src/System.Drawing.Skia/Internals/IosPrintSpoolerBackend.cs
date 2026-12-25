using System.Drawing.Printing;
#if IOS || MACCATALYST
using UIKit;
#endif

namespace System.Drawing.Internals;

internal sealed class IosPrintSpoolerBackend : IPrintSpoolerBackend
{
    internal const string SystemQueueName = "Apple System Print";
    internal const string PrintHandlerDataKey = "System.Drawing.Skia.iOS.PrintHandler";
    internal const string PrintAnchorViewDataKey = "System.Drawing.Skia.iOS.PrintAnchorView";

    public string[] GetInstalledPrinters()
    {
#if IOS || MACCATALYST || TVOS
        if (IsApplePrintingAvailable())
        {
            return [SystemQueueName];
        }
#endif

        return [];
    }

    public string GetDefaultPrinterName()
    {
#if IOS || MACCATALYST || TVOS
        if (IsApplePrintingAvailable())
        {
            return SystemQueueName;
        }
#endif

        return string.Empty;
    }

    public IPrintBackendSession? TryCreatePrintSession(PrintDocument document, string printerName)
    {
        ArgumentNullException.ThrowIfNull(document);

#if IOS || MACCATALYST || TVOS
        if (IsApplePrintingAvailable() && !string.IsNullOrWhiteSpace(printerName))
        {
            return IosPrintBackendSession.TryCreate(document);
        }
#endif

        return null;
    }

#if IOS || MACCATALYST || TVOS
    private static bool IsApplePrintingAvailable()
    {
        if (AppContext.GetData(PrintHandlerDataKey) is Action<byte[], string>)
        {
            return true;
        }

#if IOS || MACCATALYST
        try
        {
            bool available = false;
            if (Foundation.NSThread.IsMain)
            {
                available = UIPrintInteractionController.PrintingAvailable;
            }
            else
            {
                UIApplication.SharedApplication.InvokeOnMainThread(() =>
                {
                    available = UIPrintInteractionController.PrintingAvailable;
                });
            }

            return available;
        }
        catch
        {
            return false;
        }
#else
        return false;
#endif
    }
#endif
}
