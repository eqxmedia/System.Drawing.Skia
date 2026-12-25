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
internal sealed class CupsPrintSpoolerBackend : IPrintSpoolerBackend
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
            return CupsPrintBackendSession.TryCreate(document, printerName);
        }
#endif

        return null;
    }

    internal static bool SubmitPdfJob(string printerName, string pdfPath, string documentName, int copies)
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
    private const string CupsV2Library = "__sdskia_cups_v2";
    private const string CupsV3Library = "__sdskia_cups_v3";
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
            UnixDllImportResolver.Register(CupsV2Library, lib);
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
            UnixDllImportResolver.Register(CupsV3Library, lib);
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
                UnixDllImportResolver.Register(CupsV2Library, lib);
                return CupsAbiVersion.V2;
            }

            if (NativeLibrary.TryGetExport(lib, "cupsCreateDestJob", out _)
                && NativeLibrary.TryGetExport(lib, "cupsStartDestDocument", out _))
            {
                UnixDllImportResolver.Register(CupsV3Library, lib);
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

        if (!NativeLibrary.TryGetExport(lib, "cupsGetDests", out _)
            || !NativeLibrary.TryGetExport(lib, "cupsFreeDests", out _))
        {
            return false;
        }

        int count = CupsGetDestsV2(out nint destsPtr);
        if (count <= 0 || destsPtr == 0)
        {
            return true;
        }

        try
        {
            var list = new List<string>(count);
            int structSize = Marshal.SizeOf<CupsDestV2>();
            for (int i = 0; i < count; i++)
            {
                CupsDestV2 dest = Marshal.PtrToStructure<CupsDestV2>(destsPtr + (i * structSize));
                string? name = Marshal.PtrToStringUTF8(dest.Name);
                if (!string.IsNullOrWhiteSpace(name))
                {
                    list.Add(name);
                    if (dest.IsDefault != 0)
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
            CupsFreeDestsV2(count, destsPtr);
        }
    }

    private static bool TryGetCupsDestinationsV3(nint lib, out string[] printers, out string? defaultPrinter)
    {
        printers = [];
        defaultPrinter = null;

        if (!NativeLibrary.TryGetExport(lib, "cupsGetDests", out _)
            || !NativeLibrary.TryGetExport(lib, "cupsFreeDests", out _))
        {
            return false;
        }

        nuint count = CupsGetDestsV3(0, out nint destsPtr);
        if (count == 0 || destsPtr == 0)
        {
            return true;
        }

        try
        {
            int safeCount = (int)Math.Min(count, 4096u);
            var list = new List<string>(safeCount);
            int structSize = Marshal.SizeOf<CupsDestV3>();
            for (int i = 0; i < safeCount; i++)
            {
                CupsDestV3 dest = Marshal.PtrToStructure<CupsDestV3>(destsPtr + (i * structSize));
                string? name = Marshal.PtrToStringUTF8(dest.Name);
                if (!string.IsNullOrWhiteSpace(name))
                {
                    list.Add(name);
                    if (dest.IsDefault != 0)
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
            CupsFreeDestsV3(count, destsPtr);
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
        if (!NativeLibrary.TryGetExport(lib, "cupsPrintFile", out _))
        {
            return false;
        }

        bool hasOptionsApi = NativeLibrary.TryGetExport(lib, "cupsAddOption", out _)
            && NativeLibrary.TryGetExport(lib, "cupsFreeOptions", out _);

        nint pPrinter = Marshal.StringToCoTaskMemUTF8(printerName);
        nint pFile = Marshal.StringToCoTaskMemUTF8(pdfPath);
        nint pTitle = Marshal.StringToCoTaskMemUTF8(string.IsNullOrEmpty(documentName) ? "document" : documentName);
        nint pCopiesKey = 0;
        nint pCopiesVal = 0;
        int numOptions = 0;
        nint optionsPtr = 0;

        try
        {
            if (copies > 1 && hasOptionsApi)
            {
                pCopiesKey = Marshal.StringToCoTaskMemUTF8("copies");
                pCopiesVal = Marshal.StringToCoTaskMemUTF8(copies.ToString(CultureInfo.InvariantCulture));
                numOptions = CupsAddOptionV2(pCopiesKey, pCopiesVal, numOptions, ref optionsPtr);
            }

            int jobId = CupsPrintFileV2(pPrinter, pFile, pTitle, numOptions, optionsPtr);
            return jobId > 0;
        }
        finally
        {
            if (optionsPtr != 0 && hasOptionsApi)
            {
                CupsFreeOptionsV2(numOptions, optionsPtr);
            }

            FreeCoTaskMemIfNonZero(pCopiesKey);
            FreeCoTaskMemIfNonZero(pCopiesVal);
            Marshal.FreeCoTaskMem(pPrinter);
            Marshal.FreeCoTaskMem(pFile);
            Marshal.FreeCoTaskMem(pTitle);
        }
    }

    private static bool HasLibCupsV3Exports(nint lib)
        => NativeLibrary.TryGetExport(lib, "cupsGetNamedDest", out _)
            && NativeLibrary.TryGetExport(lib, "cupsFreeDests", out _)
            && NativeLibrary.TryGetExport(lib, "cupsCopyDestInfo", out _)
            && NativeLibrary.TryGetExport(lib, "cupsFreeDestInfo", out _)
            && NativeLibrary.TryGetExport(lib, "cupsCreateDestJob", out _)
            && NativeLibrary.TryGetExport(lib, "cupsStartDestDocument", out _)
            && NativeLibrary.TryGetExport(lib, "cupsWriteRequestData", out _)
            && NativeLibrary.TryGetExport(lib, "cupsFinishDestDocument", out _);

    private static bool TrySubmitViaLibCupsV3(nint lib, string printerName, string pdfPath, string documentName, int copies)
    {
        if (!HasLibCupsV3Exports(lib))
        {
            return false;
        }

        bool hasOptionsApi = NativeLibrary.TryGetExport(lib, "cupsAddIntegerOption", out _)
            && NativeLibrary.TryGetExport(lib, "cupsFreeOptions", out _);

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
            dest = CupsGetNamedDestV3(0, pPrinter, 0);
            if (dest == 0)
            {
                return false;
            }

            dinfo = CupsCopyDestInfoV3(0, dest, 0);
            if (dinfo == 0)
            {
                return false;
            }

            if (copies > 1 && hasOptionsApi)
            {
                pCopiesKey = Marshal.StringToCoTaskMemUTF8("copies");
                numOptions = CupsAddIntegerOptionV3(pCopiesKey, copies, numOptions, ref optionsPtr);
            }

            return SubmitCupsV3Document(dest, dinfo, pTitle, pFormat, numOptions, optionsPtr, pdfBytes);
        }
        finally
        {
            FreeCupsV3Resources(dinfo, dest, optionsPtr, numOptions, hasOptionsApi);
            FreeCoTaskMemIfNonZero(pCopiesKey);
            Marshal.FreeCoTaskMem(pPrinter);
            Marshal.FreeCoTaskMem(pTitle);
            Marshal.FreeCoTaskMem(pFormat);
        }
    }

    private static bool SubmitCupsV3Document(
        nint dest,
        nint dinfo,
        nint pTitle,
        nint pFormat,
        nuint numOptions,
        nint optionsPtr,
        byte[] pdfBytes)
    {
        int createStatus = CupsCreateDestJobV3(0, dest, dinfo, out int jobId, pTitle, numOptions, optionsPtr);
        if (createStatus >= IppStatusErrorThreshold || jobId <= 0)
        {
            return false;
        }

        int startStatus = CupsStartDestDocumentV3(0, dest, dinfo, jobId, pTitle, pFormat, 0, 0, 1);
        if (startStatus != HttpStatusContinue)
        {
            return false;
        }

        int writeStatus = CupsWriteRequestDataV3(0, pdfBytes, (nuint)pdfBytes.Length);
        if (writeStatus != HttpStatusContinue)
        {
            return false;
        }

        return CupsFinishDestDocumentV3(0, dest, dinfo) < IppStatusErrorThreshold;
    }

    private static void FreeCupsV3Resources(nint dinfo, nint dest, nint optionsPtr, nuint numOptions, bool hasOptionsApi)
    {
        if (dinfo != 0)
        {
            CupsFreeDestInfoV3(dinfo);
        }

        if (dest != 0)
        {
            CupsFreeDestsV3(1, dest);
        }

        if (optionsPtr != 0 && hasOptionsApi)
        {
            CupsFreeOptionsV3(numOptions, optionsPtr);
        }
    }

    private static void FreeCoTaskMemIfNonZero(nint ptr)
    {
        if (ptr != 0)
        {
            Marshal.FreeCoTaskMem(ptr);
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
            if (!TryRunLpstat(lpstatBin, "-a", 3_000, requireZeroExit: true, out string listOutput))
            {
                return false;
            }

            printers = ParseLpstatPrinters(listOutput);

            // Query system/user default destination via `lpstat -d` with LC_ALL=C ("system default destination: <name>")
            if (TryRunLpstat(lpstatBin, "-d", 2_000, requireZeroExit: false, out string defaultOutput))
            {
                defaultPrinter = ParseLpstatDefault(defaultOutput);
            }

            return printers.Length > 0 || !string.IsNullOrEmpty(defaultPrinter);
        }
        catch (Exception ex)
        {
            // lpstat may be unavailable in minimal containers or restricted environments; fall through to config parsers.
            Debug.WriteLine($"lpstat printer query failed: {ex.Message}");
            return false;
        }
    }

    private static bool TryRunLpstat(string lpstatBin, string argument, int timeoutMs, bool requireZeroExit, out string output)
    {
        output = string.Empty;
        var psi = new ProcessStartInfo(lpstatBin)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        psi.Environment["LC_ALL"] = "C";
        psi.ArgumentList.Add(argument);

        using Process? proc = Process.Start(psi);
        if (proc is null)
        {
            return false;
        }

        output = proc.StandardOutput.ReadToEnd();
        proc.WaitForExit(timeoutMs);
        return !requireZeroExit || (proc.HasExited && proc.ExitCode == 0);
    }

    private static string[] ParseLpstatPrinters(string output)
    {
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

        return discovered.ToArray();
    }

    private static string? ParseLpstatDefault(string defOut)
    {
        int colonIdx = defOut.IndexOf(':');
        if (colonIdx < 0)
        {
            return null;
        }

        string candidate = defOut[(colonIdx + 1)..].Trim();
        return !string.IsNullOrEmpty(candidate) && !candidate.Contains(' ') ? candidate : null;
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
        catch (Exception ex)
        {
            // lp binary may be missing or spooler unreachable; report failure cleanly to caller.
            Debug.WriteLine($"lp print submission failed: {ex.Message}");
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
            if (TryParseCupsPrintersConfFile(confPaths[i], printers, out defaultPrinter))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryParseCupsPrintersConfFile(string confPath, List<string> printers, out string? defaultPrinter)
    {
        defaultPrinter = null;
        try
        {
            if (!File.Exists(confPath))
            {
                return false;
            }

            foreach (string rawLine in File.ReadLines(confPath))
            {
                ReadOnlySpan<char> line = rawLine.AsSpan().Trim();
                if (TryExtractConfTagName(line, "<DefaultPrinter ", out string defaultName))
                {
                    defaultPrinter = defaultName;
                    printers.Add(defaultName);
                }
                else if (TryExtractConfTagName(line, "<Printer ", out string printerName))
                {
                    printers.Add(printerName);
                }
            }

            return printers.Count > 0;
        }
        catch (Exception ex)
        {
            // /etc/cups/printers.conf is often 0600 root:lp; continue to next fallback.
            Debug.WriteLine($"Unable to read CUPS printers.conf at '{confPath}': {ex.Message}");
            return false;
        }
    }

    private static bool TryExtractConfTagName(ReadOnlySpan<char> line, string prefix, out string name)
    {
        name = string.Empty;
        if (!line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || !line.EndsWith(">"))
        {
            return false;
        }

        string candidate = line.Slice(prefix.Length, line.Length - prefix.Length - 1).Trim().ToString();
        if (string.IsNullOrEmpty(candidate))
        {
            return false;
        }

        name = candidate;
        return true;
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
            if (TryParsePrintcapFile(printcapPaths[i], printers))
            {
                return;
            }
        }
    }

    private static bool TryParsePrintcapFile(string printcapPath, List<string> printers)
    {
        try
        {
            if (!File.Exists(printcapPath))
            {
                return false;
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

            return printers.Count > 0;
        }
        catch (Exception ex)
        {
            // Printcap file may be absent or unreadable in restricted environments; continue fallback search.
            Debug.WriteLine($"Unable to read printcap at '{printcapPath}': {ex.Message}");
            return false;
        }
    }

    [DllImport(CupsV2Library, EntryPoint = "cupsGetDests", CallingConvention = CallingConvention.Cdecl)]
    private static extern int CupsGetDestsV2(out nint dests);

    [DllImport(CupsV2Library, EntryPoint = "cupsFreeDests", CallingConvention = CallingConvention.Cdecl)]
    private static extern void CupsFreeDestsV2(int numDests, nint dests);

    [DllImport(CupsV2Library, EntryPoint = "cupsPrintFile", CallingConvention = CallingConvention.Cdecl)]
    private static extern int CupsPrintFileV2(nint name, nint filename, nint title, int numOptions, nint options);

    [DllImport(CupsV2Library, EntryPoint = "cupsAddOption", CallingConvention = CallingConvention.Cdecl)]
    private static extern int CupsAddOptionV2(nint name, nint value, int numOptions, ref nint options);

    [DllImport(CupsV2Library, EntryPoint = "cupsFreeOptions", CallingConvention = CallingConvention.Cdecl)]
    private static extern void CupsFreeOptionsV2(int numOptions, nint options);

    [DllImport(CupsV3Library, EntryPoint = "cupsGetDests", CallingConvention = CallingConvention.Cdecl)]
    private static extern nuint CupsGetDestsV3(nint http, out nint dests);

    [DllImport(CupsV3Library, EntryPoint = "cupsFreeDests", CallingConvention = CallingConvention.Cdecl)]
    private static extern void CupsFreeDestsV3(nuint numDests, nint dests);

    [DllImport(CupsV3Library, EntryPoint = "cupsGetNamedDest", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint CupsGetNamedDestV3(nint http, nint name, nint instance);

    [DllImport(CupsV3Library, EntryPoint = "cupsCopyDestInfo", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint CupsCopyDestInfoV3(nint http, nint dest, uint dinfoFlags);

    [DllImport(CupsV3Library, EntryPoint = "cupsFreeDestInfo", CallingConvention = CallingConvention.Cdecl)]
    private static extern void CupsFreeDestInfoV3(nint dinfo);

    [DllImport(CupsV3Library, EntryPoint = "cupsCreateDestJob", CallingConvention = CallingConvention.Cdecl)]
    private static extern int CupsCreateDestJobV3(
        nint http,
        nint dest,
        nint info,
        out int jobId,
        nint title,
        nuint numOptions,
        nint options);

    [DllImport(CupsV3Library, EntryPoint = "cupsStartDestDocument", CallingConvention = CallingConvention.Cdecl)]
    private static extern int CupsStartDestDocumentV3(
        nint http,
        nint dest,
        nint info,
        int jobId,
        nint docname,
        nint format,
        nuint numOptions,
        nint options,
        byte lastDocument);

    [DllImport(CupsV3Library, EntryPoint = "cupsWriteRequestData", CallingConvention = CallingConvention.Cdecl)]
    private static extern int CupsWriteRequestDataV3(nint http, byte[] buffer, nuint length);

    [DllImport(CupsV3Library, EntryPoint = "cupsFinishDestDocument", CallingConvention = CallingConvention.Cdecl)]
    private static extern int CupsFinishDestDocumentV3(nint http, nint dest, nint info);

    [DllImport(CupsV3Library, EntryPoint = "cupsAddIntegerOption", CallingConvention = CallingConvention.Cdecl)]
    private static extern nuint CupsAddIntegerOptionV3(nint name, nint value, nuint numOptions, ref nint options);

    [DllImport(CupsV3Library, EntryPoint = "cupsFreeOptions", CallingConvention = CallingConvention.Cdecl)]
    private static extern void CupsFreeOptionsV3(nuint numOptions, nint options);
#endif
}
