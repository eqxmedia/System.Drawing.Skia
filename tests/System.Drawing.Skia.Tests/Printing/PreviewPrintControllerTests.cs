using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using Xunit;

namespace System.Drawing.Skia.Tests.Printing;

public sealed class PreviewPrintControllerTests
{
    [Fact]
    public void IsPreview_IsTrue_AndUseAntiAliasConfiguresGraphics()
    {
        var controller = new PreviewPrintController
        {
            UseAntiAlias = true,
        };

        Assert.True(controller.IsPreview);
        Assert.True(controller.UseAntiAlias);

        using var doc = new PrintDocument
        {
            PrintController = controller,
        };
        SmoothingMode capturedMode = SmoothingMode.Default;

        doc.PrintPage += (_, e) =>
        {
            capturedMode = e.Graphics!.SmoothingMode;
            e.Graphics.DrawEllipse(Pens.Crimson, 20, 20, 100, 60);
            e.HasMorePages = false;
        };

        doc.Print();

        Assert.Equal(SmoothingMode.AntiAlias, capturedMode);
        PreviewPageInfo[] pages = controller.GetPreviewPageInfo();
        Assert.Single(pages);
        Assert.IsType<Metafile>(pages[0].Image);
        Assert.Equal(850, pages[0].PhysicalSize.Width);
        Assert.Equal(1100, pages[0].PhysicalSize.Height);
        pages[0].Image.Dispose();
    }

    [Fact]
    public void Print_SecondRun_ClearsPreviousPages()
    {
        var controller = new PreviewPrintController();
        using var doc = new PrintDocument
        {
            PrintController = controller,
        };

        int maxPages = 2;
        int current = 0;
        doc.PrintPage += (_, e) =>
        {
            current++;
            e.Graphics!.FillRectangle(Brushes.Black, 10, 10, 20, 20);
            e.HasMorePages = current < maxPages;
        };

        doc.Print();
        PreviewPageInfo[] firstRun = controller.GetPreviewPageInfo();
        Assert.Equal(2, firstRun.Length);
        foreach (PreviewPageInfo p in firstRun)
        {
            p.Image.Dispose();
        }

        current = 0;
        maxPages = 1;
        doc.Print();
        PreviewPageInfo[] secondRun = controller.GetPreviewPageInfo();
        Assert.Single(secondRun);
        secondRun[0].Image.Dispose();
    }

    [Fact]
    public void OnStartPage_NullEventArgs_ThrowsArgumentNullException()
    {
        var controller = new PreviewPrintController();
        using var doc = new PrintDocument();

        Assert.Throws<ArgumentNullException>(() => controller.OnStartPage(doc, null!));
    }
}
