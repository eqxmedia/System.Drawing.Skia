namespace System.Drawing.Printing;

/// <summary>
/// Provides data for the <see cref="PrintDocument.PrintPage"/> event.
/// </summary>
public class PrintPageEventArgs : EventArgs
{
    /// <summary>Initializes a new instance of the <see cref="PrintPageEventArgs"/> class.</summary>
    public PrintPageEventArgs(Graphics? graphics, Rectangle marginBounds, Rectangle pageBounds, PageSettings pageSettings)
    {
        Graphics = graphics;
        MarginBounds = marginBounds;
        PageBounds = pageBounds;
        PageSettings = pageSettings;
    }

    public bool Cancel { get; set; }
    public Graphics? Graphics { get; internal set; }
    public bool HasMorePages { get; set; }
    public Rectangle MarginBounds { get; }
    public Rectangle PageBounds { get; }
    public PageSettings PageSettings { get; }
}
