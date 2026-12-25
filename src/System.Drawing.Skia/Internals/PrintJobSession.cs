using System.Diagnostics;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using SkiaSharp;

namespace System.Drawing.Internals;

internal sealed class PrintJobSession : IDisposable
{
    private enum OutputMode
    {
        InMemoryFallback,
        PdfFile,
        RasterImageFile,
        BackendSession,
    }

    private readonly PrintDocument _document;
    private readonly PrinterSettings _settings;
    private readonly NativePrintSpooler _spooler;
    private OutputMode _mode;
    private string? _targetFilePath;
    private ImageFormat? _rasterFileFormat;
    private FileStream? _pdfStream;
    private SKDocument? _pdfDocument;
    private IPrintBackendSession? _backendSession;
    private List<Bitmap>? _renderedPages;
    private Bitmap? _currentPageBitmap;
    private bool _pdfPageOpen;
    private bool _ended;
    private bool _disposed;

    public PrintJobSession(PrintDocument document, NativePrintSpooler? spooler = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        _document = document;
        _settings = document.PrinterSettings;
        _spooler = spooler ?? NativePrintSpooler.Current;
        InitializeOutput();
    }

    public Graphics BeginPage(PrintPageEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (_mode == OutputMode.BackendSession && _backendSession is not null)
        {
            return _backendSession.BeginPage(_document, e);
        }

        int pageWidth = Math.Max(1, e.PageBounds.Width);
        int pageHeight = Math.Max(1, e.PageBounds.Height);

        if (_mode == OutputMode.PdfFile && _pdfDocument is not null)
        {
            float widthPoints = pageWidth * SkiaExtensions.PointsPerInch / 100f;
            float heightPoints = pageHeight * SkiaExtensions.PointsPerInch / 100f;
            SKCanvas pdfCanvas = _pdfDocument.BeginPage(widthPoints, heightPoints);
            _pdfPageOpen = true;
            pdfCanvas.Clear(SKColors.White);
            pdfCanvas.Scale(SkiaExtensions.PointsPerInch / 100f, SkiaExtensions.PointsPerInch / 100f);
            Graphics pdfGraphics = Graphics.FromSKCanvas(pdfCanvas);
            if (_document.OriginAtMargins)
            {
                pdfGraphics.TranslateTransform(e.MarginBounds.Left, e.MarginBounds.Top);
            }

            return pdfGraphics;
        }

        _currentPageBitmap = new Bitmap(pageWidth, pageHeight);
        Graphics graphics = Graphics.FromImage(_currentPageBitmap);
        graphics.Clear(Color.White);
        if (_document.OriginAtMargins)
        {
            graphics.TranslateTransform(e.MarginBounds.Left, e.MarginBounds.Top);
        }

        return graphics;
    }

    public void EndPage(PrintPageEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (_mode == OutputMode.BackendSession && _backendSession is not null)
        {
            _backendSession.EndPage(e);
            return;
        }

        if (_pdfPageOpen && _pdfDocument is not null)
        {
            _pdfDocument.EndPage();
            _pdfPageOpen = false;
            return;
        }

        Bitmap? pageBmp = _currentPageBitmap;
        _currentPageBitmap = null;
        if (pageBmp is null)
        {
            return;
        }

        if (!e.Cancel && _mode == OutputMode.RasterImageFile)
        {
            (_renderedPages ??= []).Add(pageBmp);
            return;
        }

        pageBmp.Dispose();
    }

