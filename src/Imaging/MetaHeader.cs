namespace System.Drawing.Imaging;

/// <summary>
/// Contains information about a windows-format (WMF) metafile.
/// </summary>
public sealed class MetaHeader
{
    /// <summary>Initializes a new instance of the <see cref="MetaHeader"/> class.</summary>
    public MetaHeader()
    {
    }

    public short Type { get; set; }
    public short HeaderSize { get; set; }
    public short Version { get; set; }
    public int Size { get; set; }
    public short NoObjects { get; set; }
    public int MaxRecord { get; set; }
    public short NoParameters { get; set; }
}
