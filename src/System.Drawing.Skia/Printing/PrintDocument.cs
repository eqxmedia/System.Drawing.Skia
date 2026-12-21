using System.ComponentModel;

namespace System.Drawing.Printing;

/// <summary>
/// Defines a reusable object that sends output to a printer, when printing from a Windows Forms application.
/// </summary>
[DefaultProperty("DocumentName")]
[DefaultEvent("PrintPage")]
public class PrintDocument : Component
{
    private const string DefaultDocumentName = "document";

    private string _documentName = DefaultDocumentName;
    private PrintController? _printController;
    private PrinterSettings _printerSettings;
    private PageSettings _defaultPageSettings;

    /// <summary>Initializes a new instance of the <see cref="PrintDocument"/> class.</summary>
    public PrintDocument()
    {
        _printerSettings = new PrinterSettings();
        _defaultPageSettings = new PageSettings(_printerSettings);
    }

    public event PrintEventHandler? BeginPrint;
    public event PrintEventHandler? EndPrint;
    public event PrintPageEventHandler? PrintPage;
    public event QueryPageSettingsEventHandler? QueryPageSettings;

    public PageSettings DefaultPageSettings
    {
        get => _defaultPageSettings;
        set => _defaultPageSettings = value ?? new PageSettings();
    }

    public string DocumentName
    {
        get => _documentName;
        set => _documentName = value ?? string.Empty;
    }

    public bool OriginAtMargins { get; set; }

    public PrintController PrintController
    {
        get => _printController ??= new StandardPrintController();
        set => _printController = value;
    }

    public PrinterSettings PrinterSettings
    {
        get => _printerSettings;
        set
        {
            _printerSettings = value ?? new PrinterSettings();
            _defaultPageSettings.PrinterSettings = _printerSettings;
        }
    }

    protected internal virtual void OnBeginPrint(PrintEventArgs e) => BeginPrint?.Invoke(this, e);
    protected internal virtual void OnEndPrint(PrintEventArgs e) => EndPrint?.Invoke(this, e);
    protected internal virtual void OnPrintPage(PrintPageEventArgs e) => PrintPage?.Invoke(this, e);
    protected internal virtual void OnQueryPageSettings(QueryPageSettingsEventArgs e) => QueryPageSettings?.Invoke(this, e);

    /// <summary>Starts the document's printing process.</summary>
    public void Print() => PrintController.Print(this);

    /// <inheritdoc/>
    public override string ToString() => $"[PrintDocument {DocumentName}]";
}
