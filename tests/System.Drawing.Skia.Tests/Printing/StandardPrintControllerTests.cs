using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using System.Text;
using Xunit;

namespace System.Drawing.Skia.Tests.Printing;

public sealed class StandardPrintControllerTests
{
    [Fact]
    public void PrintToFile_PdfMultiPageWithOriginAtMargins_WritesValidPdf()
    {
        string pdfPath = Path.Combine(Path.GetTempPath(), $"std_print_{Guid.NewGuid():N}.pdf");
        try
        {
            using var doc = new PrintDocument
            {
                DocumentName = "PdfTest",
                OriginAtMargins = true,
                PrintController = new StandardPrintController(),
            };
            doc.PrinterSettings.PrintToFile = true;
            doc.PrinterSettings.PrintFileName = pdfPath;

            int page = 0;
            doc.PrintPage += (_, e) =>
            {
                page++;
                e.Graphics!.FillRectangle(Brushes.DarkBlue, 0, 0, 100, 40);
                using var font = new Font("Arial", 12f);
                e.Graphics.DrawString($"Page {page}", font, Brushes.Black, 10f, 50f);
                e.HasMorePages = page < 2;
            };

            doc.Print();

            Assert.True(File.Exists(pdfPath));
            byte[] bytes = File.ReadAllBytes(pdfPath);
            Assert.True(bytes.Length > 100);
            string header = Encoding.ASCII.GetString(bytes, 0, 5);
            Assert.Equal("%PDF-", header);
        }
        finally
        {
            if (File.Exists(pdfPath))
            {
                File.Delete(pdfPath);
            }
        }
    }

    [Fact]
    public void PrintToFile_TiffMultiPage_WritesMultiFrameTiff()
    {
        string tiffPath = Path.Combine(Path.GetTempPath(), $"std_print_{Guid.NewGuid():N}.tiff");
        try
        {
            using var doc = new PrintDocument
            {
                DocumentName = "TiffTest",
                PrintController = new StandardPrintController(),
            };
            doc.PrinterSettings.PrintToFile = true;
            doc.PrinterSettings.PrintFileName = tiffPath;
            doc.DefaultPageSettings.PaperSize = new PaperSize("Small", 100, 100);

            int page = 0;
            doc.PrintPage += (_, e) =>
            {
                page++;
                e.Graphics!.FillRectangle(page == 1 ? Brushes.Red : Brushes.Green, 10, 10, 40, 40);
                e.HasMorePages = page < 2;
            };

            doc.Print();

            Assert.True(File.Exists(tiffPath));
            using var img = Image.FromFile(tiffPath);
            Assert.Equal(ImageFormat.Tiff, img.RawFormat);
            Assert.Equal(2, img.GetFrameCount(FrameDimension.Page));
        }
        finally
        {
            if (File.Exists(tiffPath))
            {
                File.Delete(tiffPath);
            }
        }
    }

    [Fact]
    public void OnStartPrint_NullArguments_ThrowArgumentNullException()
    {
        var controller = new StandardPrintController();
        using var doc = new PrintDocument();
        var printArgs = new PrintEventArgs(PrintAction.PrintToFile);

        Assert.False(controller.IsPreview);
        Assert.Throws<ArgumentNullException>(() => controller.OnStartPrint(null!, printArgs));
        Assert.Throws<ArgumentNullException>(() => controller.OnStartPrint(doc, null!));
        Assert.Throws<ArgumentNullException>(() => controller.OnStartPage(null!, null!));
        Assert.Throws<ArgumentNullException>(() => controller.OnStartPage(doc, null!));
        Assert.Throws<ArgumentNullException>(() => controller.OnEndPage(doc, null!));
    }
}
