using System.Drawing.Internals;
using System.Drawing.Printing;
using System.Runtime.InteropServices;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class DevModeInteropTests
{
    [DllImport("kernel32.dll")]
    private static extern nint GlobalFree(nint hMem);

    private static void FreeHandle(nint handle)
    {
        if (handle == 0)
        {
            return;
        }

        if (OperatingSystem.IsWindows())
        {
            GlobalFree(handle);
        }
        else
        {
            Marshal.FreeHGlobal(handle);
        }
    }

    [Theory]
    [InlineData(Duplex.Simplex, Duplex.Simplex)]
    [InlineData(Duplex.Vertical, Duplex.Vertical)]
    [InlineData(Duplex.Horizontal, Duplex.Horizontal)]
    [InlineData(Duplex.Default, Duplex.Simplex)]
    public void CreateAndApplyHdevmode_RoundTripsPrinterSettings(Duplex inputDuplex, Duplex expectedDuplex)
    {
        var source = new PrinterSettings
        {
            PrinterName = "UnitTestPrinter_1234567890123456789012345",
            Copies = 5,
            Collate = true,
            Duplex = inputDuplex,
        };
        var page = new PageSettings(source)
        {
            Landscape = true,
            Color = false,
            PaperSize = new PaperSize(PaperKind.Legal, "Legal", 850, 1400),
            PaperSource = new PaperSource(PaperSourceKind.TractorFeed, "Tractor"),
            PrinterResolution = new PrinterResolution(PrinterResolutionKind.Custom, 450, 450),
        };

        nint hdevmode = DevModeInterop.CreateHdevmode(source, page);
        try
        {
            Assert.NotEqual(0, hdevmode);

            var target = new PrinterSettings();
            DevModeInterop.ApplyHdevmodeToPrinterSettings(hdevmode, target);

            // Truncated to 31 chars (CchDeviceName - 1)
            Assert.Equal(31, target.PrinterName.Length);
            Assert.Equal(5, target.Copies);
            Assert.True(target.Collate);
            Assert.Equal(expectedDuplex, target.Duplex);
            Assert.True(target.DefaultPageSettings.Landscape);
            Assert.False(target.DefaultPageSettings.Color);
            Assert.Equal(PaperKind.Legal, target.DefaultPageSettings.PaperSize.Kind);
            Assert.Equal("Legal", target.DefaultPageSettings.PaperSize.PaperName);
            Assert.Equal(PaperSourceKind.TractorFeed, target.DefaultPageSettings.PaperSource.Kind);
            Assert.Equal(PrinterResolutionKind.Custom, target.DefaultPageSettings.PrinterResolution.Kind);
            Assert.Equal(450, target.DefaultPageSettings.PrinterResolution.X);
            Assert.Equal(450, target.DefaultPageSettings.PrinterResolution.Y);
        }
        finally
        {
            FreeHandle(hdevmode);
        }
    }

    [Theory]
    [InlineData(PrinterResolutionKind.High, 600)]
    [InlineData(PrinterResolutionKind.Medium, 300)]
    [InlineData(PrinterResolutionKind.Low, 150)]
    [InlineData(PrinterResolutionKind.Draft, 72)]
    public void CopyPageSettingsToHdevmode_StandardResolutions_RoundTrip(PrinterResolutionKind kind, int expectedDpi)
    {
        var printer = new PrinterSettings { PrinterName = "ResPrinter" };
        var initialPage = new PageSettings(printer);
        nint hdevmode = DevModeInterop.CreateHdevmode(printer, initialPage);
        try
        {
            var updatedPage = new PageSettings(printer)
            {
                Landscape = false,
                Color = true,
                PaperSize = new PaperSize(PaperKind.A4, "A4", 827, 1169),
                PrinterResolution = new PrinterResolution(kind, 0, 0),
            };
            DevModeInterop.CopyPageSettingsToHdevmode(updatedPage, hdevmode);

            var targetPage = new PageSettings(printer);
            DevModeInterop.ApplyHdevmodeToPageSettings(hdevmode, targetPage);

            Assert.False(targetPage.Landscape);
            Assert.True(targetPage.Color);
            Assert.Equal(kind, targetPage.PrinterResolution.Kind);
            Assert.Equal(expectedDpi, targetPage.PrinterResolution.X);
            Assert.Equal(expectedDpi, targetPage.PrinterResolution.Y);
        }
        finally
        {
            FreeHandle(hdevmode);
        }
    }

    [Fact]
    public void CreateAndApplyHdevnames_HandlesPortPromptFileAndExplicitFileName()
    {
        // Case 1: PrintToFile = false -> PORTPROMPT:
        var p1 = new PrinterSettings { PrinterName = "PrinterOne", PrintToFile = false };
        nint h1 = DevModeInterop.CreateHdevnames(p1);
        try
        {
            var t1 = new PrinterSettings();
            DevModeInterop.ApplyHdevnamesToPrinterSettings(h1, t1);
            Assert.Equal("PrinterOne", t1.PrinterName);
            Assert.False(t1.PrintToFile);
            Assert.Equal(string.Empty, t1.PrintFileName);
        }
        finally
        {
            FreeHandle(h1);
        }

        // Case 2: PrintToFile = true, empty PrintFileName -> FILE:
        var p2 = new PrinterSettings { PrinterName = "PrinterTwo", PrintToFile = true, PrintFileName = string.Empty };
        nint h2 = DevModeInterop.CreateHdevnames(p2);
        try
        {
            var t2 = new PrinterSettings();
            DevModeInterop.ApplyHdevnamesToPrinterSettings(h2, t2);
            Assert.Equal("PrinterTwo", t2.PrinterName);
            Assert.True(t2.PrintToFile);
        }
        finally
        {
            FreeHandle(h2);
        }

        // Case 3: PrintToFile = true, explicit PrintFileName
        var p3 = new PrinterSettings { PrinterName = "PrinterThree", PrintToFile = true, PrintFileName = "report.pdf" };
        nint h3 = DevModeInterop.CreateHdevnames(p3);
        try
        {
            var t3 = new PrinterSettings();
            DevModeInterop.ApplyHdevnamesToPrinterSettings(h3, t3);
            Assert.Equal("PrinterThree", t3.PrinterName);
            Assert.Equal("report.pdf", t3.PrintFileName);
        }
        finally
        {
            FreeHandle(h3);
        }
    }

    [Fact]
    public void NullAndZeroHandleArguments_ThrowArgumentNullException()
    {
        var printer = new PrinterSettings();
        var page = new PageSettings(printer);

        Assert.Throws<ArgumentNullException>(() => DevModeInterop.CreateHdevmode(null!, page));
        Assert.Throws<ArgumentNullException>(() => DevModeInterop.CreateHdevmode(printer, null!));
        Assert.Throws<ArgumentNullException>(() => DevModeInterop.CopyPageSettingsToHdevmode(null!, 1));
        Assert.Throws<ArgumentNullException>(() => DevModeInterop.CopyPageSettingsToHdevmode(page, 0));
        Assert.Throws<ArgumentNullException>(() => DevModeInterop.ApplyHdevmodeToPrinterSettings(0, printer));
        Assert.Throws<ArgumentNullException>(() => DevModeInterop.ApplyHdevmodeToPrinterSettings(1, null!));
        Assert.Throws<ArgumentNullException>(() => DevModeInterop.ApplyHdevmodeToPageSettings(0, page));
        Assert.Throws<ArgumentNullException>(() => DevModeInterop.ApplyHdevmodeToPageSettings(1, null!));
        Assert.Throws<ArgumentNullException>(() => DevModeInterop.CreateHdevnames(null!));
        Assert.Throws<ArgumentNullException>(() => DevModeInterop.ApplyHdevnamesToPrinterSettings(0, printer));
        Assert.Throws<ArgumentNullException>(() => DevModeInterop.ApplyHdevnamesToPrinterSettings(1, null!));
    }
}
