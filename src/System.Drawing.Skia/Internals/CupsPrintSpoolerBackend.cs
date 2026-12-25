#if !WINDOWS && !BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
#endif
using System.Drawing.Printing;

namespace System.Drawing.Internals;

/// <summary>
/// Cross-distro Unix (Linux, FreeBSD, macOS) CUPS &amp; LPD print spooler backend supporting
/// both CUPS 1.x/2.x (<c>libcups.so.2</c> / <c>libcups.2.dylib</c>) and OpenPrinting CUPS 3.x
/// (<c>libcups.so.3</c> / <c>libcups.3.dylib</c>) C ABIs cleanly without ABI confusion, plus
/// unprivileged <c>lpstat</c>/<c>lp</c> CLI and FreeBSD (<c>/usr/local</c>) / Ubuntu Snap fallbacks.
/// </summary>
internal sealed unsafe class CupsPrintSpoolerBackend : IPrintSpoolerBackend
{
    public string[] GetInstalledPrinters()
    {
#if !WINDOWS && !BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS
        if (IsSupportedUnixPlatform())
        {
            return QueryInstalledPrinters();
        }
#endif

        return [];
    }

    public string GetDefaultPrinterName()
    {
#if !WINDOWS && !BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS
        if (IsSupportedUnixPlatform())
        {
            return QueryDefaultPrinter();
        }
#endif

        return string.Empty;
    }

    public IPrintBackendSession? TryCreatePrintSession(PrintDocument document, string printerName)
    {
        ArgumentNullException.ThrowIfNull(document);

#if !WINDOWS && !BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS
        if (IsSupportedUnixPlatform() && !string.IsNullOrWhiteSpace(printerName))
        {
            return CupsPrintBackendSession.TryCreate(this, document, printerName);
        }
#endif

        return null;
    }

    internal bool SubmitPdfJob(string printerName, string pdfPath, string documentName, int copies)
    {
#if !WINDOWS && !BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS
        if (IsSupportedUnixPlatform())
        {
            if (TrySubmitViaLibCups(printerName, pdfPath, documentName, copies))
            {
                return true;
            }

            return TrySubmitViaLpCommand(printerName, pdfPath, documentName, copies);
        }
#endif

        return false;
    }

#if !WINDOWS && !BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS
    private const int HttpStatusContinue = 100;
    private const int IppStatusErrorThreshold = 0x0100; // IPP_STATUS_OK* are < 0x0100

    private enum CupsAbiVersion
    {
        None = 0,
        V2 = 2,
        V3 = 3,
    }

    // CUPS 1.x / 2.x (libcups.so.2 / libcups.2.dylib): 32 bytes on LP64, 20 bytes on ILP32
    [StructLayout(LayoutKind.Sequential)]
    private struct CupsDestV2
    {
        public nint Name;
        public nint Instance;
        public int IsDefault;
        public int NumOptions;
        public nint Options;
    }

    // OpenPrinting CUPS 3.x (libcups.so.3 / libcups.3.dylib): 40 bytes on LP64, 24 bytes on ILP32
    [StructLayout(LayoutKind.Sequential)]
    private struct CupsDestV3
    {
        public nint Name;
        public nint Instance;
        public byte IsDefault;
        public nuint NumOptions;
        public nint Options;
    }

    private static bool IsSupportedUnixPlatform()
        => OperatingSystem.IsLinux() || OperatingSystem.IsMacOS() || OperatingSystem.IsFreeBSD();

