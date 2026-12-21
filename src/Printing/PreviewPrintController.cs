using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using SkiaSharp;

namespace System.Drawing.Printing;

/// <summary>
/// Specifies a print controller that displays a document on a screen as a series of images.
/// </summary>
public class PreviewPrintController : PrintController
{
    private const float PrintPreviewDpi = 100f;

    private readonly List<PreviewPageInfo> _pages = [];
    private SKPictureRecorder? _currentRecorder;
    private Graphics? _currentGraphics;
    private Size _currentPageSize;

    /// <summary>Initializes a new instance of the <see cref="PreviewPrintController"/> class.</summary>
    public PreviewPrintController()
    {
    }

    /// <inheritdoc/>
    public override bool IsPreview => true;

    /// <summary>Gets or sets a value indicating whether to use anti-aliasing when displaying the print preview.</summary>
    public virtual bool UseAntiAlias { get; set; }

    /// <summary>Captures the pages of a document as a series of images.</summary>
    public PreviewPageInfo[] GetPreviewPageInfo() => [.. _pages];

    /// <inheritdoc/>
    public override void OnStartPrint(PrintDocument document, PrintEventArgs e)
    {
        base.OnStartPrint(document, e);
        _pages.Clear();
    }

    /// <inheritdoc/>
    public override Graphics OnStartPage(PrintDocument document, PrintPageEventArgs e)
    {
        base.OnStartPage(document, e);
        ArgumentNullException.ThrowIfNull(e);
        int width = Math.Max(1, e.PageBounds.Width);
        int height = Math.Max(1, e.PageBounds.Height);
        _currentPageSize = new Size(width, height);
        _currentRecorder = new SKPictureRecorder();
        SKCanvas recordingCanvas = _currentRecorder.BeginRecording(new SKRect(0, 0, width, height));
        var g = Graphics.FromSKCanvas(recordingCanvas, PrintPreviewDpi, PrintPreviewDpi);
        g.Clear(Color.White);
        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        if (UseAntiAlias)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
        }

        _currentGraphics = g;
        return g;
    }

    /// <inheritdoc/>
    public override void OnEndPage(PrintDocument document, PrintPageEventArgs e)
    {
        if (_currentRecorder is not null)
        {
            SKPicture picture = _currentRecorder.EndRecording();
            var metafile = new Metafile(picture, _currentPageSize.Width, _currentPageSize.Height, PrintPreviewDpi, PrintPreviewDpi);
            _pages.Add(new PreviewPageInfo(metafile, _currentPageSize));
            _currentGraphics?.Dispose();
            _currentGraphics = null;
            _currentRecorder.Dispose();
            _currentRecorder = null;
        }

        base.OnEndPage(document, e);
    }

    /// <inheritdoc/>
    public override void OnEndPrint(PrintDocument document, PrintEventArgs e)
    {
        base.OnEndPrint(document, e);
    }
}
