using System.Drawing.Printing;

namespace System.Drawing.Internals;

internal interface IPrintBackendSession : IDisposable
{
    Graphics BeginPage(PrintDocument document, PrintPageEventArgs e);

    void EndPage(PrintPageEventArgs e);

    void CompleteJob(bool cancelled);
}
