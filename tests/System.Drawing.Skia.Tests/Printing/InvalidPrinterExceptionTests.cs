using System.Drawing.Printing;
using Xunit;

namespace System.Drawing.Skia.Tests.Printing;

public sealed class InvalidPrinterExceptionTests
{
    [Fact]
    public void Constructor_WithPrinterSettings_SetsDescriptiveMessage()
    {
        var settings = new PrinterSettings { PrinterName = "NonExistentTestPrinter" };
        var ex = new InvalidPrinterException(settings);

        Assert.NotNull(ex.Message);
        Assert.Contains("NonExistentTestPrinter", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Constructor_WithNullSettings_SetsFallbackMessage()
    {
        var ex = new InvalidPrinterException(null);

        Assert.False(string.IsNullOrWhiteSpace(ex.Message));
    }
}
