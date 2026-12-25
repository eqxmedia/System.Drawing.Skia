#if ANDROID
using System.Drawing.Printing;
using Android.Content;
using Android.OS;
using Android.Print;
using SkiaSharp;

namespace System.Drawing.Internals;

internal sealed class AndroidPrintBackendSession : IPrintBackendSession
{
    private readonly string _documentName;
    private readonly MemoryStream _pdfStream;
    private SKDocument? _pdfDocument;
    private Rectangle _firstPageBounds = new(0, 0, 850, 1100);
    private bool _landscape;
    private bool _color = true;
    private int _dpiX = 300;
    private int _dpiY = 300;
    private int _pageCount;
    private bool _pageOpen;
    private bool _completed;
    private bool _disposed;

    private AndroidPrintBackendSession(string documentName, MemoryStream pdfStream, SKDocument pdfDocument)
    {
        _documentName = string.IsNullOrWhiteSpace(documentName) ? "Document" : documentName;
        _pdfStream = pdfStream;
        _pdfDocument = pdfDocument;
    }

    public static AndroidPrintBackendSession? TryCreate(PrintDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var stream = new MemoryStream();
        SKDocument? pdfDoc = SKDocument.CreatePdf(stream);
        if (pdfDoc is null)
        {
            stream.Dispose();
            return null;
        }

        return new AndroidPrintBackendSession(document.DocumentName, stream, pdfDoc);
    }

