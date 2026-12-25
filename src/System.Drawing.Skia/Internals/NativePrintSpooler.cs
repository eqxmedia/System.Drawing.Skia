using System.Drawing.Printing;

namespace System.Drawing.Internals;

internal sealed class NativePrintSpooler
{
    private const long DefaultCacheTtlMs = 2_000;

    private readonly IPrintSpoolerBackend _backend;
    private readonly long _cacheTtlMs;
#if NET9_0_OR_GREATER
    private readonly Lock _cacheLock = new();
#else
    private readonly object _cacheLock = new();
#endif
    private string[]? _cachedPrinters;
    private string? _cachedDefaultPrinter;
    private long _printersCacheTimestamp;
    private long _defaultCacheTimestamp;

    public NativePrintSpooler(IPrintSpoolerBackend backend, long cacheTtlMs = DefaultCacheTtlMs)
    {
        ArgumentNullException.ThrowIfNull(backend);
        _backend = backend;
        _cacheTtlMs = Math.Max(0, cacheTtlMs);
    }

    public static NativePrintSpooler Current { get; } = CreatePlatformDefault();

    public string[] GetInstalledPrinters()
    {
        long now = Environment.TickCount64;
        lock (_cacheLock)
        {
            if (_cachedPrinters is not null && (now - _printersCacheTimestamp) < _cacheTtlMs)
            {
                return _cachedPrinters;
            }
        }

        string[] discovered = _backend.GetInstalledPrinters();
        lock (_cacheLock)
        {
            _cachedPrinters = discovered;
            _printersCacheTimestamp = now;
        }

        return discovered;
    }

    public string GetDefaultPrinterName()
    {
        long now = Environment.TickCount64;
        lock (_cacheLock)
        {
            if (_cachedDefaultPrinter is not null && (now - _defaultCacheTimestamp) < _cacheTtlMs)
            {
                return _cachedDefaultPrinter;
            }
        }

        string resolved = _backend.GetDefaultPrinterName();
        if (string.IsNullOrEmpty(resolved))
        {
            string[] installed = GetInstalledPrinters();
            resolved = installed.Length > 0 ? installed[0] : string.Empty;
        }

        lock (_cacheLock)
        {
            _cachedDefaultPrinter = resolved;
            _defaultCacheTimestamp = now;
        }

        return resolved;
    }

    public bool IsPrinterValid(string? printerName)
    {
        if (string.IsNullOrWhiteSpace(printerName))
        {
            return false;
        }

        string[] installed = GetInstalledPrinters();
        for (int i = 0; i < installed.Length; i++)
        {
            if (string.Equals(installed[i], printerName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public IPrintBackendSession? TryCreatePrintSession(PrintDocument document, string printerName)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (string.IsNullOrWhiteSpace(printerName) || !IsPrinterValid(printerName))
        {
            return null;
        }

        return _backend.TryCreatePrintSession(document, printerName);
    }

    private static NativePrintSpooler CreatePlatformDefault()
    {
        IPrintSpoolerBackend backend;
        if (OperatingSystem.IsWindows())
        {
            backend = new WindowsPrintSpoolerBackend();
        }
        else if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS() || OperatingSystem.IsFreeBSD())
        {
            backend = new CupsPrintSpoolerBackend();
        }
#if ANDROID
        else if (OperatingSystem.IsAndroid())
        {
            backend = new AndroidPrintSpoolerBackend();
        }
#elif IOS || MACCATALYST || TVOS
        else if (OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst() || OperatingSystem.IsTvOS())
        {
            backend = new IosPrintSpoolerBackend();
        }
#elif BROWSER
        else if (OperatingSystem.IsBrowser())
        {
            backend = new BrowserPrintSpoolerBackend();
        }
#endif
        else
        {
            backend = NullPrintSpoolerBackend.Instance;
        }

        return new NativePrintSpooler(backend);
    }
}
