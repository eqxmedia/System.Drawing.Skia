#if ANDROID
using Android.Content;
using Android.Content.PM;
using Android.Print;
#endif
using System.Drawing.Printing;

namespace System.Drawing.Internals;

internal sealed class AndroidPrintSpoolerBackend : IPrintSpoolerBackend
{
    internal const string SystemQueueName = "Android System Print";
    internal const string PrintActivityDataKey = "System.Drawing.Skia.Android.PrintActivity";
    internal const string PrintHandlerDataKey = "System.Drawing.Skia.Android.PrintHandler";

    public string[] GetInstalledPrinters()
    {
#if ANDROID
        if (IsAndroidPrintingAvailable())
        {
            return [SystemQueueName];
        }
#endif

        return [];
    }

    public string GetDefaultPrinterName()
    {
#if ANDROID
        if (IsAndroidPrintingAvailable())
        {
            return SystemQueueName;
        }
#endif

        return string.Empty;
    }

    public IPrintBackendSession? TryCreatePrintSession(PrintDocument document, string printerName)
    {
        ArgumentNullException.ThrowIfNull(document);

#if ANDROID
        if (IsAndroidPrintingAvailable() && !string.IsNullOrWhiteSpace(printerName))
        {
            return AndroidPrintBackendSession.TryCreate(document);
        }
#endif

        return null;
    }

#if ANDROID
    internal static Activity? ResolveTargetActivity()
    {
        if (AppContext.GetData(PrintActivityDataKey) is Activity explicitActivity && !explicitActivity.IsFinishing)
        {
            return explicitActivity;
        }

        return AndroidScreenCapture.GetCurrentActivity();
    }

    private static bool IsAndroidPrintingAvailable()
    {
        if (!OperatingSystem.IsAndroid())
        {
            return false;
        }

        if (AppContext.GetData(PrintHandlerDataKey) is Action<byte[], string>)
        {
            return true;
        }

        try
        {
            Context? context = (Context?)ResolveTargetActivity() ?? Application.Context;
            if (context is null)
            {
                return false;
            }

            PackageManager? pm = context.PackageManager;
            if (pm is not null && !pm.HasSystemFeature(PackageManager.FeaturePrinting))
            {
                return false;
            }

            return context.GetSystemService(Context.PrintService) is PrintManager;
        }
        catch
        {
            return false;
        }
    }
#endif
}
