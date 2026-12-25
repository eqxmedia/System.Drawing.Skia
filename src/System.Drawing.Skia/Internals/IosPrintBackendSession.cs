#if IOS || MACCATALYST || TVOS
using System.Drawing.Printing;
#if IOS || MACCATALYST
using CoreGraphics;
using Foundation;
#endif
using SkiaSharp;
#if IOS || MACCATALYST
using UIKit;
#endif

namespace System.Drawing.Internals;

internal sealed class IosPrintBackendSession : IPrintBackendSession
{
    private readonly string _documentName;
    private readonly Duplex _duplex;
    private readonly MemoryStream _pdfStream;
    private SKDocument? _pdfDocument;
    private bool _landscape;
    private bool _color = true;
    private int _pageCount;
    private bool _pageOpen;
    private bool _completed;
    private bool _disposed;

    private IosPrintBackendSession(string documentName, Duplex duplex, MemoryStream pdfStream, SKDocument pdfDocument)
    {
        _documentName = string.IsNullOrWhiteSpace(documentName) ? "Document" : documentName;
        _duplex = duplex;
        _pdfStream = pdfStream;
        _pdfDocument = pdfDocument;
    }

    public static IosPrintBackendSession? TryCreate(PrintDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var stream = new MemoryStream();
        SKDocument? pdfDoc = SKDocument.CreatePdf(stream);
        if (pdfDoc is null)
        {
            stream.Dispose();
            return null;
        }

        return new IosPrintBackendSession(document.DocumentName, document.PrinterSettings.Duplex, stream, pdfDoc);
    }

    public Graphics BeginPage(PrintDocument document, PrintPageEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(e);

        if (_pdfDocument is null)
        {
            throw new InvalidOperationException("iOS PDF print session is not active.");
        }

        int pageWidth = Math.Max(1, e.PageBounds.Width);
        int pageHeight = Math.Max(1, e.PageBounds.Height);

        if (_pageCount == 0)
        {
            _landscape = e.PageSettings.Landscape;
            _color = e.PageSettings.Color;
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

            // Tier 1: Optional host-registered vector PDF callback (works on iOS, Mac Catalyst, and tvOS).
            if (AppContext.GetData(IosPrintSpoolerBackend.PrintHandlerDataKey) is Action<byte[], string> customHandler)
            {
                customHandler(pdfBytes, _documentName);
                return;
            }

#if IOS || MACCATALYST
            // Tier 2: Native Apple AirPrint sheet via UIPrintInteractionController.
            string jobName = _documentName;
            bool landscape = _landscape;
            bool color = _color;
            Duplex duplex = _duplex;

            void PresentAirPrintOnMain()
            {
                try
                {
                    if (!UIPrintInteractionController.PrintingAvailable)
                    {
                        return;
                    }

                    NSData pdfData = NSData.FromArray(pdfBytes);
                    if (!UIPrintInteractionController.CanPrint(pdfData))
                    {
                        pdfData.Dispose();
                        return;
                    }

                    UIPrintInteractionController controller = UIPrintInteractionController.SharedPrintController;
                    UIPrintInfo info = UIPrintInfo.PrintInfo;
                    info.JobName = jobName;
                    info.Orientation = landscape ? UIPrintInfoOrientation.Landscape : UIPrintInfoOrientation.Portrait;
                    info.OutputType = color ? UIPrintInfoOutputType.General : UIPrintInfoOutputType.Grayscale;
                    info.Duplex = duplex switch
                    {
                        Duplex.Simplex => UIPrintInfoDuplex.None,
                        Duplex.Vertical => UIPrintInfoDuplex.LongEdge,
                        Duplex.Horizontal => UIPrintInfoDuplex.ShortEdge,
                        _ => info.Duplex,
                    };

                    controller.PrintInfo = info;
                    controller.PrintingItem = pdfData;

                    // On iPad and Mac Catalyst, UIKit presents AirPrint as a popover requiring a target UIView + CGRect.
                    if (UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Phone)
                    {
                        UIView? anchorView = AppContext.GetData(IosPrintSpoolerBackend.PrintAnchorViewDataKey) as UIView;
                        if (anchorView is null)
                        {
                            UIWindow? keyWindow = IosScreenCapture.FindKeyWindow();
                            anchorView = keyWindow?.RootViewController?.View ?? keyWindow;
                        }

                        if (anchorView is not null)
                        {
                            CGRect bounds = anchorView.Bounds;
                            var anchorRect = new CGRect(bounds.GetMidX(), Math.Min(48.0, bounds.Height * 0.1), 1.0, 1.0);
                            controller.PresentFromRectInView(anchorRect, anchorView, true, null);
                            return;
                        }
                    }

                    controller.Present(true, null);
                }
                catch
                {
                    // Guard against headless/background states without an active UIWindowScene.
                }
            }

            if (NSThread.IsMain)
            {
                PresentAirPrintOnMain();
            }
            else
            {
                UIApplication.SharedApplication.InvokeOnMainThread(PresentAirPrintOnMain);
            }
#endif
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
}
#endif
