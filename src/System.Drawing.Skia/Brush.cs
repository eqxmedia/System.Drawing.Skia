using SkiaSharp;

namespace System.Drawing;

/// <summary>
/// Defines objects used to fill the interiors of graphical shapes such as rectangles, ellipses, pies, polygons, and paths.
/// </summary>
public abstract class Brush : MarshalByRefObject, ICloneable, IDisposable
{
    private bool _disposed;

    /// <summary>When overridden in a derived class, creates an exact copy of this <see cref="Brush"/>.</summary>
    public abstract object Clone();

    internal abstract SKPaint CreateSKPaint();

    internal virtual bool TryGetCachedShader(bool compensateHalfPixel, out SKShader? shader)
    {
        shader = null;
        return false;
    }

    internal virtual bool HasTranslucentColors => true;

    /// <summary>Allows an object to try to free resources and perform other cleanup operations before it is reclaimed by garbage collection.</summary>
    ~Brush() => Dispose(false);

    /// <summary>Releases all resources used by this <see cref="Brush"/> object.</summary>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Releases the unmanaged resources used by the <see cref="Brush"/> and optionally releases the managed resources.</summary>
    protected virtual void Dispose(bool disposing)
    {
        _disposed = true;
    }

    /// <summary>In a derived class, sets a reference to a GDI+ brush object.</summary>
    protected internal void SetNativeBrush(IntPtr brush)
    {
        // Intentionally empty: System.Drawing.Skia uses pure SkiaSharp brushes with no native GDI+ handle.
    }

    internal bool IsDisposed => _disposed;
}
