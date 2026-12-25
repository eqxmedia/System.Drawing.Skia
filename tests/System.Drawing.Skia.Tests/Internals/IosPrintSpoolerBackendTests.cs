using System.Drawing.Internals;
using System.Drawing.Printing;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class IosPrintSpoolerBackendTests
{
    [Fact]
    public void DesktopFallback_ReturnsEmptyPrintersAndNullSession()
    {
        var backend = new IosPrintSpoolerBackend();
        using var document = new PrintDocument();

        Assert.Empty(backend.GetInstalledPrinters());
        Assert.Equal(string.Empty, backend.GetDefaultPrinterName());
        Assert.Null(backend.TryCreatePrintSession(document, IosPrintSpoolerBackend.SystemQueueName));
        Assert.NotEmpty(IosPrintSpoolerBackend.SystemQueueName);
        Assert.NotEmpty(IosPrintSpoolerBackend.PrintHandlerDataKey);
        Assert.NotEmpty(IosPrintSpoolerBackend.PrintAnchorViewDataKey);
    }

    [Fact]
    public void TryCreatePrintSession_NullDocument_ThrowsArgumentNullException()
    {
        var backend = new IosPrintSpoolerBackend();

        Assert.Throws<ArgumentNullException>(() => backend.TryCreatePrintSession(null!, IosPrintSpoolerBackend.SystemQueueName));
    }
}
