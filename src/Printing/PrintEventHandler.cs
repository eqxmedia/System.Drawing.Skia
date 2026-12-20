namespace System.Drawing.Printing;

/// <summary>Represents the method that will handle the <see cref="PrintDocument.BeginPrint"/> and <see cref="PrintDocument.EndPrint"/> events of a <see cref="PrintDocument"/>.</summary>
public delegate void PrintEventHandler(object sender, PrintEventArgs e);
