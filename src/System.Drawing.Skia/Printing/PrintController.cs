namespace System.Drawing.Printing;

/// <summary>
/// Controls how a document is printed, when printing from a Windows Forms application.
/// </summary>
public abstract class PrintController
{
    /// <summary>Initializes a new instance of the <see cref="PrintController"/> class.</summary>
    protected PrintController()
    {
    }

    /// <summary>Gets a value indicating whether the <see cref="PrintController"/> is used for print preview.</summary>
    public virtual bool IsPreview => false;

    public virtual void OnStartPrint(PrintDocument document, PrintEventArgs e)
    {
    }

    public virtual Graphics? OnStartPage(PrintDocument document, PrintPageEventArgs e) => null;

    public virtual void OnEndPage(PrintDocument document, PrintPageEventArgs e)
    {
    }

    public virtual void OnEndPrint(PrintDocument document, PrintEventArgs e)
    {
    }

    internal void Print(PrintDocument document)
    {
        PrintAction action;
        if (IsPreview)
        {
            action = PrintAction.PrintToPreview;
        }
        else if (document.PrinterSettings.PrintToFile)
        {
            action = PrintAction.PrintToFile;
        }
        else
        {
            action = PrintAction.PrintToPrinter;
        }

        var startEvent = new PrintEventArgs(action);
        document.OnBeginPrint(startEvent);
        if (startEvent.Cancel)
        {
            document.OnEndPrint(startEvent);
            return;
        }

        OnStartPrint(document, startEvent);
        try
        {
            bool morePages;
            do
            {
                var pageSettings = (PageSettings)document.DefaultPageSettings.Clone();
                var queryEvent = new QueryPageSettingsEventArgs(pageSettings);
                document.OnQueryPageSettings(queryEvent);
                if (queryEvent.Cancel)
                {
                    break;
                }

                pageSettings = queryEvent.PageSettings;
                Rectangle pageBounds = pageSettings.Bounds;
                Margins m = pageSettings.Margins;
                var marginBounds = new Rectangle(
                    m.Left,
                    m.Top,
                    Math.Max(0, pageBounds.Width - m.Left - m.Right),
                    Math.Max(0, pageBounds.Height - m.Top - m.Bottom));

                var pageEvent = new PrintPageEventArgs(null, marginBounds, pageBounds, pageSettings);
                Graphics? graphics = OnStartPage(document, pageEvent);
                pageEvent.Graphics = graphics;
                try
                {
                    document.OnPrintPage(pageEvent);
                    OnEndPage(document, pageEvent);
                }
                finally
                {
                    graphics?.Dispose();
                }

                morePages = pageEvent.HasMorePages && !pageEvent.Cancel;
            }
            while (morePages);
        }
        finally
        {
            var endEvent = new PrintEventArgs(action);
            OnEndPrint(document, endEvent);
            document.OnEndPrint(endEvent);
        }
    }
}
