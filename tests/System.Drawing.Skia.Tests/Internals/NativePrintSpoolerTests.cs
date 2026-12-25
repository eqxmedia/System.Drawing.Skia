using System.Drawing.Internals;
using System.Drawing.Printing;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class NativePrintSpoolerTests
{
    private sealed class DummySession : IPrintBackendSession
    {
        public Graphics BeginPage(PrintDocument document, PrintPageEventArgs e)
            => throw new NotSupportedException();

        public void EndPage(PrintPageEventArgs e)
        {
        }

        public void CompleteJob(bool cancelled)
        {
        }

        public void Dispose()
        {
        }
    }

    private sealed class CountingBackend : IPrintSpoolerBackend
    {
        private readonly string[] _printers;
        private readonly string _defaultPrinter;

        public CountingBackend(string[] printers, string defaultPrinter)
        {
            _printers = printers;
            _defaultPrinter = defaultPrinter;
        }

        public int InstalledCalls { get; private set; }
        public int DefaultCalls { get; private set; }
        public int CreateSessionCalls { get; private set; }

        public string[] GetInstalledPrinters()
        {
            InstalledCalls++;
            return _printers;
        }

        public string GetDefaultPrinterName()
        {
            DefaultCalls++;
            return _defaultPrinter;
        }

        public IPrintBackendSession? TryCreatePrintSession(PrintDocument document, string printerName)
        {
            CreateSessionCalls++;
            return new DummySession();
        }
    }

    [Fact]
    public void Constructor_NullBackend_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new NativePrintSpooler(null!));
    }

    [Fact]
    public void CachingAndValidation_UseCacheWithinTtlAndValidateCaseInsensitively()
    {
        var backend = new CountingBackend(["PrinterAlpha", "PrinterBeta"], "PrinterBeta");
        var spooler = new NativePrintSpooler(backend, cacheTtlMs: 60_000);

        Assert.Equal(["PrinterAlpha", "PrinterBeta"], spooler.GetInstalledPrinters());
        Assert.Equal(["PrinterAlpha", "PrinterBeta"], spooler.GetInstalledPrinters());
        Assert.Equal(1, backend.InstalledCalls);

        Assert.Equal("PrinterBeta", spooler.GetDefaultPrinterName());
        Assert.Equal("PrinterBeta", spooler.GetDefaultPrinterName());
        Assert.Equal(1, backend.DefaultCalls);

        Assert.True(spooler.IsPrinterValid("printeralpha"));
        Assert.True(spooler.IsPrinterValid("PRINTERBETA"));
        Assert.False(spooler.IsPrinterValid("UnknownPrinter"));
        Assert.False(spooler.IsPrinterValid("   "));
        Assert.False(spooler.IsPrinterValid(null));
    }

    [Fact]
    public void GetDefaultPrinterName_EmptyBackendDefault_FallsBackToFirstInstalledPrinter()
    {
        var backend = new CountingBackend(["FallbackPrinter", "SecondPrinter"], string.Empty);
        var spooler = new NativePrintSpooler(backend, cacheTtlMs: 0);

        Assert.Equal("FallbackPrinter", spooler.GetDefaultPrinterName());
        Assert.Equal("FallbackPrinter", spooler.GetDefaultPrinterName());
        Assert.Equal(2, backend.DefaultCalls);
    }

    [Fact]
    public void TryCreatePrintSession_ValidInvalidAndNullDocument_BehavesAsExpected()
    {
        var backend = new CountingBackend(["VirtualPrinter"], "VirtualPrinter");
        var spooler = new NativePrintSpooler(backend);
        using var doc = new PrintDocument();

        Assert.Throws<ArgumentNullException>(() => spooler.TryCreatePrintSession(null!, "VirtualPrinter"));
        Assert.Null(spooler.TryCreatePrintSession(doc, string.Empty));
        Assert.Null(spooler.TryCreatePrintSession(doc, "NonExistentPrinter"));

        using IPrintBackendSession? session = spooler.TryCreatePrintSession(doc, "virtualprinter");
        Assert.NotNull(session);
        Assert.Equal(1, backend.CreateSessionCalls);
    }

    [Fact]
    public void NullBackendAndPlatformCurrent_DoNotThrow()
    {
        var nullSpooler = new NativePrintSpooler(NullPrintSpoolerBackend.Instance);
        using var doc = new PrintDocument();

        Assert.Empty(nullSpooler.GetInstalledPrinters());
        Assert.Equal(string.Empty, nullSpooler.GetDefaultPrinterName());
        Assert.False(nullSpooler.IsPrinterValid("Any"));
        Assert.Null(nullSpooler.TryCreatePrintSession(doc, "Any"));

        Assert.NotNull(NativePrintSpooler.Current);
        Assert.NotNull(NativePrintSpooler.Current.GetInstalledPrinters());
    }
}
