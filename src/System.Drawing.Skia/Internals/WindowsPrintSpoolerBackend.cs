using System.Drawing.Printing;
#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
using System.Runtime.InteropServices;
#endif

namespace System.Drawing.Internals;

internal sealed unsafe class WindowsPrintSpoolerBackend : IPrintSpoolerBackend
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
        const uint flags = PrinterEnumLocal | PrinterEnumConnections;

        EnumPrintersW(flags, 0, 4, 0, 0, out uint bytesNeeded, out _);
        if (bytesNeeded == 0)
        {
            return [];
        }

        nint buffer = Marshal.AllocHGlobal((int)bytesNeeded);
        try
        {
            if (!EnumPrintersW(flags, 0, 4, buffer, bytesNeeded, out _, out uint count) || count == 0)
            {
                return [];
            }

            var results = new List<string>((int)count);
            var entries = (PrinterInfo4W*)buffer;
            for (uint i = 0; i < count; i++)
            {
                string? name = Marshal.PtrToStringUni(entries[i].PrinterName);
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

        Span<char> chars = cch <= 260 ? stackalloc char[cch] : new char[cch];
        fixed (char* pChars = chars)
        {
            if (!GetDefaultPrinterW(pChars, ref cch) || cch <= 0)
            {
                return string.Empty;
            }
        }

        int len = chars.IndexOf('\0');
        return len >= 0 ? new string(chars[..len]) : new string(chars);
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
    private static extern bool GetDefaultPrinterW(char* pszBuffer, ref int pcchBuffer);
#endif
}
