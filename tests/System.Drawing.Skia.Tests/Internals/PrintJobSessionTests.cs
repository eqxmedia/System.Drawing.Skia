using System.Drawing;
using System.Drawing.Internals;
using System.Drawing.Printing;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class PrintJobSessionTests
{
    private sealed class FakeBackendSession : IPrintBackendSession
    {
        public int BeginPageCount { get; private set; }
        public int EndPageCount { get; private set; }
        public bool? CompletedCancelled { get; private set; }
        public bool Disposed { get; private set; }

        private Bitmap? _pageBitmap;

        public Graphics BeginPage(PrintDocument document, PrintPageEventArgs e)
        {
            BeginPageCount++;
            _pageBitmap?.Dispose();
            _pageBitmap = new Bitmap(Math.Max(1, e.PageBounds.Width), Math.Max(1, e.PageBounds.Height));
            return Graphics.FromImage(_pageBitmap);
        }

        public void EndPage(PrintPageEventArgs e)
        {
            EndPageCount++;
            _pageBitmap?.Dispose();
            _pageBitmap = null;
        }

        public void CompleteJob(bool cancelled) => CompletedCancelled = cancelled;

        public void Dispose()
        {
            Disposed = true;
            _pageBitmap?.Dispose();
            _pageBitmap = null;
        }
    }

    private sealed class FakeSpoolerBackend : IPrintSpoolerBackend
    {
        private readonly string _printerName;
        private readonly FakeBackendSession _session;

        public FakeSpoolerBackend(string printerName, FakeBackendSession session)
        {
            _printerName = printerName;
            _session = session;
        }

        public string[] GetInstalledPrinters() => [_printerName];
        public string GetDefaultPrinterName() => _printerName;
        public IPrintBackendSession? TryCreatePrintSession(PrintDocument document, string printerName) => _session;
    }

    private static PrintPageEventArgs CreatePageArgs(int width = 100, int height = 100)
    {
        var pageSettings = new PageSettings
        {
            PaperSize = new PaperSize("Test", width, height),
            Margins = new Margins(10, 10, 10, 10),
        };
        var pageBounds = new Rectangle(0, 0, width, height);
        var marginBounds = new Rectangle(10, 10, width - 20, height - 20);
        return new PrintPageEventArgs(null, marginBounds, pageBounds, pageSettings);
    }

    [Fact]
    public void PdfMode_CompleteAndCancelled_WritesOrDeletesOutputFile()
    {
        string okPath = Path.Combine(Path.GetTempPath(), $"session_ok_{Guid.NewGuid():N}.pdf");
        string cancelPath = Path.Combine(Path.GetTempPath(), $"session_cancel_{Guid.NewGuid():N}.pdf");
        try
        {
            using var doc = new PrintDocument { OriginAtMargins = true };
            doc.PrinterSettings.PrintToFile = true;
            doc.PrinterSettings.PrintFileName = okPath;

            using (var session = new PrintJobSession(doc, new NativePrintSpooler(NullPrintSpoolerBackend.Instance)))
            {
                PrintPageEventArgs args = CreatePageArgs();
                using (Graphics g = session.BeginPage(args))
                {
                    g.FillRectangle(Brushes.Blue, 0, 0, 20, 20);
                }

                session.EndPage(args);
                session.EndJob(cancelled: false);
                session.EndJob(cancelled: false); // idempotent
            }

            Assert.True(File.Exists(okPath));
            Assert.True(new FileInfo(okPath).Length > 0);

            using var cancelDoc = new PrintDocument();
            cancelDoc.PrinterSettings.PrintToFile = true;
            cancelDoc.PrinterSettings.PrintFileName = cancelPath;

            using (var cancelSession = new PrintJobSession(cancelDoc, new NativePrintSpooler(NullPrintSpoolerBackend.Instance)))
            {
                PrintPageEventArgs args = CreatePageArgs();
                using (Graphics g = cancelSession.BeginPage(args))
                {
                    g.FillRectangle(Brushes.Red, 0, 0, 20, 20);
                }

                // Leave page open and cancel job to cover open-page close + Abort + file deletion
                cancelSession.EndJob(cancelled: true);
            }

            Assert.False(File.Exists(cancelPath));
        }
        finally
        {
            if (File.Exists(okPath))
            {
                File.Delete(okPath);
            }

            if (File.Exists(cancelPath))
            {
                File.Delete(cancelPath);
            }
        }
    }

    [Theory]
    [InlineData(".png")]
    [InlineData(".jpg")]
    [InlineData(".bmp")]
    [InlineData(".gif")]
    [InlineData(".webp")]
    [InlineData(".tif")]
    public void RasterImageModes_SaveExpectedFiles(string extension)
    {
        string path = Path.Combine(Path.GetTempPath(), $"session_raster_{Guid.NewGuid():N}{extension}");
        try
        {
            using var doc = new PrintDocument { OriginAtMargins = true };
            doc.PrinterSettings.PrintToFile = true;
            doc.PrinterSettings.PrintFileName = path;

            using var session = new PrintJobSession(doc, new NativePrintSpooler(NullPrintSpoolerBackend.Instance));
            PrintPageEventArgs args = CreatePageArgs(64, 64);
            using (Graphics g = session.BeginPage(args))
            {
                g.FillRectangle(Brushes.Green, 5, 5, 20, 20);
            }

            session.EndPage(args);
            session.EndJob(cancelled: false);

            Assert.True(File.Exists(path));
            Assert.True(new FileInfo(path).Length > 0);
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    [Fact]
    public void BackendSessionMode_DelegatesPageAndJobLifecycle()
    {
        var fakeBackendSession = new FakeBackendSession();
        var spooler = new NativePrintSpooler(new FakeSpoolerBackend("FakePrinter", fakeBackendSession));

        using var doc = new PrintDocument();
        doc.PrinterSettings.PrinterName = "FakePrinter";

        using (var session = new PrintJobSession(doc, spooler))
        {
            PrintPageEventArgs args = CreatePageArgs();
            using (Graphics g = session.BeginPage(args))
            {
                g.Clear(Color.White);
            }

            session.EndPage(args);
            session.EndJob(cancelled: false);
        }

        Assert.Equal(1, fakeBackendSession.BeginPageCount);
        Assert.Equal(1, fakeBackendSession.EndPageCount);
        Assert.Equal(false, fakeBackendSession.CompletedCancelled);
        Assert.True(fakeBackendSession.Disposed);
    }

    [Fact]
    public void InMemoryFallbackAndNullGuards_BehaveCorrectly()
    {
        var nullSpooler = new NativePrintSpooler(NullPrintSpoolerBackend.Instance);
        using var doc = new PrintDocument();
        doc.PrinterSettings.PrinterName = "NoSuchPrinter";

        using var session = new PrintJobSession(doc, nullSpooler);
        PrintPageEventArgs args = CreatePageArgs();
        using (Graphics g = session.BeginPage(args))
        {
            Assert.NotNull(g);
        }

        args.Cancel = true;
        session.EndPage(args);
        session.EndPage(args); // no current bitmap
        session.EndJob(cancelled: true);

        Assert.Throws<ArgumentNullException>(() => new PrintJobSession(null!));
        Assert.Throws<ArgumentNullException>(() => session.BeginPage(null!));
        Assert.Throws<ArgumentNullException>(() => session.EndPage(null!));
    }
}
