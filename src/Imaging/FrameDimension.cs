namespace System.Drawing.Imaging;

/// <summary>
/// Provides properties that get the frame dimensions of an image. Not inheritable.
/// </summary>
public sealed class FrameDimension
{
    private static readonly FrameDimension s_time = new(new Guid("{6aedbd6d-3fb5-418a-83a6-7f45229dc872}"));
    private static readonly FrameDimension s_resolution = new(new Guid("{84236f7b-3bd3-428f-8dab-4ea1439ca315}"));
    private static readonly FrameDimension s_page = new(new Guid("{7462dc86-6180-4c7e-8e3f-ee7333a7a483}"));

    /// <summary>Initializes a new instance of the <see cref="FrameDimension"/> class using the specified <see cref="Guid"/> structure.</summary>
    public FrameDimension(Guid guid)
    {
        Guid = guid;
    }

    /// <summary>Gets a globally unique identifier (GUID) that represents this <see cref="FrameDimension"/> object.</summary>
    public Guid Guid { get; }

    /// <summary>Gets the time dimension.</summary>
    public static FrameDimension Time => s_time;

    /// <summary>Gets the resolution dimension.</summary>
    public static FrameDimension Resolution => s_resolution;

    /// <summary>Gets the page dimension.</summary>
    public static FrameDimension Page => s_page;

    /// <inheritdoc/>
    public override bool Equals(object? o) => o is FrameDimension other && Guid == other.Guid;

    /// <inheritdoc/>
    public override int GetHashCode() => Guid.GetHashCode();

    /// <inheritdoc/>
    public override string ToString()
    {
        if (Equals(s_time))
        {
            return "Time";
        }

        if (Equals(s_resolution))
        {
            return "Resolution";
        }

        if (Equals(s_page))
        {
            return "Page";
        }

        return $"[FrameDimension: {Guid}]";
    }
}