    public void EndJob(bool cancelled)
    {
        if (_ended)
        {
            return;
        }

        _ended = true;
        try
        {
            if (_mode == OutputMode.BackendSession && _backendSession is not null)
            {
                try
                {
                    _backendSession.CompleteJob(cancelled);
                }
                finally
                {
                    _backendSession.Dispose();
                    _backendSession = null;
                }

                return;
            }

            if (_pdfPageOpen && _pdfDocument is not null)
            {
                _pdfDocument.EndPage();
                _pdfPageOpen = false;
            }

            if (_mode == OutputMode.PdfFile)
            {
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

                if (cancelled && !string.IsNullOrEmpty(_targetFilePath) && File.Exists(_targetFilePath))
                {
                    TryDeleteFile(_targetFilePath);
                }
            }
            else if (_mode == OutputMode.RasterImageFile
                && !cancelled
                && _renderedPages is { Count: > 0 }
                && !string.IsNullOrEmpty(_targetFilePath))
            {
                SaveRasterPages(_targetFilePath, _renderedPages, _rasterFileFormat ?? ImageFormat.Png);
            }
        }
        finally
        {
            DisposePages();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        EndJob(cancelled: true);
    }

    private void InitializeOutput()
    {
        if (_settings.PrintToFile && !string.IsNullOrWhiteSpace(_settings.PrintFileName))
        {
            string filePath = _settings.PrintFileName;
            string? dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            ImageFormat? imgFmt = TryResolveRasterFormat(Path.GetExtension(filePath));
            if (imgFmt is not null)
            {
                _mode = OutputMode.RasterImageFile;
                _targetFilePath = filePath;
                _rasterFileFormat = imgFmt;
                return;
            }

            _pdfStream = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.Read);
            _pdfDocument = SKDocument.CreatePdf(_pdfStream);
            if (_pdfDocument is not null)
            {
                _mode = OutputMode.PdfFile;
                _targetFilePath = filePath;
                return;
            }

            _pdfStream.Dispose();
            _pdfStream = null;
        }

        string printerName = _settings.PrinterName;
        IPrintBackendSession? backendSession = _spooler.TryCreatePrintSession(_document, printerName);
        if (backendSession is not null)
        {
            _backendSession = backendSession;
            _mode = OutputMode.BackendSession;
            return;
        }

        _mode = OutputMode.InMemoryFallback;
    }

    private static ImageFormat? TryResolveRasterFormat(string? extension)
    {
        if (string.IsNullOrEmpty(extension))
        {
            return null;
        }

        return extension.ToLowerInvariant() switch
        {
            ".png" => ImageFormat.Png,
            ".jpg" or ".jpeg" => ImageFormat.Jpeg,
            ".bmp" => ImageFormat.Bmp,
            ".gif" => ImageFormat.Gif,
            ".webp" => ImageFormat.Webp,
            ".tif" or ".tiff" => ImageFormat.Tiff,
            ".emf" => ImageFormat.Emf,
            ".wmf" => ImageFormat.Wmf,
            _ => null,
        };
    }

    private static void SaveRasterPages(string filePath, List<Bitmap> pages, ImageFormat format)
    {
        if (format.Equals(ImageFormat.Tiff) && pages.Count > 1)
        {
            ImageCodecInfo? tiffCodec = null;
            ImageCodecInfo[] encoders = ImageCodecInfo.GetImageEncoders();
            for (int i = 0; i < encoders.Length; i++)
            {
                if (encoders[i].FormatID == ImageFormat.Tiff.Guid)
                {
                    tiffCodec = encoders[i];
                    break;
                }
            }

            if (tiffCodec is not null)
            {
                using var startParams = new EncoderParameters(1);
                startParams.Param[0] = new EncoderParameter(Imaging.Encoder.SaveFlag, (long)EncoderValue.MultiFrame);
                pages[0].Save(filePath, tiffCodec, startParams);

                using var pageParams = new EncoderParameters(1);
                pageParams.Param[0] = new EncoderParameter(Imaging.Encoder.SaveFlag, (long)EncoderValue.FrameDimensionPage);
                for (int i = 1; i < pages.Count; i++)
                {
                    pages[0].SaveAdd(pages[i], pageParams);
                }

                using var flushParams = new EncoderParameters(1);
                flushParams.Param[0] = new EncoderParameter(Imaging.Encoder.SaveFlag, (long)EncoderValue.Flush);
                pages[0].SaveAdd(flushParams);
                return;
            }
        }

        pages[0].Save(filePath, format);
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex)
        {
            // Best-effort cleanup of a cancelled print output file; ignore I/O or permission failures.
            Debug.WriteLine($"Failed to delete cancelled print output file '{path}': {ex.Message}");
        }
    }

    private void DisposePages()
    {
        _currentPageBitmap?.Dispose();
        _currentPageBitmap = null;
        if (_renderedPages is not null)
        {
            for (int i = 0; i < _renderedPages.Count; i++)
            {
                _renderedPages[i].Dispose();
            }

            _renderedPages.Clear();
            _renderedPages = null;
        }
    }
}
