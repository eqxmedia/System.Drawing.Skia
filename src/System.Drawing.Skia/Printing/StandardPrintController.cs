using System.Drawing.Internals;

namespace System.Drawing.Printing;

/// <summary>
/// Specifies a print controller that sends information to a printer.
/// </summary>
public class StandardPrintController : PrintController
{
    private PrintJobSession? _session;

    /// <summary>Initializes a new instance of the <see cref="StandardPrintController"/> class.</summary>
    public StandardPrintController()
    {
    }

    /// <inheritdoc/>
    public override void OnStartPrint(PrintDocument document, PrintEventArgs e)
    {
        base.OnStartPrint(document, e);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(e);
        _session?.Dispose();
        _session = e.Cancel ? null : new PrintJobSession(document);
    }

    /// <inheritdoc/>
    public override Graphics OnStartPage(PrintDocument document, PrintPageEventArgs e)
    {
        base.OnStartPage(document, e);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(e);
        _session ??= new PrintJobSession(document);
        return _session.BeginPage(e);
    }

    /// <inheritdoc/>
    public override void OnEndPage(PrintDocument document, PrintPageEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        _session?.EndPage(e);
        base.OnEndPage(document, e);
    }

    /// <inheritdoc/>
    public override void OnEndPrint(PrintDocument document, PrintEventArgs e)
    {
        try
        {
            _session?.EndJob(e?.Cancel ?? false);
        }
        finally
        {
            _session?.Dispose();
            _session = null;
            base.OnEndPrint(document, e!);
        }
    }
}