    private static CupsAbiVersion TryResolveLibCups(out nint lib)
    {
        // 1. Prefer explicit SONAME v2 (CUPS 2.x across Debian, Ubuntu, RHEL, SUSE, Alpine, Arch, FreeBSD, macOS).
        ReadOnlySpan<string> v2Candidates =
        [
            "libcups.so.2",
            "libcups.2.dylib",
        ];

        if (UnixNativeLibraryResolver.TryLoadFirst(v2Candidates, out lib))
        {
            return CupsAbiVersion.V2;
        }

        // 2. Explicit SONAME v3 (OpenPrinting libcups3 on modern Fedora/Ubuntu/Debian/Arch).
        ReadOnlySpan<string> v3Candidates =
        [
            "libcups.so.3",
            "libcups.3.dylib",
        ];

        if (UnixNativeLibraryResolver.TryLoadFirst(v3Candidates, out lib))
        {
            return CupsAbiVersion.V3;
        }

        // 3. Unversioned symlink fallback — strictly fingerprint exports to prevent V2/V3 struct ABI mismatch!
        ReadOnlySpan<string> unversionedCandidates =
        [
            "libcups.so",
            "libcups.dylib",
        ];

        if (UnixNativeLibraryResolver.TryLoadFirst(unversionedCandidates, out lib))
        {
            if (NativeLibrary.TryGetExport(lib, "cupsPrintFile", out _)
                || NativeLibrary.TryGetExport(lib, "cupsGetDests2", out _))
            {
                return CupsAbiVersion.V2;
            }

            if (NativeLibrary.TryGetExport(lib, "cupsCreateDestJob", out _)
                && NativeLibrary.TryGetExport(lib, "cupsStartDestDocument", out _))
            {
                return CupsAbiVersion.V3;
            }
        }

        lib = 0;
        return CupsAbiVersion.None;
    }

    private static string[] QueryInstalledPrinters()
    {
        if (TryGetCupsDestinations(out string[] cupsPrinters, out _))
        {
            return cupsPrinters;
        }

        if (TryQueryLpstatPrinters(out string[] lpstatPrinters, out _))
        {
            return lpstatPrinters;
        }

        var printers = new List<string>();
        TryParseCupsPrintersConf(printers, out _);
        if (printers.Count == 0)
        {
            TryParsePrintcap(printers);
        }

        return printers.ToArray();
    }

    private static string QueryDefaultPrinter()
    {
        if (TryGetCupsDestinations(out _, out string? cupsDefault) && !string.IsNullOrEmpty(cupsDefault))
        {
            return cupsDefault;
        }

        string? envPrinter = Environment.GetEnvironmentVariable("LPDEST")
            ?? Environment.GetEnvironmentVariable("PRINTER");
        if (!string.IsNullOrWhiteSpace(envPrinter))
        {
            return envPrinter;
        }

        if (TryQueryLpstatPrinters(out string[] lpstatPrinters, out string? lpstatDefault))
        {
            if (!string.IsNullOrEmpty(lpstatDefault))
            {
                return lpstatDefault;
            }

            if (lpstatPrinters.Length > 0)
            {
                return lpstatPrinters[0];
            }
        }

        var discovered = new List<string>();
        if (TryParseCupsPrintersConf(discovered, out string? confDefault) && !string.IsNullOrEmpty(confDefault))
        {
            return confDefault;
        }

        return discovered.Count > 0 ? discovered[0] : string.Empty;
    }

    private static bool TryGetCupsDestinations(out string[] printers, out string? defaultPrinter)
    {
        printers = [];
        defaultPrinter = null;

        CupsAbiVersion abi = TryResolveLibCups(out nint lib);
        return abi switch
        {
            CupsAbiVersion.V2 => TryGetCupsDestinationsV2(lib, out printers, out defaultPrinter),
            CupsAbiVersion.V3 => TryGetCupsDestinationsV3(lib, out printers, out defaultPrinter),
            _ => false,
        };
    }

    private static bool TryGetCupsDestinationsV2(nint lib, out string[] printers, out string? defaultPrinter)
    {
        printers = [];
        defaultPrinter = null;

        if (!NativeLibrary.TryGetExport(lib, "cupsGetDests", out nint pGetDests)
            || !NativeLibrary.TryGetExport(lib, "cupsFreeDests", out nint pFreeDests))
        {
            return false;
        }

        var cupsGetDests = (delegate* unmanaged[Cdecl]<nint*, int>)pGetDests;
        var cupsFreeDests = (delegate* unmanaged[Cdecl]<int, nint, void>)pFreeDests;

        nint destsPtr = 0;
        int count = cupsGetDests(&destsPtr);
        if (count <= 0 || destsPtr == 0)
        {
            return true;
        }

        try
        {
            var list = new List<string>(count);
            var dests = (CupsDestV2*)destsPtr;
            for (int i = 0; i < count; i++)
            {
                string? name = Marshal.PtrToStringUTF8(dests[i].Name);
                if (!string.IsNullOrWhiteSpace(name))
                {
                    list.Add(name);
                    if (dests[i].IsDefault != 0)
                    {
                        defaultPrinter = name;
                    }
                }
            }

            printers = list.ToArray();
            return true;
        }
        finally
        {
            cupsFreeDests(count, destsPtr);
        }
    }

