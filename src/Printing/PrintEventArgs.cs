using System.ComponentModel;

namespace System.Drawing.Printing;

/// <summary>
/// Provides data for the <see cref="PrintDocument.BeginPrint"/> and <see cref="PrintDocument.EndPrint"/> events.
/// </summary>
public class PrintEventArgs : CancelEventArgs
{
    /// <summary>Initializes a new instance of the <see cref="PrintEventArgs"/> class.</summary>
    public PrintEventArgs()
    {
    }

    internal PrintEventArgs(PrintAction action)
    {
        PrintAction = action;
    }

    /// <summary>Returns <see cref="PrintAction.PrintToFile"/> in all cases except when previewing or printing.</summary>
    public PrintAction PrintAction { get; }
}
