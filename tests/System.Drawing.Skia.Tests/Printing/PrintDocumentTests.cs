using System.Drawing;
using System.Drawing.Printing;
using Xunit;

namespace System.Drawing.Skia.Tests.Printing;

public sealed class PrintDocumentTests
{
    [Fact]
    public void DefaultsAndProperties_InitializeAndCoerceNulls()
    {
        using var doc = new PrintDocument();

        Assert.Equal("document", doc.DocumentName);
        Assert.False(doc.OriginAtMargins);
        Assert.IsType<StandardPrintController>(doc.PrintController);
        Assert.NotNull(doc.PrinterSettings);
        Assert.NotNull(doc.DefaultPageSettings);
        Assert.Equal("[PrintDocument document]", doc.ToString());

        doc.DocumentName = "Invoice #42";
        Assert.Equal("[PrintDocument Invoice #42]", doc.ToString());

        doc.DocumentName = null!;
        Assert.Equal(string.Empty, doc.DocumentName);

        doc.DefaultPageSettings = null!;
        Assert.NotNull(doc.DefaultPageSettings);

        doc.PrinterSettings = null!;
        Assert.NotNull(doc.PrinterSettings);
        Assert.Same(doc.PrinterSettings, doc.DefaultPageSettings.PrinterSettings);
    }

    [Fact]
    public void Print_MultiPageWithPreviewController_RaisesLifecycleEventsInOrder()
    {
        using var doc = new PrintDocument();
        var preview = new PreviewPrintController();
        doc.PrintController = preview;
        doc.OriginAtMargins = true;

        var events = new List<string>();
        int page = 0;

        doc.BeginPrint += (_, e) =>
        {
            Assert.Equal(PrintAction.PrintToPreview, e.PrintAction);
            events.Add("BeginPrint");
        };
        doc.QueryPageSettings += (_, e) =>
        {
            events.Add($"QueryPageSettings:{page + 1}");
            e.PageSettings.Landscape = page == 1;
        };
        doc.PrintPage += (_, e) =>
        {
            page++;
            events.Add($"PrintPage:{page}");
            Assert.NotNull(e.Graphics);
            e.Graphics!.FillRectangle(Brushes.SteelBlue, 10, 10, 50, 50);
            e.HasMorePages = page < 2;
        };
        doc.EndPrint += (_, e) =>
        {
            Assert.Equal(PrintAction.PrintToPreview, e.PrintAction);
            events.Add("EndPrint");
        };

        doc.Print();

        Assert.Equal(
            ["BeginPrint", "QueryPageSettings:1", "PrintPage:1", "QueryPageSettings:2", "PrintPage:2", "EndPrint"],
            events);

        PreviewPageInfo[] pages = preview.GetPreviewPageInfo();
        Assert.Equal(2, pages.Length);
        Assert.Equal(new Size(850, 1100), pages[0].PhysicalSize);
        Assert.Equal(new Size(1100, 850), pages[1].PhysicalSize);
        foreach (PreviewPageInfo info in pages)
        {
            info.Image.Dispose();
        }
    }

    [Fact]
    public void Print_CancelInBeginPrint_SkipsPagesAndCallsEndPrint()
    {
        using var doc = new PrintDocument();
        doc.PrintController = new PreviewPrintController();
        bool printPageCalled = false;
        bool endPrintCalled = false;

        doc.BeginPrint += (_, e) => e.Cancel = true;
        doc.PrintPage += (_, _) => printPageCalled = true;
        doc.EndPrint += (_, _) => endPrintCalled = true;

        doc.Print();

        Assert.False(printPageCalled);
        Assert.True(endPrintCalled);
    }

    [Fact]
    public void Print_CancelInQueryPageSettings_StopsBeforeRendering()
    {
        using var doc = new PrintDocument();
        var preview = new PreviewPrintController();
        doc.PrintController = preview;
        bool printPageCalled = false;

        doc.QueryPageSettings += (_, e) => e.Cancel = true;
        doc.PrintPage += (_, _) => printPageCalled = true;

        doc.Print();

        Assert.False(printPageCalled);
        Assert.Empty(preview.GetPreviewPageInfo());
    }

    [Fact]
    public void Print_CancelInPrintPage_StopsSubsequentPages()
    {
        using var doc = new PrintDocument();
        var preview = new PreviewPrintController();
        doc.PrintController = preview;
        int pagesRendered = 0;

        doc.PrintPage += (_, e) =>
        {
            pagesRendered++;
            e.HasMorePages = true;
            e.Cancel = true;
        };

        doc.Print();

        Assert.Equal(1, pagesRendered);
        PreviewPageInfo[] pages = preview.GetPreviewPageInfo();
        Assert.Single(pages);
        pages[0].Image.Dispose();
    }
}