    private static bool TryGetCupsDestinationsV3(nint lib, out string[] printers, out string? defaultPrinter)
    {
        printers = [];
        defaultPrinter = null;

        if (!NativeLibrary.TryGetExport(lib, "cupsGetDests", out nint pGetDests)
            || !NativeLibrary.TryGetExport(lib, "cupsFreeDests", out nint pFreeDests))
        {
            return false;
        }

        var cupsGetDests = (delegate* unmanaged[Cdecl]<nint, nint*, nuint>)pGetDests;
        var cupsFreeDests = (delegate* unmanaged[Cdecl]<nuint, nint, void>)pFreeDests;

        nint destsPtr = 0;
        nuint count = cupsGetDests(0, &destsPtr);
        if (count == 0 || destsPtr == 0)
        {
            return true;
        }

        try
        {
            int safeCount = (int)Math.Min(count, 4096u);
            var list = new List<string>(safeCount);
            var dests = (CupsDestV3*)destsPtr;
            for (int i = 0; i < safeCount; i++)
            {
                string? name = Marshal.PtrToStringUTF8(dests[i].Name);
                if (!string.IsNullOrWhiteSpace(name))
                {
                    list.Add(name);
                    if (dests[i].IsDefault != 0)
                    {
                        defaultPrinter = name;
                    }
                }
            }

            printers = list.ToArray();
            return true;
        }
        finally
        {
            cupsFreeDests(count, destsPtr);
        }
    }

    private static bool TrySubmitViaLibCups(string printerName, string pdfPath, string documentName, int copies)
    {
        CupsAbiVersion abi = TryResolveLibCups(out nint lib);
        return abi switch
        {
            CupsAbiVersion.V2 => TrySubmitViaLibCupsV2(lib, printerName, pdfPath, documentName, copies),
            CupsAbiVersion.V3 => TrySubmitViaLibCupsV3(lib, printerName, pdfPath, documentName, copies),
            _ => false,
        };
    }

    private static bool TrySubmitViaLibCupsV2(nint lib, string printerName, string pdfPath, string documentName, int copies)
    {
        if (!NativeLibrary.TryGetExport(lib, "cupsPrintFile", out nint pPrintFile))
        {
            return false;
        }

        var cupsPrintFile = (delegate* unmanaged[Cdecl]<nint, nint, nint, int, nint, int>)pPrintFile;
        NativeLibrary.TryGetExport(lib, "cupsAddOption", out nint pAddOption);
        NativeLibrary.TryGetExport(lib, "cupsFreeOptions", out nint pFreeOptions);

        nint pPrinter = Marshal.StringToCoTaskMemUTF8(printerName);
        nint pFile = Marshal.StringToCoTaskMemUTF8(pdfPath);
        nint pTitle = Marshal.StringToCoTaskMemUTF8(string.IsNullOrEmpty(documentName) ? "document" : documentName);
        nint pCopiesKey = 0;
        nint pCopiesVal = 0;
        int numOptions = 0;
        nint optionsPtr = 0;

        try
        {
            if (copies > 1 && pAddOption != 0 && pFreeOptions != 0)
            {
                var cupsAddOption = (delegate* unmanaged[Cdecl]<nint, nint, int, nint*, int>)pAddOption;
                pCopiesKey = Marshal.StringToCoTaskMemUTF8("copies");
                pCopiesVal = Marshal.StringToCoTaskMemUTF8(copies.ToString(CultureInfo.InvariantCulture));
                numOptions = cupsAddOption(pCopiesKey, pCopiesVal, numOptions, &optionsPtr);
            }

            int jobId = cupsPrintFile(pPrinter, pFile, pTitle, numOptions, optionsPtr);
            return jobId > 0;
        }
        finally
        {
            if (optionsPtr != 0 && pFreeOptions != 0)
            {
                var cupsFreeOptions = (delegate* unmanaged[Cdecl]<int, nint, void>)pFreeOptions;
                cupsFreeOptions(numOptions, optionsPtr);
            }

            if (pCopiesKey != 0)
            {
                Marshal.FreeCoTaskMem(pCopiesKey);
            }

            if (pCopiesVal != 0)
            {
                Marshal.FreeCoTaskMem(pCopiesVal);
            }

            Marshal.FreeCoTaskMem(pPrinter);
            Marshal.FreeCoTaskMem(pFile);
            Marshal.FreeCoTaskMem(pTitle);
        }
    }

