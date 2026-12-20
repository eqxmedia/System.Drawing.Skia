namespace System.Drawing.Printing;

/// <summary>
/// Specifies a print controller that sends information to a printer.
/// </summary>
public class StandardPrintController : PrintController
{
    private Bitmap? _pageBitmap;

    /// <summary>Initializes a new instance of the <see cref="StandardPrintController"/> class.</summary>
    public StandardPrintController()
    {
    }

    /// <inheritdoc/>
    public override void OnStartPrint(PrintDocument document, PrintEventArgs e)
    {
        base.OnStartPrint(document, e);
    }

    /// <inheritdoc/>
    public override Graphics OnStartPage(PrintDocument document, PrintPageEventArgs e)
    {
        base.OnStartPage(document, e);
        ArgumentNullException.ThrowIfNull(e);
        int width = Math.Max(1, e.PageBounds.Width);
        int height = Math.Max(1, e.PageBounds.Height);
        _pageBitmap = new Bitmap(width, height);
        var g = Graphics.FromImage(_pageBitmap);
        g.Clear(Color.White);
        return g;
    }

    /// <inheritdoc/>
    public override void OnEndPage(PrintDocument document, PrintPageEventArgs e)
    {
        _pageBitmap?.Dispose();
        _pageBitmap = null;
        base.OnEndPage(document, e);
    }

    /// <inheritdoc/>
    public override void OnEndPrint(PrintDocument document, PrintEventArgs e)
    {
        base.OnEndPrint(document, e);
    }
}
