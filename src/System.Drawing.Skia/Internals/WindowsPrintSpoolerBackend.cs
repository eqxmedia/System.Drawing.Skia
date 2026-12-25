using System.Drawing.Printing;
#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
using System.Runtime.InteropServices;
#endif

namespace System.Drawing.Internals;

internal sealed class WindowsPrintSpoolerBackend : IPrintSpoolerBackend
{
    public string[] GetInstalledPrinters()
    {
#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows())
        {
            return QueryInstalledPrinters();
        }
#endif

        return [];
    }

    public string GetDefaultPrinterName()
    {
#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows())
        {
            return QueryDefaultPrinter();
        }
#endif

        return string.Empty;
    }

    public IPrintBackendSession? TryCreatePrintSession(PrintDocument document, string printerName)
    {
        ArgumentNullException.ThrowIfNull(document);

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows())
        {
            return WindowsPrintBackendSession.TryCreate(document, printerName);
        }
#endif

        return null;
    }

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
    private static string[] QueryInstalledPrinters()
    {
        const uint PrinterEnumLocal = 0x0000_0002;
        const uint PrinterEnumConnections = 0x0000_0004;
        const uint Flags = PrinterEnumLocal | PrinterEnumConnections;

        EnumPrintersW(Flags, 0, 4, 0, 0, out uint bytesNeeded, out _);
        if (bytesNeeded == 0)
        {
            return [];
        }

        nint buffer = Marshal.AllocHGlobal((int)bytesNeeded);
        try
        {
            if (!EnumPrintersW(Flags, 0, 4, buffer, bytesNeeded, out _, out uint count) || count == 0)
            {
                return [];
            }

            var results = new List<string>((int)count);
            int entrySize = Marshal.SizeOf<PrinterInfo4W>();
            for (uint i = 0; i < count; i++)
            {
                PrinterInfo4W entry = Marshal.PtrToStructure<PrinterInfo4W>(buffer + (nint)(i * (uint)entrySize));
                string? name = Marshal.PtrToStringUni(entry.PrinterName);
                if (!string.IsNullOrWhiteSpace(name))
                {
                    results.Add(name);
                }
            }

            return results.ToArray();
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static string QueryDefaultPrinter()
    {
        int cch = 0;
        GetDefaultPrinterW(null, ref cch);
        if (cch <= 0)
        {
            return string.Empty;
        }

        char[] chars = new char[cch];
        if (!GetDefaultPrinterW(chars, ref cch) || cch <= 0)
        {
            return string.Empty;
        }

        int len = Array.IndexOf(chars, '\0');
        return len >= 0 ? new string(chars, 0, len) : new string(chars);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PrinterInfo4W
    {
        public nint PrinterName;
        public nint ServerName;
        public uint Attributes;
    }

    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool EnumPrintersW(
        uint flags,
        nint name,
        uint level,
        nint pPrinterEnum,
        uint cbBuf,
        out uint pcbNeeded,
        out uint pcReturned);

    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetDefaultPrinterW([Out] char[]? pszBuffer, ref int pcchBuffer);
#endif
}