    private static bool TrySubmitViaLibCupsV3(nint lib, string printerName, string pdfPath, string documentName, int copies)
    {
        if (!NativeLibrary.TryGetExport(lib, "cupsGetNamedDest", out nint pGetNamedDest)
            || !NativeLibrary.TryGetExport(lib, "cupsFreeDests", out nint pFreeDests)
            || !NativeLibrary.TryGetExport(lib, "cupsCopyDestInfo", out nint pCopyDestInfo)
            || !NativeLibrary.TryGetExport(lib, "cupsFreeDestInfo", out nint pFreeDestInfo)
            || !NativeLibrary.TryGetExport(lib, "cupsCreateDestJob", out nint pCreateDestJob)
            || !NativeLibrary.TryGetExport(lib, "cupsStartDestDocument", out nint pStartDestDoc)
            || !NativeLibrary.TryGetExport(lib, "cupsWriteRequestData", out nint pWriteReqData)
            || !NativeLibrary.TryGetExport(lib, "cupsFinishDestDocument", out nint pFinishDestDoc))
        {
            return false;
        }

        var cupsGetNamedDest = (delegate* unmanaged[Cdecl]<nint, nint, nint, nint>)pGetNamedDest;
        var cupsFreeDests = (delegate* unmanaged[Cdecl]<nuint, nint, void>)pFreeDests;
        var cupsCopyDestInfo = (delegate* unmanaged[Cdecl]<nint, nint, uint, nint>)pCopyDestInfo;
        var cupsFreeDestInfo = (delegate* unmanaged[Cdecl]<nint, void>)pFreeDestInfo;
        var cupsCreateDestJob = (delegate* unmanaged[Cdecl]<nint, nint, nint, int*, nint, nuint, nint, int>)pCreateDestJob;
        var cupsStartDestDoc = (delegate* unmanaged[Cdecl]<nint, nint, nint, int, nint, nint, nuint, nint, byte, int>)pStartDestDoc;
        var cupsWriteReqData = (delegate* unmanaged[Cdecl]<nint, byte*, nuint, int>)pWriteReqData;
        var cupsFinishDestDoc = (delegate* unmanaged[Cdecl]<nint, nint, nint, int>)pFinishDestDoc;

        NativeLibrary.TryGetExport(lib, "cupsAddIntegerOption", out nint pAddIntOption);
        NativeLibrary.TryGetExport(lib, "cupsFreeOptions", out nint pFreeOptions);

        byte[] pdfBytes = File.ReadAllBytes(pdfPath);
        string docTitle = string.IsNullOrEmpty(documentName) ? "document" : documentName;

        nint pPrinter = Marshal.StringToCoTaskMemUTF8(printerName);
        nint pTitle = Marshal.StringToCoTaskMemUTF8(docTitle);
        nint pFormat = Marshal.StringToCoTaskMemUTF8("application/pdf");
        nint pCopiesKey = 0;
        nuint numOptions = 0;
        nint optionsPtr = 0;
        nint dest = 0;
        nint dinfo = 0;

        try
        {
            dest = cupsGetNamedDest(0, pPrinter, 0);
            if (dest == 0)
            {
                return false;
            }

            dinfo = cupsCopyDestInfo(0, dest, 0);
            if (dinfo == 0)
            {
                return false;
            }

            if (copies > 1 && pAddIntOption != 0 && pFreeOptions != 0)
            {
                var cupsAddIntOption = (delegate* unmanaged[Cdecl]<nint, nint, nuint, nint*, nuint>)pAddIntOption;
                pCopiesKey = Marshal.StringToCoTaskMemUTF8("copies");
                numOptions = cupsAddIntOption(pCopiesKey, copies, numOptions, &optionsPtr);
            }

            int jobId = 0;
            int createStatus = cupsCreateDestJob(0, dest, dinfo, &jobId, pTitle, numOptions, optionsPtr);
            if (createStatus >= IppStatusErrorThreshold || jobId <= 0)
            {
                return false;
            }

            int startStatus = cupsStartDestDoc(0, dest, dinfo, jobId, pTitle, pFormat, 0, 0, 1);
            if (startStatus != HttpStatusContinue)
            {
                return false;
            }

            fixed (byte* pPdf = pdfBytes)
            {
                int writeStatus = cupsWriteReqData(0, pPdf, (nuint)pdfBytes.Length);
                if (writeStatus != HttpStatusContinue)
                {
                    return false;
                }
            }

            int finishStatus = cupsFinishDestDoc(0, dest, dinfo);
            return finishStatus < IppStatusErrorThreshold;
        }
        finally
        {
            if (dinfo != 0)
            {
                cupsFreeDestInfo(dinfo);
            }

            if (dest != 0)
            {
                cupsFreeDests(1, dest);
            }

            if (optionsPtr != 0 && pFreeOptions != 0)
            {
                var cupsFreeOptions = (delegate* unmanaged[Cdecl]<nuint, nint, void>)pFreeOptions;
                cupsFreeOptions(numOptions, optionsPtr);
            }

            if (pCopiesKey != 0)
            {
                Marshal.FreeCoTaskMem(pCopiesKey);
            }

            Marshal.FreeCoTaskMem(pPrinter);
            Marshal.FreeCoTaskMem(pTitle);
            Marshal.FreeCoTaskMem(pFormat);
        }
    }

