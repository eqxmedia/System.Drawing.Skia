namespace System.Drawing.Text;

/// <summary>
/// Provides a base class for installed and private font collections.
/// </summary>
public abstract class FontCollection : IDisposable
{
    private bool _disposed;

    private protected FontCollection()
    {
    }

    /// <summary>
    /// Gets the array of <see cref="FontFamily"/> objects associated with this <see cref="FontCollection"/>.
    /// </summary>
    public FontFamily[] Families
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return GetFamiliesCore();
        }
    }

    internal abstract FontFamily[] GetFamiliesCore();

    /// <summary>
    /// Releases all resources used by this <see cref="FontCollection"/>.
    /// </summary>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Releases the unmanaged resources used by the <see cref="FontCollection"/> and optionally releases the managed resources.
    /// </summary>
    protected virtual void Dispose(bool disposing)
    {
        _disposed = true;
    }

    /// <summary>
    /// Allows an object to try to free resources and perform other cleanup operations before it is reclaimed by garbage collection.
    /// </summary>
    ~FontCollection() => Dispose(false);
}
