namespace System.Drawing.Imaging;

/// <summary>
/// Contains attributes of an associated <see cref="Metafile"/>. Not inheritable.
/// </summary>
public sealed class MetafileHeader
{
    internal MetafileHeader(
        MetafileType type = MetafileType.EmfPlusOnly,
        Rectangle bounds = default,
        float dpiX = SkiaExtensions.DefaultDpi,
        float dpiY = SkiaExtensions.DefaultDpi)
    {
        Type = type;
        Bounds = bounds;
        DpiX = dpiX;
        DpiY = dpiY;
        LogicalDpiX = (int)MathF.Round(dpiX);
        LogicalDpiY = (int)MathF.Round(dpiY);
        WmfHeader = new MetaHeader();
    }

    public MetafileType Type { get; }
    public int MetafileSize { get; internal set; }
    public int Version { get; internal set; }
    public float DpiX { get; }
    public float DpiY { get; }
    public Rectangle Bounds { get; }
    public MetaHeader WmfHeader { get; }
    public int EmfPlusHeaderSize { get; internal set; }
    public int LogicalDpiX { get; }
    public int LogicalDpiY { get; }

    public bool IsWmf() => Type is MetafileType.Wmf or MetafileType.WmfPlaceable;
    public bool IsWmfPlaceable() => Type == MetafileType.WmfPlaceable;
    public bool IsEmf() => Type == MetafileType.Emf;
    public bool IsEmfOrEmfPlus() => Type >= MetafileType.Emf;
    public bool IsEmfPlus() => Type >= MetafileType.EmfPlusOnly;
    public bool IsEmfPlusDual() => Type == MetafileType.EmfPlusDual;
    public bool IsEmfPlusOnly() => Type == MetafileType.EmfPlusOnly;
    public bool IsDisplay() => IsEmfPlus();
}
