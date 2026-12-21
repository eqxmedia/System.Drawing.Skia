namespace System.Drawing.Drawing2D;

/// <summary>
/// Encapsulates the data that makes up a <see cref="Region"/> object. This class cannot be inherited.
/// </summary>
public sealed class RegionData
{
    internal RegionData(byte[] data)
    {
        Data = data;
    }

    /// <summary>Gets or sets an array of bytes that specify the <see cref="Region"/>.</summary>
    public byte[]? Data { get; set; }
}
