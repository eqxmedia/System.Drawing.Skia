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

    [Fact]
    public void ParseLpstatPrinters_ExtractsUniqueQueueNamesAndIgnoresBlankLines()
    {
        const string output =
            "Office_Laser accepting requests since Mon 01 Jan 2026 10:00:00 AM UTC\n" +
            "\n" +
            "  LabelPrinter not accepting requests since Tue 02 Jan 2026\n" +
            "Office_Laser accepting requests since Mon 01 Jan 2026 10:00:00 AM UTC\n" +
            "SingleTokenQueue\n";

        string[] printers = CupsPrintSpoolerBackend.ParseLpstatPrinters(output);

        Assert.Equal(["Office_Laser", "LabelPrinter", "SingleTokenQueue"], printers);
        Assert.Empty(CupsPrintSpoolerBackend.ParseLpstatPrinters(string.Empty));
    }

    [Theory]
    [InlineData("system default destination: Office_Laser\n", "Office_Laser")]
    [InlineData("no system default destination", null)]
    [InlineData("system default destination:   ", null)]
    [InlineData("system default destination: two words", null)]
    [InlineData("", null)]
    public void ParseLpstatDefault_ParsesExpectedDefaultQueue(string input, string? expected)
    {
        Assert.Equal(expected, CupsPrintSpoolerBackend.ParseLpstatDefault(input));
    }

    [Fact]
    public void TryExtractConfTagName_HandlesValidAndMalformedTags()
    {
        Assert.True(CupsPrintSpoolerBackend.TryExtractConfTagName("<DefaultPrinter MainLaser>", "<DefaultPrinter ", out string defaultName));
        Assert.Equal("MainLaser", defaultName);

        Assert.True(CupsPrintSpoolerBackend.TryExtractConfTagName("<printer Secondary>", "<Printer ", out string printerName));
        Assert.Equal("Secondary", printerName);

        Assert.False(CupsPrintSpoolerBackend.TryExtractConfTagName("<Printer >", "<Printer ", out _));
        Assert.False(CupsPrintSpoolerBackend.TryExtractConfTagName("<Printer MissingClose", "<Printer ", out _));
        Assert.False(CupsPrintSpoolerBackend.TryExtractConfTagName("OtherLine", "<Printer ", out _));
    }

    [Fact]
    public void TryParseCupsPrintersConfFile_ParsesDefaultAndRegularPrinters()
    {
        string tempConf = Path.Combine(Path.GetTempPath(), $"sdskia_printers_{Guid.NewGuid():N}.conf");
        try
        {
            File.WriteAllText(
                tempConf,
                "# CUPS printers.conf\n" +
                "<DefaultPrinter Main_Office>\n" +
                "  Info Main Office Laser\n" +
                "</DefaultPrinter>\n" +
                "<Printer Lab_Inkjet>\n" +
                "  Info Lab Printer\n" +
                "</Printer>\n");

            var printers = new List<string>();
            bool ok = CupsPrintSpoolerBackend.TryParseCupsPrintersConfFile(tempConf, printers, out string? defaultPrinter);

            Assert.True(ok);
            Assert.Equal("Main_Office", defaultPrinter);
            Assert.Equal(["Main_Office", "Lab_Inkjet"], printers);

            var missing = new List<string>();
            Assert.False(CupsPrintSpoolerBackend.TryParseCupsPrintersConfFile(tempConf + ".missing", missing, out string? missingDefault));
            Assert.Null(missingDefault);
            Assert.Empty(missing);
        }
        finally
        {
            if (File.Exists(tempConf))
            {
                File.Delete(tempConf);
            }
        }
    }

    [Fact]
    public void TryParsePrintcapFile_ParsesQueuesAndSkipsCommentsAndContinuations()
    {
        string tempPrintcap = Path.Combine(Path.GetTempPath(), $"sdskia_printcap_{Guid.NewGuid():N}");
        try
        {
            File.WriteAllText(
                tempPrintcap,
                "# Comment line\n" +
                "\n" +
                "lp0|Main Printer:rm=printserver:rp=lp0:\n" +
                "    :sd=/var/spool/lpd/lp0:\n" +
                "\t:mx#0:\n" +
                "receipt_printer:rm=localhost:\n" +
                "standalone_queue\n");

            var printers = new List<string>();
            bool ok = CupsPrintSpoolerBackend.TryParsePrintcapFile(tempPrintcap, printers);

            Assert.True(ok);
            Assert.Equal(["lp0", "receipt_printer", "standalone_queue"], printers);

            var missing = new List<string>();
            Assert.False(CupsPrintSpoolerBackend.TryParsePrintcapFile(tempPrintcap + ".missing", missing));
            Assert.Empty(missing);
        }
        finally
        {
            if (File.Exists(tempPrintcap))
            {
                File.Delete(tempPrintcap);
            }
        }
    }
}
