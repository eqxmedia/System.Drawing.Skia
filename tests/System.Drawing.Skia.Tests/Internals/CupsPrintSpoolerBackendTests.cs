using System.Drawing.Internals;
using System.Drawing.Printing;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class CupsPrintSpoolerBackendTests
{
    [Fact]
    public void GetInstalledPrinters_ReturnsNonNullArray()
    {
        var backend = new CupsPrintSpoolerBackend();

        string[] printers = backend.GetInstalledPrinters();

        Assert.NotNull(printers);
        if (OperatingSystem.IsWindows())
        {
            Assert.Empty(printers);
        }
    }

    [Fact]
    public void GetDefaultPrinterName_ReturnsNonNullString()
    {
        var backend = new CupsPrintSpoolerBackend();

        string defaultPrinter = backend.GetDefaultPrinterName();

        Assert.NotNull(defaultPrinter);
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(string.Empty, defaultPrinter);
        }
    }

    [Fact]
    public void GetDefaultPrinterName_OnUnixWithLpdestFallback_ReturnsNonNullString()
    {
        var backend = new CupsPrintSpoolerBackend();
        string? originalLpdest = Environment.GetEnvironmentVariable("LPDEST");
        try
        {
            Environment.SetEnvironmentVariable("LPDEST", "TestFallbackPrinter");

            string defaultPrinter = backend.GetDefaultPrinterName();

            Assert.NotNull(defaultPrinter);
            if (OperatingSystem.IsWindows())
            {
                Assert.Equal(string.Empty, defaultPrinter);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("LPDEST", originalLpdest);
        }
    }

    [Fact]
    public void TryCreatePrintSession_NullDocument_ThrowsArgumentNullException()
    {
        var backend = new CupsPrintSpoolerBackend();

        Assert.Throws<ArgumentNullException>(() => backend.TryCreatePrintSession(null!, "TestPrinter"));
    }

    [Fact]
    public void TryCreatePrintSession_EmptyOrWhitespacePrinterName_ReturnsNull()
    {
        var backend = new CupsPrintSpoolerBackend();
        using var document = new PrintDocument();

        Assert.Null(backend.TryCreatePrintSession(document, string.Empty));
        Assert.Null(backend.TryCreatePrintSession(document, "   "));
    }

    [Fact]
    public void TryCreatePrintSession_ValidPrinterName_MatchesPlatformSupport()
    {
        var backend = new CupsPrintSpoolerBackend();
        using var document = new PrintDocument();

        using IPrintBackendSession? session = backend.TryCreatePrintSession(document, "TestQueue");

        if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS() || OperatingSystem.IsFreeBSD())
        {
            Assert.NotNull(session);
            session.CompleteJob(cancelled: true);
        }
        else
        {
            Assert.Null(session);
        }
    }

    [Fact]
    public void SubmitPdfJob_NonExistentPrinter_ReturnsFalseWithoutPrinting()
    {
        string tempPdf = Path.Combine(Path.GetTempPath(), $"sdskia_cups_test_{Guid.NewGuid():N}.pdf");
        try
        {
            File.WriteAllBytes(tempPdf, [0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x34]);

            bool submitted = CupsPrintSpoolerBackend.SubmitPdfJob("__sdskia_nonexistent_queue_0000__", tempPdf, "UnitTestDoc", copies: 2);

            Assert.False(submitted);
        }
        finally
        {
            if (File.Exists(tempPdf))
            {
                File.Delete(tempPdf);
            }
        }
    }
}
