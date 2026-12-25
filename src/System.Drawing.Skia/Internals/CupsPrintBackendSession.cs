using System.Diagnostics;
using System.Drawing.Printing;
using SkiaSharp;

namespace System.Drawing.Internals;

internal sealed class CupsPrintBackendSession : IPrintBackendSession
{
    private readonly string _printerName;
    private readonly string _documentName;
    private readonly int _copies;
    private readonly string _tempPdfPath;
    private FileStream? _pdfStream;
    private SKDocument? _pdfDocument;
    private bool _pageOpen;
    private bool _completed;
    private bool _disposed;

    private CupsPrintBackendSession(
        string printerName,
        string documentName,
        int copies,
        string tempPdfPath,
        FileStream pdfStream,
        SKDocument pdfDocument)
    {
        _printerName = printerName;
        _documentName = documentName;
        _copies = copies;
        _tempPdfPath = tempPdfPath;
        _pdfStream = pdfStream;
        _pdfDocument = pdfDocument;
    }

    public static CupsPrintBackendSession? TryCreate(PrintDocument document, string printerName)
    {
        ArgumentNullException.ThrowIfNull(document);

        string tempPdf = Path.Combine(Path.GetTempPath(), $"sdskia_print_{Guid.NewGuid():N}.pdf");
        FileStream? stream = null;
        bool transferred = false;
        try
        {
            stream = new FileStream(tempPdf, FileMode.Create, FileAccess.Write, FileShare.None);
            SKDocument? pdfDoc = SKDocument.CreatePdf(stream);
            if (pdfDoc is null)
            {
                return null;
            }

            var session = new CupsPrintBackendSession(
                printerName,
                document.DocumentName,
                Math.Max(1, (int)document.PrinterSettings.Copies),
                tempPdf,
                stream,
                pdfDoc);
            transferred = true;
            return session;
        }
        catch (Exception ex)
        {
            // Fall back cleanly when temp PDF creation fails (e.g., read-only temp directory or Skia PDF init failure).
            Debug.WriteLine($"Failed to create CUPS PDF print session: {ex.Message}");
            return null;
        }
        finally
        {
            if (!transferred)
            {
                stream?.Dispose();
                TryDeleteFile(tempPdf);
            }
        }
    }

    public Graphics BeginPage(PrintDocument document, PrintPageEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(e);

        if (_pdfDocument is null)
        {
            throw new InvalidOperationException("CUPS PDF print session is not active.");
        }

        int pageWidth = Math.Max(1, e.PageBounds.Width);
        int pageHeight = Math.Max(1, e.PageBounds.Height);
        float widthPoints = pageWidth * SkiaExtensions.PointsPerInch / 100f;
        float heightPoints = pageHeight * SkiaExtensions.PointsPerInch / 100f;

        SKCanvas pdfCanvas = _pdfDocument.BeginPage(widthPoints, heightPoints);
        _pageOpen = true;
        pdfCanvas.Clear(SKColors.White);
        pdfCanvas.Scale(SkiaExtensions.PointsPerInch / 100f, SkiaExtensions.PointsPerInch / 100f);

        Graphics graphics = Graphics.FromSKCanvas(pdfCanvas);
        if (document.OriginAtMargins)
        {
            graphics.TranslateTransform(e.MarginBounds.Left, e.MarginBounds.Top);
        }

        return graphics;
    }

    public void EndPage(PrintPageEventArgs e)
    {
        if (_pageOpen && _pdfDocument is not null)
        {
            _pdfDocument.EndPage();
            _pageOpen = false;
        }
    }

    public void CompleteJob(bool cancelled)
    {
        if (_completed)
        {
            return;
        }

        _completed = true;
        try
        {
            if (_pageOpen && _pdfDocument is not null)
            {
                _pdfDocument.EndPage();
                _pageOpen = false;
            }

            if (!cancelled)
            {
                _pdfDocument?.Close();
            }
            else
            {
                _pdfDocument?.Abort();
            }

            _pdfDocument?.Dispose();
            _pdfDocument = null;
            _pdfStream?.Dispose();
            _pdfStream = null;

            if (!cancelled && File.Exists(_tempPdfPath))
            {
                CupsPrintSpoolerBackend.SubmitPdfJob(_printerName, _tempPdfPath, _documentName, _copies);
            }
        }
        finally
        {
            TryDeleteFile(_tempPdfPath);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CompleteJob(cancelled: true);
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex)
        {
            // Best-effort temp file cleanup; ignore I/O errors if the file is locked or already removed.
            Debug.WriteLine($"Failed to delete temporary CUPS print file '{path}': {ex.Message}");
        }
    }
}
