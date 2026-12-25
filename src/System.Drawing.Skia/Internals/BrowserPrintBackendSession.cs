#if BROWSER
using System.Drawing.Printing;
using System.Globalization;
using System.Runtime.InteropServices.JavaScript;
using SkiaSharp;

namespace System.Drawing.Internals;

/// <summary>
/// CSP-safe WebAssembly browser print session supporting two modes:
/// 1. Host Vector-PDF callback via <c>AppContext.SetData("System.Drawing.Skia.Browser.PrintHandler", Action&lt;byte[], string&gt;)</c>.
/// 2. Universal zero-config <c>window.print()</c> using an isolated hidden print <c>&lt;iframe&gt;</c> populated synchronously
///    with high-DPI <c>&lt;canvas&gt;</c> surfaces and exact <c>@page</c> CSS dimensions (no <c>eval</c>, no <c>data:</c> URLs).
/// </summary>
internal sealed partial class BrowserPrintBackendSession : IPrintBackendSession
{
    private const int BrowserPrintDpi = 200;
    private const string PrintFrameElementId = "__sdskia_print_frame";

    private sealed record RenderedBrowserPage(byte[] RgbaPixels, int PixelWidth, int PixelHeight, float WidthInches, float HeightInches);

    private readonly string _documentName;
    private readonly Action<byte[], string>? _customPdfHandler;
    private readonly MemoryStream? _pdfStream;
    private SKDocument? _pdfDocument;
    private readonly List<RenderedBrowserPage>? _canvasPages;
    private SKBitmap? _currentPageBitmap;
    private SKCanvas? _currentPageCanvas;
    private float _currentWidthInches;
    private float _currentHeightInches;
    private int _pageCount;
    private bool _pdfPageOpen;
    private bool _completed;
    private bool _disposed;

    private BrowserPrintBackendSession(
        string documentName,
        Action<byte[], string>? customPdfHandler,
        MemoryStream? pdfStream,
        SKDocument? pdfDocument,
        List<RenderedBrowserPage>? canvasPages)
    {
        _documentName = string.IsNullOrWhiteSpace(documentName) ? "Document" : documentName;
        _customPdfHandler = customPdfHandler;
        _pdfStream = pdfStream;
        _pdfDocument = pdfDocument;
        _canvasPages = canvasPages;
    }

    public static BrowserPrintBackendSession? TryCreate(PrintDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (AppContext.GetData(BrowserPrintSpoolerBackend.PrintHandlerDataKey) is Action<byte[], string> pdfHandler)
        {
            var stream = new MemoryStream();
            SKDocument? pdfDoc = SKDocument.CreatePdf(stream);
            if (pdfDoc is null)
            {
                stream.Dispose();
                return null;
            }

            return new BrowserPrintBackendSession(document.DocumentName, pdfHandler, stream, pdfDoc, canvasPages: null);
        }

        return new BrowserPrintBackendSession(
            document.DocumentName,
            customPdfHandler: null,
            pdfStream: null,
            pdfDocument: null,
            canvasPages: []);
    }

