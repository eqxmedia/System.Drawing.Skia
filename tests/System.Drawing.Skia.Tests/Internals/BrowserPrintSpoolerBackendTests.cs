using System.Drawing.Internals;
using System.Drawing.Printing;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class BrowserPrintSpoolerBackendTests
{
    [Fact]
    public void DesktopFallback_ReturnsEmptyPrintersAndNullSession()
    {
        var backend = new BrowserPrintSpoolerBackend();
        using var document = new PrintDocument();

        Assert.Empty(backend.GetInstalledPrinters());
        Assert.Equal(string.Empty, backend.GetDefaultPrinterName());
        Assert.Null(backend.TryCreatePrintSession(document, BrowserPrintSpoolerBackend.SystemQueueName));
        Assert.NotEmpty(BrowserPrintSpoolerBackend.SystemQueueName);
        Assert.NotEmpty(BrowserPrintSpoolerBackend.PrintHandlerDataKey);
    }

    [Fact]
    public void TryCreatePrintSession_NullDocument_ThrowsArgumentNullException()
    {
        var backend = new BrowserPrintSpoolerBackend();

        Assert.Throws<ArgumentNullException>(() => backend.TryCreatePrintSession(null!, BrowserPrintSpoolerBackend.SystemQueueName));
    }
}
