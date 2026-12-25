using System.Drawing.Internals;
using System.Drawing.Printing;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class AndroidPrintSpoolerBackendTests
{
    [Fact]
    public void DesktopFallback_ReturnsEmptyPrintersAndNullSession()
    {
        var backend = new AndroidPrintSpoolerBackend();
        using var document = new PrintDocument();

        Assert.Empty(backend.GetInstalledPrinters());
        Assert.Equal(string.Empty, backend.GetDefaultPrinterName());
        Assert.Null(backend.TryCreatePrintSession(document, AndroidPrintSpoolerBackend.SystemQueueName));
        Assert.NotEmpty(AndroidPrintSpoolerBackend.SystemQueueName);
        Assert.NotEmpty(AndroidPrintSpoolerBackend.PrintActivityDataKey);
        Assert.NotEmpty(AndroidPrintSpoolerBackend.PrintHandlerDataKey);
    }

    [Fact]
    public void TryCreatePrintSession_NullDocument_ThrowsArgumentNullException()
    {
        var backend = new AndroidPrintSpoolerBackend();

        Assert.Throws<ArgumentNullException>(() => backend.TryCreatePrintSession(null!, AndroidPrintSpoolerBackend.SystemQueueName));
    }
}