    public Graphics BeginPage(PrintDocument document, PrintPageEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(e);

        int pageWidth = Math.Max(1, e.PageBounds.Width);
        int pageHeight = Math.Max(1, e.PageBounds.Height);

        if (_pdfDocument is not null)
        {
            float widthPoints = pageWidth * SkiaExtensions.PointsPerInch / 100f;
            float heightPoints = pageHeight * SkiaExtensions.PointsPerInch / 100f;
            SKCanvas pdfCanvas = _pdfDocument.BeginPage(widthPoints, heightPoints);
            _pdfPageOpen = true;
            _pageCount++;
            pdfCanvas.Clear(SKColors.White);
            pdfCanvas.Scale(SkiaExtensions.PointsPerInch / 100f, SkiaExtensions.PointsPerInch / 100f);

            Graphics pdfGraphics = Graphics.FromSKCanvas(pdfCanvas);
            if (document.OriginAtMargins)
            {
                pdfGraphics.TranslateTransform(e.MarginBounds.Left, e.MarginBounds.Top);
            }

            return pdfGraphics;
        }

        _currentWidthInches = pageWidth / 100f;
        _currentHeightInches = pageHeight / 100f;
        int pixelWidth = Math.Max(1, (int)MathF.Round(_currentWidthInches * BrowserPrintDpi));
        int pixelHeight = Math.Max(1, (int)MathF.Round(_currentHeightInches * BrowserPrintDpi));

        _currentPageCanvas?.Dispose();
        _currentPageBitmap?.Dispose();
        _currentPageBitmap = new SKBitmap(pixelWidth, pixelHeight, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        _currentPageCanvas = new SKCanvas(_currentPageBitmap);
        _currentPageCanvas.Clear(SKColors.White);
        _currentPageCanvas.Scale(BrowserPrintDpi / 100f, BrowserPrintDpi / 100f);

        Graphics graphics = Graphics.FromSKCanvas(_currentPageCanvas, BrowserPrintDpi, BrowserPrintDpi);
        if (document.OriginAtMargins)
        {
            graphics.TranslateTransform(e.MarginBounds.Left, e.MarginBounds.Top);
        }

        return graphics;
    }

    public unsafe void EndPage(PrintPageEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (_pdfPageOpen && _pdfDocument is not null)
        {
            _pdfDocument.EndPage();
            _pdfPageOpen = false;
            return;
        }

        _currentPageCanvas?.Flush();
        _currentPageCanvas?.Dispose();
        _currentPageCanvas = null;

        SKBitmap? bmp = _currentPageBitmap;
        _currentPageBitmap = null;
        if (bmp is null)
        {
            return;
        }

        try
        {
            if (e.Cancel || _canvasPages is null)
            {
                return;
            }

            int byteCount = bmp.Width * bmp.Height * 4;
            var rgba = new byte[byteCount];
            fixed (byte* dst = rgba)
            {
                Buffer.MemoryCopy((void*)bmp.GetPixels(), dst, byteCount, byteCount);
            }

            _canvasPages.Add(new RenderedBrowserPage(rgba, bmp.Width, bmp.Height, _currentWidthInches, _currentHeightInches));
            _pageCount++;
        }
        finally
        {
            bmp.Dispose();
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
            if (_pdfDocument is not null)
            {
                if (_pdfPageOpen)
                {
                    _pdfDocument.EndPage();
                    _pdfPageOpen = false;
                }

                if (!cancelled && _pageCount > 0)
                {
                    _pdfDocument.Close();
                }
                else
                {
                    _pdfDocument.Abort();
                }

                _pdfDocument.Dispose();
                _pdfDocument = null;

                if (!cancelled && _pageCount > 0 && _customPdfHandler is not null && _pdfStream is not null)
                {
                    byte[] pdfBytes = _pdfStream.ToArray();
                    if (pdfBytes.Length > 0)
                    {
                        _customPdfHandler(pdfBytes, _documentName);
                    }
                }

                return;
            }

            if (!cancelled && _canvasPages is { Count: > 0 })
            {
                PresentBrowserPrintDialog(_documentName, _canvasPages);
            }
        }
        finally
        {
            _currentPageCanvas?.Dispose();
            _currentPageCanvas = null;
            _currentPageBitmap?.Dispose();
            _currentPageBitmap = null;
            _canvasPages?.Clear();
            _pdfStream?.Dispose();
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

    private static void PresentBrowserPrintDialog(string documentName, List<RenderedBrowserPage> pages)
    {
        using JSObject? hostBody = JSHost.GlobalThis.GetPropertyAsJSObject("document")?.GetPropertyAsJSObject("body");
        if (hostBody is null)
        {
            return;
        }

        // Remove any previous hidden print iframe from an earlier print job.
        using (JSObject? previousFrame = GetElementById(PrintFrameElementId))
        {
            if (previousFrame is not null)
            {
                RemoveElement(previousFrame);
            }
        }

        using JSObject iframe = CreateElement("iframe");
        SetAttribute(iframe, "id", PrintFrameElementId);
        SetAttribute(iframe, "aria-hidden", "true");
        SetAttribute(
            iframe,
            "style",
            "position:fixed;right:0;bottom:0;width:0;height:0;border:0;margin:0;padding:0;visibility:hidden;pointer-events:none;");
        AppendChild(hostBody, iframe);

        using JSObject? frameDoc = iframe.GetPropertyAsJSObject("contentDocument");
        using JSObject? frameWin = iframe.GetPropertyAsJSObject("contentWindow");
        if (frameDoc is null || frameWin is null)
        {
            return;
        }

        frameDoc.SetProperty("title", documentName);

        RenderedBrowserPage first = pages[0];
        string wIn = first.WidthInches.ToString("0.###", CultureInfo.InvariantCulture);
        string hIn = first.HeightInches.ToString("0.###", CultureInfo.InvariantCulture);

        using (JSObject? head = frameDoc.GetPropertyAsJSObject("head"))
        {
            if (head is not null)
            {
                using JSObject styleEl = CreateElementInDoc(frameDoc, "style");
                styleEl.SetProperty(
                    "textContent",
                    $"@page {{ size: {wIn}in {hIn}in; margin: 0; }} "
                    + "html, body { margin: 0; padding: 0; background: #ffffff; } "
                    + ".sd-print-page { margin: 0; padding: 0; overflow: hidden; page-break-after: always; break-after: page; } "
                    + ".sd-print-page:last-child { page-break-after: auto; break-after: auto; } "
                    + ".sd-print-page canvas { display: block; width: 100%; height: 100%; }");
                AppendChild(head, styleEl);
            }
        }

        using JSObject? frameBody = frameDoc.GetPropertyAsJSObject("body");
        if (frameBody is null)
        {
            return;
        }

        for (int i = 0; i < pages.Count; i++)
        {
            RenderedBrowserPage page = pages[i];
            string pw = page.WidthInches.ToString("0.###", CultureInfo.InvariantCulture);
            string ph = page.HeightInches.ToString("0.###", CultureInfo.InvariantCulture);

            using JSObject wrapper = CreateElementInDoc(frameDoc, "div");
            SetAttribute(wrapper, "class", "sd-print-page");
            SetAttribute(wrapper, "style", $"width:{pw}in;height:{ph}in;");

            using JSObject canvasEl = CreateElementInDoc(frameDoc, "canvas");
            canvasEl.SetProperty("width", page.PixelWidth);
            canvasEl.SetProperty("height", page.PixelHeight);

            using JSObject? ctx = GetCanvas2DContext(canvasEl, "2d");
            if (ctx is not null)
            {
                using JSObject? imgData = CreateImageData(ctx, page.PixelWidth, page.PixelHeight);
                using JSObject? dataArray = imgData?.GetPropertyAsJSObject("data");
                if (imgData is not null && dataArray is not null)
                {
                    CopyBytesToTypedArray(dataArray, page.RgbaPixels);
                    PutImageData(ctx, imgData, 0, 0);
                }
            }

            AppendChild(wrapper, canvasEl);
            AppendChild(frameBody, wrapper);
        }

        FocusWindow(frameWin);
        PrintWindow(frameWin);
    }

    [JSImport("globalThis.document.createElement")]
    private static partial JSObject CreateElement(string tagName);

    [JSImport("globalThis.document.getElementById")]
    private static partial JSObject? GetElementById(string elementId);

    [JSImport("globalThis.Document.prototype.createElement.call")]
    private static partial JSObject CreateElementInDoc(JSObject doc, string tagName);

    [JSImport("globalThis.Element.prototype.setAttribute.call")]
    private static partial void SetAttribute(JSObject element, string name, string value);

    [JSImport("globalThis.Element.prototype.remove.call")]
    private static partial void RemoveElement(JSObject element);

    [JSImport("globalThis.Node.prototype.appendChild.call")]
    private static partial JSObject AppendChild(JSObject parent, JSObject child);

    [JSImport("globalThis.HTMLCanvasElement.prototype.getContext.call")]
    private static partial JSObject? GetCanvas2DContext(JSObject canvas, string contextId);

    [JSImport("globalThis.CanvasRenderingContext2D.prototype.createImageData.call")]
    private static partial JSObject? CreateImageData(JSObject context, int sw, int sh);

    [JSImport("globalThis.Uint8ClampedArray.prototype.set.call")]
    private static partial void CopyBytesToTypedArray(JSObject targetTypedArray, byte[] source);

    [JSImport("globalThis.CanvasRenderingContext2D.prototype.putImageData.call")]
    private static partial void PutImageData(JSObject context, JSObject imageData, int dx, int dy);

    [JSImport("globalThis.Window.prototype.focus.call")]
    private static partial void FocusWindow(JSObject win);

    [JSImport("globalThis.Window.prototype.print.call")]
    private static partial void PrintWindow(JSObject win);
}
#endif
