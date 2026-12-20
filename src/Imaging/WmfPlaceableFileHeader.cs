namespace System.Drawing.Imaging;

/// <summary>
/// Defines a placeable metafile. Not inheritable.
/// </summary>
public sealed class WmfPlaceableFileHeader
{
    private const int DefaultPlaceableKey = unchecked((int)0x9AC6CDD7);

    /// <summary>Initializes a new instance of the <see cref="WmfPlaceableFileHeader"/> class.</summary>
    public WmfPlaceableFileHeader()
    {
        Key = DefaultPlaceableKey;
    }

    public int Key { get; set; }
    public short Hmf { get; set; }
    public short BboxLeft { get; set; }
    public short BboxTop { get; set; }
    public short BboxRight { get; set; }
    public short BboxBottom { get; set; }
    public short Inch { get; set; }
    public int Reserved { get; set; }
    public short Checksum { get; set; }
}
