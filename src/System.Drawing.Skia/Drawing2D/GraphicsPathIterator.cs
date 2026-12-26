using System.Drawing.Internals;

namespace System.Drawing.Drawing2D;

/// <summary>
/// Provides the ability to iterate through subpaths in a <see cref="GraphicsPath"/> and test the types of shapes contained in each subpath. This class cannot be inherited.
/// </summary>
public sealed class GraphicsPathIterator : MarshalByRefObject, IDisposable
{
    private readonly PointF[] _points;
    private readonly byte[] _types;
    private int _subpathPos;
    private int _pathTypePos;
    private int _markerPos;
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="GraphicsPathIterator"/> class with the specified <see cref="GraphicsPath"/> object.</summary>
    public GraphicsPathIterator(GraphicsPath? path)
    {
        if (path is null || path.PointCount == 0)
        {
            _points = [];
            _types = [];
        }
        else
        {
            _points = path.PathPoints;
            _types = path.PathTypes;
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>Gets the number of points in the path.</summary>
    public int Count
    {
        get
        {
            ThrowIfDisposed();
            return _points.Length;
        }
    }

    /// <summary>Gets the number of subpaths in the path.</summary>
    public int SubpathCount
    {
        get
        {
            ThrowIfDisposed();
            int count = 0;
            for (int i = 0; i < _types.Length; i++)
            {
                if ((_types[i] & PathGeometryHelper.TypeMask) == PathGeometryHelper.TypeStart)
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// <summary>Moves the <see cref="GraphicsPathIterator"/> to the next subpath in the path.</summary>
    public int NextSubpath(out int startIndex, out int endIndex, out bool isClosed)
    {
        ThrowIfDisposed();
        if (_subpathPos >= _points.Length)
        {
            startIndex = 0;
            endIndex = 0;
            isClosed = false;
            return 0;
        }

        startIndex = _subpathPos;
        int end = startIndex;
        while (end + 1 < _types.Length &&
               (_types[end + 1] & PathGeometryHelper.TypeMask) != PathGeometryHelper.TypeStart)
        {
            end++;
        }

        endIndex = end;
        isClosed = (_types[end] & PathGeometryHelper.FlagCloseSubpath) != 0;
        _subpathPos = end + 1;
        return endIndex - startIndex + 1;
    }

    /// <summary>Gets the next figure (subpath) from the associated path of this <see cref="GraphicsPathIterator"/>.</summary>
    public int NextSubpath(GraphicsPath path, out bool isClosed)
    {
        ArgumentNullException.ThrowIfNull(path);
        int count = NextSubpath(out int start, out _, out isClosed);
        path.Reset();
        if (count > 0)
        {
            using var sub = new GraphicsPath(_points.AsSpan(start, count), _types.AsSpan(start, count));
            path.AddPath(sub, connect: false);
        }

        return count;
    }

    /// <summary>Gets the starting index and the ending index of the next group of data points that all have the same type.</summary>
    public int NextPathType(out byte pathType, out int startIndex, out int endIndex)
    {
        ThrowIfDisposed();
        if (_pathTypePos >= _points.Length)
        {
            pathType = 0;
            startIndex = 0;
            endIndex = 0;
            return 0;
        }

        startIndex = _pathTypePos;
        int idx = startIndex;
        if ((_types[idx] & PathGeometryHelper.TypeMask) == PathGeometryHelper.TypeStart && idx + 1 < _types.Length)
        {
            idx++;
        }

        pathType = (byte)(_types[idx] & PathGeometryHelper.TypeMask);
        while (idx + 1 < _types.Length &&
               (_types[idx + 1] & PathGeometryHelper.TypeMask) == pathType)
        {
            idx++;
        }

        endIndex = idx;
        _pathTypePos = endIndex + 1;
        return endIndex - startIndex + 1;
    }

    /// <summary>Increments the <see cref="GraphicsPathIterator"/> to the next marker in the path and returns the start and stop indexes by way of the [out] parameters.</summary>
    public int NextMarker(out int startIndex, out int endIndex)
    {
        ThrowIfDisposed();
        if (_markerPos >= _points.Length)
        {
            startIndex = 0;
            endIndex = 0;
            return 0;
        }

        startIndex = _markerPos;
        int end = startIndex;
        while (end < _types.Length - 1 && (_types[end] & PathGeometryHelper.FlagMarker) == 0)
        {
            end++;
        }

        endIndex = end;
        _markerPos = end + 1;
        return endIndex - startIndex + 1;
    }

    /// <summary>This <see cref="GraphicsPathIterator"/> object has a <see cref="GraphicsPath"/> object associated with it. The <see cref="NextMarker(GraphicsPath)"/> method increments the associated <see cref="GraphicsPath"/> to the next marker in its path and copies all the points contained between the current marker and the next marker (or end of path) to a second <see cref="GraphicsPath"/> object passed in to the parameter.</summary>
    public int NextMarker(GraphicsPath path)
    {
        ArgumentNullException.ThrowIfNull(path);
        int count = NextMarker(out int start, out _);
        path.Reset();
        if (count > 0)
        {
            using var sub = new GraphicsPath(_points.AsSpan(start, count), _types.AsSpan(start, count));
            path.AddPath(sub, connect: false);
        }

        return count;
    }

    /// <summary>Indicates whether the path associated with this <see cref="GraphicsPathIterator"/> contains a curve.</summary>
    public bool HasCurve()
    {
        ThrowIfDisposed();
        for (int i = 0; i < _types.Length; i++)
        {
            if ((_types[i] & PathGeometryHelper.TypeMask) == PathGeometryHelper.TypeBezier)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Rewinds this <see cref="GraphicsPathIterator"/> to the beginning of its associated path.</summary>
    public void Rewind()
    {
        ThrowIfDisposed();
        _subpathPos = 0;
        _pathTypePos = 0;
        _markerPos = 0;
    }

    /// <summary>Copies the <see cref="GraphicsPath.PathPoints"/> property and <see cref="GraphicsPath.PathTypes"/> property arrays of the associated <see cref="GraphicsPath"/> into the two specified arrays.</summary>
    public int Enumerate(ref PointF[] points, ref byte[] types)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(types);
        return Enumerate(points.AsSpan(), types.AsSpan());
    }

    /// <summary>Copies the <see cref="GraphicsPath.PathPoints"/> property and <see cref="GraphicsPath.PathTypes"/> property spans of the associated <see cref="GraphicsPath"/> into the two specified spans.</summary>
    public int Enumerate(Span<PointF> points, Span<byte> types)
    {
        ThrowIfDisposed();
        int count = Math.Min(_points.Length, Math.Min(points.Length, types.Length));
        _points.AsSpan(0, count).CopyTo(points);
        _types.AsSpan(0, count).CopyTo(types);
        return count;
    }

    /// <summary>Copies the <see cref="GraphicsPath.PathPoints"/> property and <see cref="GraphicsPath.PathTypes"/> property arrays of the associated <see cref="GraphicsPath"/> into the two specified arrays.</summary>
    public int CopyData(ref PointF[] points, ref byte[] types, int startIndex, int endIndex)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(types);
        return CopyData(points.AsSpan(), types.AsSpan(), startIndex, endIndex);
    }

    /// <summary>Copies a range of points and types from the associated <see cref="GraphicsPath"/> into the specified spans.</summary>
    public int CopyData(Span<PointF> points, Span<byte> types, int startIndex, int endIndex)
    {
        ThrowIfDisposed();
        if (startIndex < 0 || endIndex < startIndex || endIndex >= _points.Length)
        {
            return 0;
        }

        int count = Math.Min(endIndex - startIndex + 1, Math.Min(points.Length, types.Length));
        _points.AsSpan(startIndex, count).CopyTo(points);
        _types.AsSpan(startIndex, count).CopyTo(types);
        return count;
    }

    /// <summary>Releases all resources used by this <see cref="GraphicsPathIterator"/> object.</summary>
    public void Dispose()
    {
        _disposed = true;
        GC.SuppressFinalize(this);
    }

    /// <summary>Allows an object to try to free resources before it is reclaimed by garbage collection.</summary>
    ~GraphicsPathIterator() => _disposed = true;

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
}