    public Graphics BeginPage(PrintDocument document, PrintPageEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(e);

        if (_pdfDocument is null)
        {
            throw new InvalidOperationException("Android PDF print session is not active.");
        }

        int pageWidth = Math.Max(1, e.PageBounds.Width);
        int pageHeight = Math.Max(1, e.PageBounds.Height);

        if (_pageCount == 0)
        {
            _firstPageBounds = new Rectangle(0, 0, pageWidth, pageHeight);
            _landscape = e.PageSettings.Landscape;
            _color = e.PageSettings.Color;
            _dpiX = Math.Clamp(e.PageSettings.PrinterResolution.X > 0 ? e.PageSettings.PrinterResolution.X : 300, 72, 600);
            _dpiY = Math.Clamp(e.PageSettings.PrinterResolution.Y > 0 ? e.PageSettings.PrinterResolution.Y : _dpiX, 72, 600);
        }

        float widthPoints = pageWidth * SkiaExtensions.PointsPerInch / 100f;
        float heightPoints = pageHeight * SkiaExtensions.PointsPerInch / 100f;

        SKCanvas pdfCanvas = _pdfDocument.BeginPage(widthPoints, heightPoints);
        _pageOpen = true;
        _pageCount++;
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

            if (!cancelled && _pageCount > 0)
            {
                _pdfDocument?.Close();
            }
            else
            {
                _pdfDocument?.Abort();
            }

            _pdfDocument?.Dispose();
            _pdfDocument = null;

            if (cancelled || _pageCount <= 0)
            {
                return;
            }

            byte[] pdfBytes = _pdfStream.ToArray();
            if (pdfBytes.Length == 0)
            {
                return;
            }

            // Tier 1: Optional host-provided vector PDF callback (e.g. custom preview UI or background share flow).
            if (AppContext.GetData(AndroidPrintSpoolerBackend.PrintHandlerDataKey) is Action<byte[], string> customHandler)
            {
                customHandler(pdfBytes, _documentName);
                return;
            }

            // Tier 2: Native Android PrintManager system dialog on the foreground Activity UI thread.
            Activity? activity = AndroidPrintSpoolerBackend.ResolveTargetActivity();
            if (activity is null || activity.IsFinishing)
            {
                return;
            }

            int pageCount = _pageCount;
            Rectangle firstBounds = _firstPageBounds;
            bool landscape = _landscape;
            bool color = _color;
            int dpiX = _dpiX;
            int dpiY = _dpiY;
            string jobName = _documentName;

            void DispatchToPrintManager()
            {
                try
                {
                    if (activity.IsFinishing || activity.GetSystemService(Context.PrintService) is not PrintManager printManager)
                    {
                        return;
                    }

                    PrintAttributes attributes = BuildPrintAttributes(firstBounds, landscape, color, dpiX, dpiY);
                    var adapter = new VectorPdfPrintAdapter(jobName, pdfBytes, pageCount);
                    printManager.Print(jobName, adapter, attributes);
                }
                catch
                {
                    // Guard against OEM / Android TV ROMs without a registered PrintSpooler UI activity.
                }
            }

            if (Looper.MyLooper() == Looper.MainLooper)
            {
                DispatchToPrintManager();
            }
            else
            {
                activity.RunOnUiThread(DispatchToPrintManager);
            }
        }
        finally
        {
            _pdfStream.Dispose();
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

    private static PrintAttributes BuildPrintAttributes(
        Rectangle pageBoundsHundredths,
        bool landscape,
        bool color,
        int dpiX,
        int dpiY)
    {
        // Convert 1/100-inch bounds to portrait mils (1/1000 inch) for Android PrintAttributes.MediaSize.
        int wMils = Math.Max(1000, pageBoundsHundredths.Width * 10);
        int hMils = Math.Max(1000, pageBoundsHundredths.Height * 10);
        int portraitWidthMils = Math.Min(wMils, hMils);
        int portraitHeightMils = Math.Max(wMils, hMils);

        var baseMedia = new PrintAttributes.MediaSize(
            "SDSKIA_PAGE",
            "Document Page",
            portraitWidthMils,
            portraitHeightMils);
        PrintAttributes.MediaSize orientedMedia = landscape ? baseMedia.AsLandscape()! : baseMedia.AsPortrait()!;

        var builder = new PrintAttributes.Builder()
            .SetMediaSize(orientedMedia)
            .SetColorMode(color ? PrintColorMode.Color : PrintColorMode.Monochrome)
            .SetMinMargins(PrintAttributes.Margins.NoMargins!)
            .SetResolution(new PrintAttributes.Resolution("SDSKIA_RES", "Print Resolution", dpiX, dpiY));

        return builder.Build()!;
    }

    private sealed class VectorPdfPrintAdapter : PrintDocumentAdapter
    {
        private readonly string _fileName;
        private readonly byte[] _pdfBytes;
        private readonly int _pageCount;

        public VectorPdfPrintAdapter(string jobName, byte[] pdfBytes, int pageCount)
        {
            string sanitized = string.IsNullOrWhiteSpace(jobName) ? "document" : jobName.Trim();
            foreach (char invalid in Path.GetInvalidFileNameChars())
            {
                sanitized = sanitized.Replace(invalid, '_');
            }

            _fileName = sanitized.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
                ? sanitized
                : $"{sanitized}.pdf";
            _pdfBytes = pdfBytes;
            _pageCount = Math.Max(1, pageCount);
        }

        public override void OnLayout(
            PrintAttributes? oldAttributes,
            PrintAttributes? newAttributes,
            CancellationSignal? cancellationSignal,
            LayoutResultCallback? callback,
            Bundle? extras)
        {
            if (cancellationSignal?.IsCanceled == true)
            {
                callback?.OnLayoutCancelled();
                return;
            }

            PrintDocumentInfo info = new PrintDocumentInfo.Builder(_fileName)
                .SetContentType(PrintContentType.Document)
                .SetPageCount(_pageCount)
                .Build()!;

            callback?.OnLayoutFinished(info, true);
        }

        public override void OnWrite(
            PageRange[]? pages,
            ParcelFileDescriptor? destination,
            CancellationSignal? cancellationSignal,
            WriteResultCallback? callback)
        {
            if (cancellationSignal?.IsCanceled == true)
            {
                callback?.OnWriteCancelled();
                return;
            }

            if (destination is null)
            {
                callback?.OnWriteFailed("Missing destination file descriptor.");
                return;
            }

            try
            {
                using var output = new ParcelFileDescriptor.AutoCloseOutputStream(destination);
                output.Write(_pdfBytes, 0, _pdfBytes.Length);
                output.Flush();
                callback?.OnWriteFinished([PageRange.AllPages!]);
            }
            catch (Exception ex)
            {
                callback?.OnWriteFailed(ex.Message);
            }
        }
    }
}
#endif