    private static string ResolveCupsCliBinary(string binaryName)
    {
        // On FreeBSD, /usr/bin/lp and /usr/bin/lpstat belong to base-system legacy BSD lpd,
        // while CUPS installs its binaries under /usr/local/bin (or $LOCALBASE/bin).
        string? localBase = Environment.GetEnvironmentVariable("LOCALBASE");
        if (!string.IsNullOrWhiteSpace(localBase))
        {
            string customPath = Path.Combine(localBase, "bin", binaryName);
            if (File.Exists(customPath))
            {
                return customPath;
            }
        }

        if (OperatingSystem.IsFreeBSD())
        {
            string freeBsdCupsBin = Path.Combine("/usr/local/bin", binaryName);
            if (File.Exists(freeBsdCupsBin))
            {
                return freeBsdCupsBin;
            }
        }

        string snapCupsBin = Path.Combine("/snap/bin", $"cups.{binaryName}");
        if (File.Exists(snapCupsBin))
        {
            return snapCupsBin;
        }

        return binaryName;
    }

    private static bool TryQueryLpstatPrinters(out string[] printers, out string? defaultPrinter)
    {
        printers = [];
        defaultPrinter = null;

        try
        {
            string lpstatBin = ResolveCupsCliBinary("lpstat");
            var psi = new ProcessStartInfo(lpstatBin)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            psi.Environment["LC_ALL"] = "C";
            psi.ArgumentList.Add("-a");

            using Process? proc = Process.Start(psi);
            if (proc is null)
            {
                return false;
            }

            string output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(3_000);
            if (!proc.HasExited || proc.ExitCode != 0)
            {
                return false;
            }

            var discovered = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string rawLine in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                int spaceIdx = rawLine.IndexOf(' ');
                string queueName = (spaceIdx > 0 ? rawLine[..spaceIdx] : rawLine).Trim();
                if (!string.IsNullOrEmpty(queueName) && seen.Add(queueName))
                {
                    discovered.Add(queueName);
                }
            }

            // Query system/user default destination via `lpstat -d` with LC_ALL=C ("system default destination: <name>")
            var defPsi = new ProcessStartInfo(lpstatBin)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            defPsi.Environment["LC_ALL"] = "C";
            defPsi.ArgumentList.Add("-d");

            using Process? defProc = Process.Start(defPsi);
            if (defProc is not null)
            {
                string defOut = defProc.StandardOutput.ReadToEnd();
                defProc.WaitForExit(2_000);
                int colonIdx = defOut.IndexOf(':');
                if (colonIdx >= 0)
                {
                    string candidate = defOut[(colonIdx + 1)..].Trim();
                    if (!string.IsNullOrEmpty(candidate) && !candidate.Contains(' '))
                    {
                        defaultPrinter = candidate;
                    }
                }
            }

            printers = discovered.ToArray();
            return discovered.Count > 0 || !string.IsNullOrEmpty(defaultPrinter);
        }
        catch
        {
            return false;
        }
    }

    private static bool TrySubmitViaLpCommand(string printerName, string pdfPath, string documentName, int copies)
    {
        if (!IsSupportedUnixPlatform())
        {
            return false;
        }

        try
        {
            var psi = new ProcessStartInfo(ResolveCupsCliBinary("lp"))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            psi.ArgumentList.Add("-d");
            psi.ArgumentList.Add(printerName);
            if (!string.IsNullOrWhiteSpace(documentName))
            {
                psi.ArgumentList.Add("-t");
                psi.ArgumentList.Add(documentName);
            }

            if (copies > 1)
            {
                psi.ArgumentList.Add("-n");
                psi.ArgumentList.Add(copies.ToString(CultureInfo.InvariantCulture));
            }

            psi.ArgumentList.Add(pdfPath);
            using Process? proc = Process.Start(psi);
            if (proc is null)
            {
                return false;
            }

            proc.WaitForExit(10_000);
            return proc.HasExited && proc.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryParseCupsPrintersConf(List<string> printers, out string? defaultPrinter)
    {
        defaultPrinter = null;
        ReadOnlySpan<string> confPaths =
        [
            "/etc/cups/printers.conf",                      // Standard Linux
            "/usr/local/etc/cups/printers.conf",            // FreeBSD ports / pkg
            "/var/snap/cups/common/etc/cups/printers.conf", // Ubuntu Snap CUPS
        ];

        for (int i = 0; i < confPaths.Length; i++)
        {
            string confPath = confPaths[i];
            try
            {
                if (!File.Exists(confPath))
                {
                    continue;
                }

                foreach (string rawLine in File.ReadLines(confPath))
                {
                    ReadOnlySpan<char> line = rawLine.AsSpan().Trim();
                    if (line.StartsWith("<DefaultPrinter ", StringComparison.OrdinalIgnoreCase) && line.EndsWith(">"))
                    {
                        string name = line.Slice(16, line.Length - 17).Trim().ToString();
                        if (!string.IsNullOrEmpty(name))
                        {
                            defaultPrinter = name;
                            printers.Add(name);
                        }
                    }
                    else if (line.StartsWith("<Printer ", StringComparison.OrdinalIgnoreCase) && line.EndsWith(">"))
                    {
                        string name = line.Slice(9, line.Length - 10).Trim().ToString();
                        if (!string.IsNullOrEmpty(name))
                        {
                            printers.Add(name);
                        }
                    }
                }

                if (printers.Count > 0)
                {
                    return true;
                }
            }
            catch
            {
                // /etc/cups/printers.conf is often 0600 root:lp; continue to next fallback.
            }
        }

        return false;
    }

    private static void TryParsePrintcap(List<string> printers)
    {
        ReadOnlySpan<string> printcapPaths =
        [
            "/etc/printcap",
            "/usr/local/etc/printcap",
        ];

        for (int i = 0; i < printcapPaths.Length; i++)
        {
            string printcapPath = printcapPaths[i];
            try
            {
                if (!File.Exists(printcapPath))
                {
                    continue;
                }

                foreach (string rawLine in File.ReadLines(printcapPath))
                {
                    if (string.IsNullOrWhiteSpace(rawLine) || rawLine[0] is '#' or ' ' or '\t')
                    {
                        continue;
                    }

                    int sep = rawLine.IndexOfAny(['|', ':']);
                    string name = (sep > 0 ? rawLine[..sep] : rawLine).Trim();
                    if (!string.IsNullOrEmpty(name))
                    {
                        printers.Add(name);
                    }
                }

                if (printers.Count > 0)
                {
                    return;
                }
            }
            catch
            {
            }
        }
    }
#endif
}
