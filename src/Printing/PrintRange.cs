namespace System.Drawing.Printing;

/// <summary>Specifies the part of the document to print.</summary>
public enum PrintRange
{
    AllPages = 0,
    SomePages = 2,
    Selection = 1,
    CurrentPage = 4194304,
}
