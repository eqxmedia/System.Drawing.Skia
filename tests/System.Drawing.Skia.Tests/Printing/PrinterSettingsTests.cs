using System.Collections;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using System.Runtime.InteropServices;
using Xunit;

namespace System.Drawing.Skia.Tests.Printing;

public sealed class PrinterSettingsTests
{
    [DllImport("kernel32.dll")]
    private static extern nint GlobalFree(nint hMem);

    private static void FreeGlobalHandle(IntPtr handle)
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
    public void DefaultsAndProperties_BehaveAsExpected()
    {
        var settings = new PrinterSettings();

        Assert.False(settings.CanDuplex);
        Assert.False(settings.IsPlotter);
        Assert.True(settings.SupportsColor);
        Assert.Equal(90, settings.LandscapeAngle);
        Assert.Equal(9999, settings.MaximumCopies);
        Assert.Equal(1, settings.Copies);
        Assert.Equal(Duplex.Default, settings.Duplex);
        Assert.Equal(PrintRange.AllPages, settings.PrintRange);
        Assert.True(settings.IsDefaultPrinter);
        Assert.NotNull(settings.DefaultPageSettings);
        Assert.NotNull(PrinterSettings.InstalledPrinters);

        settings.Copies = 3;
        settings.Collate = true;
        settings.Duplex = Duplex.Vertical;
        settings.FromPage = 2;
        settings.ToPage = 5;
        settings.MinimumPage = 1;
        settings.MaximumPage = 10;
        settings.PrintToFile = true;
        settings.PrintFileName = "output.pdf";
        settings.PrinterName = "NonExistentVirtualPrinter_XYZ";

        Assert.Equal(3, settings.Copies);
        Assert.True(settings.Collate);
        Assert.Equal(Duplex.Vertical, settings.Duplex);
        Assert.Equal(2, settings.FromPage);
        Assert.Equal(5, settings.ToPage);
        Assert.Equal(1, settings.MinimumPage);
        Assert.Equal(10, settings.MaximumPage);
        Assert.False(settings.IsValid);
        Assert.False(settings.IsDefaultPrinter);
        Assert.Contains("NonExistentVirtualPrinter_XYZ", settings.ToString());
    }

    [Fact]
    public void NegativeNumericProperties_ThrowArgumentException()
    {
        var settings = new PrinterSettings();

        Assert.Throws<ArgumentException>(() => settings.Copies = -1);
        Assert.Throws<ArgumentException>(() => settings.FromPage = -1);
        Assert.Throws<ArgumentException>(() => settings.ToPage = -1);
        Assert.Throws<ArgumentException>(() => settings.MinimumPage = -1);
        Assert.Throws<ArgumentException>(() => settings.MaximumPage = -1);
    }

    [Fact]
    public void IsDirectPrintingSupported_MatchesExpectedFormatsAndImage()
    {
        var settings = new PrinterSettings();

        Assert.True(settings.IsDirectPrintingSupported(ImageFormat.Jpeg));
        Assert.True(settings.IsDirectPrintingSupported(ImageFormat.Png));
        Assert.False(settings.IsDirectPrintingSupported(ImageFormat.Bmp));
        Assert.False(settings.IsDirectPrintingSupported((ImageFormat)null!));

        using var bmp = new Bitmap(8, 8);
        Assert.True(settings.IsDirectPrintingSupported(bmp));
        Assert.Throws<ArgumentNullException>(() => settings.IsDirectPrintingSupported((Image)null!));
    }

    [Fact]
    public void CloneAndCreateMeasurementGraphics_WorkCorrectly()
    {
        var settings = new PrinterSettings
        {
            PrinterName = "CloneTestPrinter",
            Copies = 4,
            Collate = true,
        };

        var clone = Assert.IsType<PrinterSettings>(settings.Clone());
        Assert.NotSame(settings, clone);
        Assert.NotSame(settings.DefaultPageSettings, clone.DefaultPageSettings);
        Assert.Same(clone, clone.DefaultPageSettings.PrinterSettings);
        Assert.Equal(4, clone.Copies);

        using Graphics g1 = settings.CreateMeasurementGraphics();
        using Graphics g2 = settings.CreateMeasurementGraphics(honorOriginAtMargins: true);
        using Graphics g3 = settings.CreateMeasurementGraphics(settings.DefaultPageSettings);
        using Graphics g4 = settings.CreateMeasurementGraphics(settings.DefaultPageSettings, honorOriginAtMargins: true);

        Assert.True(g1.DpiX > 0f);
        Assert.True(g2.DpiY > 0f);
        Assert.True(g3.DpiX > 0f);
        Assert.True(g4.DpiY > 0f);
        Assert.Throws<ArgumentNullException>(() => settings.CreateMeasurementGraphics(null!));
    }

