using System.Drawing;
using System.Drawing.Printing;
using System.Runtime.InteropServices;
using Xunit;

namespace System.Drawing.Skia.Tests.Printing;

public sealed class PageSettingsTests
{
    [DllImport("kernel32.dll")]
    private static extern nint GlobalFree(nint hMem);

    private static void FreeDevModeHandle(IntPtr handle)
    {
        if (handle == IntPtr.Zero)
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

    [Fact]
    public void DefaultConstructor_InitializesExpectedDefaults()
    {
        var page = new PageSettings();

        Assert.NotNull(page.PrinterSettings);
        Assert.True(page.Color);
        Assert.False(page.Landscape);
        Assert.Equal(0f, page.HardMarginX);
        Assert.Equal(0f, page.HardMarginY);
        Assert.Equal(new Rectangle(0, 0, 850, 1100), page.Bounds);
        Assert.Equal(new RectangleF(0f, 0f, 850f, 1100f), page.PrintableArea);
        Assert.Equal(new Margins(100, 100, 100, 100), page.Margins);
        Assert.Contains("PageSettings:", page.ToString());
    }

    [Fact]
    public void LandscapeAndCustomPaperSize_SwapsBoundsDimensions()
    {
        var page = new PageSettings(new PrinterSettings())
        {
            PaperSize = new PaperSize("Custom", 400, 600),
            Landscape = true,
            Color = false,
            Margins = new Margins(25, 25, 50, 50),
            PaperSource = new PaperSource(PaperSourceKind.Manual, "Manual"),
            PrinterResolution = new PrinterResolution(PrinterResolutionKind.Custom, 240, 240),
        };

        Assert.Equal(new Rectangle(0, 0, 600, 400), page.Bounds);
        Assert.Equal(new RectangleF(0f, 0f, 600f, 400f), page.PrintableArea);
        Assert.False(page.Color);
    }

    [Fact]
    public void NullPropertyAssignments_HandleDefaultsOrThrow()
    {
        var page = new PageSettings(null!);
        Assert.NotNull(page.PrinterSettings);

        page.Margins = null!;
        Assert.Equal(new Margins(100, 100, 100, 100), page.Margins);

        page.PrinterSettings = null!;
        Assert.NotNull(page.PrinterSettings);

        Assert.Throws<ArgumentNullException>(() => page.PaperSize = null!);
        Assert.Throws<ArgumentNullException>(() => page.PaperSource = null!);
        Assert.Throws<ArgumentNullException>(() => page.PrinterResolution = null!);
    }

    [Fact]
    public void Clone_ClonesMarginsIndependently()
    {
        var original = new PageSettings
        {
            Landscape = true,
            Color = false,
            Margins = new Margins(10, 20, 30, 40),
        };

        var clone = Assert.IsType<PageSettings>(original.Clone());
        Assert.NotSame(original, clone);
        Assert.NotSame(original.Margins, clone.Margins);
        Assert.Equal(original.Landscape, clone.Landscape);
        Assert.Equal(original.Color, clone.Color);
        Assert.Equal(original.Margins, clone.Margins);

        clone.Margins.Left = 99;
        Assert.Equal(10, original.Margins.Left);
    }

    [Fact]
    public void CopyToHdevmodeAndSetHdevmode_RoundTripsPageSettings()
    {
        var printer = new PrinterSettings { PrinterName = "VirtualTestPrinter" };
        IntPtr hdevmode = printer.GetHdevmode();
        try
        {
            var source = new PageSettings(printer)
            {
                Landscape = true,
                Color = false,
                PaperSize = new PaperSize(PaperKind.A4, "A4", 827, 1169),
                PaperSource = new PaperSource(PaperSourceKind.Lower, "Lower"),
                PrinterResolution = new PrinterResolution(PrinterResolutionKind.Custom, 300, 300),
            };
            source.CopyToHdevmode(hdevmode);

            var target = new PageSettings(printer);
            target.SetHdevmode(hdevmode);

            Assert.True(target.Landscape);
            Assert.False(target.Color);
            Assert.Equal(PaperKind.A4, target.PaperSize.Kind);
            Assert.Equal("A4", target.PaperSize.PaperName);
            Assert.Equal(PaperSourceKind.Lower, target.PaperSource.Kind);
            Assert.Equal(300, target.PrinterResolution.X);
            Assert.Equal(300, target.PrinterResolution.Y);
        }
        finally
        {
            FreeDevModeHandle(hdevmode);
        }
    }
}
