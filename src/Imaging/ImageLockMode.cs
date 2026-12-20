namespace System.Drawing.Imaging;

/// <summary>Specifies flags that are passed to the flags parameter of the <see cref="Bitmap"/> lock methods.</summary>
public enum ImageLockMode
{
    ReadOnly = 1,
    WriteOnly = 2,
    ReadWrite = 3,
    UserInputBuffer = 4,
}