    [Fact]
    public void HdevmodeAndHdevnames_RoundTripSettings()
    {
        var source = new PrinterSettings
        {
            PrinterName = "RoundTripPrinter",
            Copies = 2,
            Collate = true,
            Duplex = Duplex.Horizontal,
            PrintToFile = true,
            PrintFileName = "test_out.pdf",
        };
        source.DefaultPageSettings.Landscape = true;

        IntPtr hdevmode = source.GetHdevmode();
        IntPtr hdevmodeWithPage = source.GetHdevmode(source.DefaultPageSettings);
        IntPtr hdevnames = source.GetHdevnames();
        try
        {
            Assert.NotEqual(IntPtr.Zero, hdevmode);
            Assert.NotEqual(IntPtr.Zero, hdevmodeWithPage);
            Assert.NotEqual(IntPtr.Zero, hdevnames);

            var target = new PrinterSettings();
            target.SetHdevmode(hdevmode);
            Assert.Equal("RoundTripPrinter", target.PrinterName);
            Assert.Equal(2, target.Copies);
            Assert.True(target.Collate);
            Assert.Equal(Duplex.Horizontal, target.Duplex);
            Assert.True(target.DefaultPageSettings.Landscape);

            var targetNames = new PrinterSettings();
            targetNames.SetHdevnames(hdevnames);
            Assert.Equal("RoundTripPrinter", targetNames.PrinterName);
            Assert.Equal("test_out.pdf", targetNames.PrintFileName);
        }
        finally
        {
            FreeGlobalHandle(hdevmode);
            FreeGlobalHandle(hdevmodeWithPage);
            FreeGlobalHandle(hdevnames);
        }

        Assert.Throws<ArgumentNullException>(() => source.GetHdevmode(null!));
    }

    [Fact]
    public void NestedCollections_SupportIndexingAddCopyToAndEnumeration()
    {
        var settings = new PrinterSettings();

        PrinterSettings.PaperSizeCollection paperSizes = settings.PaperSizes;
        Assert.Equal(3, paperSizes.Count);
        Assert.Equal("Letter", paperSizes[0].PaperName);
        int idx1 = paperSizes.Add(new PaperSize("Custom", 500, 700));
        Assert.Equal(3, idx1);
        var paperArray = new PaperSize[4];
        paperSizes.CopyTo(paperArray, 0);
        Assert.Equal("Custom", paperArray[3].PaperName);
        Assert.False(((ICollection)paperSizes).IsSynchronized);
        Assert.Same(paperSizes, ((ICollection)paperSizes).SyncRoot);
        ((ICollection)paperSizes).CopyTo(new PaperSize[4], 0);
        Assert.NotNull(paperSizes.GetEnumerator());

        PrinterSettings.PaperSourceCollection sources = settings.PaperSources;
        Assert.Single(sources);
        sources.Add(new PaperSource(PaperSourceKind.Manual, "Manual"));
        var sourceArray = new PaperSource[2];
        sources.CopyTo(sourceArray, 0);
        Assert.Equal("Manual", sourceArray[1].SourceName);
        Assert.False(((ICollection)sources).IsSynchronized);
        Assert.Same(sources, ((ICollection)sources).SyncRoot);
        ((ICollection)sources).CopyTo(new PaperSource[2], 0);
        Assert.NotNull(sources.GetEnumerator());

        PrinterSettings.PrinterResolutionCollection resolutions = settings.PrinterResolutions;
        Assert.Equal(4, resolutions.Count);
        resolutions.Add(new PrinterResolution(PrinterResolutionKind.Custom, 1200, 1200));
        var resArray = new PrinterResolution[5];
        resolutions.CopyTo(resArray, 0);
        Assert.Equal(1200, resArray[4].X);
        Assert.False(((ICollection)resolutions).IsSynchronized);
        Assert.Same(resolutions, ((ICollection)resolutions).SyncRoot);
        ((ICollection)resolutions).CopyTo(new PrinterResolution[5], 0);
        Assert.NotNull(resolutions.GetEnumerator());

        var strings = new PrinterSettings.StringCollection(["PrinterA"]);
        Assert.Single(strings);
        Assert.Equal("PrinterA", strings[0]);
        strings.Add("PrinterB");
        var strArray = new string[2];
        strings.CopyTo(strArray, 0);
        Assert.Equal("PrinterB", strArray[1]);
        Assert.False(((ICollection)strings).IsSynchronized);
        Assert.Same(strings, ((ICollection)strings).SyncRoot);
        ((ICollection)strings).CopyTo(new string[2], 0);
        Assert.Equal(["PrinterA", "PrinterB"], strings.ToArray());
        Assert.NotNull(((IEnumerable)strings).GetEnumerator());
    }
}
