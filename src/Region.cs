using System.Drawing.Drawing2D;
using SkiaSharp;

namespace System.Drawing;

/// <summary>
/// Describes the interior of a graphics shape composed of rectangles and paths. This class cannot be inherited.
/// </summary>
public sealed class Region : MarshalByRefObject, IDisposable
{
    private const int InfiniteBound = 4_194_304;
    private const int RegionDataHeaderMagic = 0x52474E31; // "RGN1"

    private readonly SKRegion _region;
    private bool _isInfinite;
    private bool _disposed;

    /// <summary>Initializes a new <see cref="Region"/>.</summary>
    public Region()
    {
        _region = new SKRegion();
        _isInfinite = true;
    }

    /// <summary>Initializes a new <see cref="Region"/> from the specified <see cref="RectangleF"/> structure.</summary>
    public Region(RectangleF rect)
    {
        _region = new SKRegion(ToSKRectI(rect));
        _isInfinite = false;
    }

    /// <summary>Initializes a new <see cref="Region"/> from the specified <see cref="Rectangle"/> structure.</summary>
    public Region(Rectangle rect)
    {
        _region = new SKRegion(new SKRectI(rect.Left, rect.Top, rect.Right, rect.Bottom));
        _isInfinite = false;
    }

    /// <summary>Initializes a new <see cref="Region"/> with the specified <see cref="GraphicsPath"/>.</summary>
    public Region(GraphicsPath path)
    {
        ArgumentNullException.ThrowIfNull(path);
        _region = new SKRegion();
        SKPath skPath = path.GetSKPath();
        SKRect bounds = skPath.TightBounds;
        var clip = new SKRegion(new SKRectI(
            (int)MathF.Floor(bounds.Left) - 1,
            (int)MathF.Floor(bounds.Top) - 1,
            (int)MathF.Ceiling(bounds.Right) + 1,
            (int)MathF.Ceiling(bounds.Bottom) + 1));
        _region.SetPath(skPath, clip);
        clip.Dispose();
        _isInfinite = false;
    }

    /// <summary>Initializes a new <see cref="Region"/> from the specified data.</summary>
    public Region(RegionData rgnData)
    {
        ArgumentNullException.ThrowIfNull(rgnData);
        _region = new SKRegion();
        if (rgnData.Data is { Length: >= 8 })
        {
            using var ms = new MemoryStream(rgnData.Data);
            using var br = new BinaryReader(ms);
            int magic = br.ReadInt32();
            if (magic == RegionDataHeaderMagic)
            {
                _isInfinite = br.ReadBoolean();
                int count = br.ReadInt32();
                for (int i = 0; i < count && ms.Position + 16 <= ms.Length; i++)
                {
                    int l = br.ReadInt32();
                    int t = br.ReadInt32();
                    int r = br.ReadInt32();
                    int b = br.ReadInt32();
                    _region.Op(new SKRectI(l, t, r, b), SKRegionOperation.Union);
                }
            }
        }
    }

    private Region(SKRegion region, bool isInfinite)
    {
        _region = region;
        _isInfinite = isInfinite;
    }

    public static Region FromHrgn(IntPtr hrgn) => new();

    public Region Clone()
    {
        ThrowIfDisposed();
        return new Region(new SKRegion(_region), _isInfinite);
    }

    public void ReleaseHrgn(IntPtr regionHandle)
    {
    }

    public void MakeInfinite()
    {
        ThrowIfDisposed();
        _region.SetEmpty();
        _isInfinite = true;
    }

    public void MakeEmpty()
    {
        ThrowIfDisposed();
        _region.SetEmpty();
        _isInfinite = false;
    }

    public void Intersect(RectangleF rect) => ApplyOp(ToSKRectI(rect), SKRegionOperation.Intersect);
    public void Intersect(Rectangle rect) => ApplyOp(new SKRectI(rect.Left, rect.Top, rect.Right, rect.Bottom), SKRegionOperation.Intersect);
    public void Intersect(GraphicsPath path)
    {
        using var other = new Region(path);
        Intersect(other);
    }

    public void Intersect(Region region)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(region);
        region.ThrowIfDisposed();
        if (region._isInfinite)
        {
            return;
        }

        if (_isInfinite)
        {
            _region.SetRegion(region._region);
            _isInfinite = false;
            return;
        }

        _region.Op(region._region, SKRegionOperation.Intersect);
    }

    public void Union(RectangleF rect) => ApplyOp(ToSKRectI(rect), SKRegionOperation.Union);
    public void Union(Rectangle rect) => ApplyOp(new SKRectI(rect.Left, rect.Top, rect.Right, rect.Bottom), SKRegionOperation.Union);
    public void Union(GraphicsPath path)
    {
        using var other = new Region(path);
        Union(other);
    }

    public void Union(Region region)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(region);
        region.ThrowIfDisposed();
        if (_isInfinite)
        {
            return;
        }

        if (region._isInfinite)
        {
            MakeInfinite();
            return;
        }

        _region.Op(region._region, SKRegionOperation.Union);
    }

    public void Xor(RectangleF rect) => ApplyOp(ToSKRectI(rect), SKRegionOperation.XOR);
    public void Xor(Rectangle rect) => ApplyOp(new SKRectI(rect.Left, rect.Top, rect.Right, rect.Bottom), SKRegionOperation.XOR);
    public void Xor(GraphicsPath path)
    {
        using var other = new Region(path);
        Xor(other);
    }

    public void Xor(Region region)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(region);
        region.ThrowIfDisposed();
        MaterializeIfInfinite();
        using SKRegion otherMat = region.CreateMaterializedRegion();
        _region.Op(otherMat, SKRegionOperation.XOR);
    }

    public void Exclude(RectangleF rect) => ApplyOp(ToSKRectI(rect), SKRegionOperation.Difference);
    public void Exclude(Rectangle rect) => ApplyOp(new SKRectI(rect.Left, rect.Top, rect.Right, rect.Bottom), SKRegionOperation.Difference);
    public void Exclude(GraphicsPath path)
    {
        using var other = new Region(path);
        Exclude(other);
    }

    public void Exclude(Region region)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(region);
        region.ThrowIfDisposed();
        if (region._isInfinite)
        {
            MakeEmpty();
            return;
        }

        MaterializeIfInfinite();
        _region.Op(region._region, SKRegionOperation.Difference);
    }

    public void Complement(RectangleF rect) => ApplyOp(ToSKRectI(rect), SKRegionOperation.ReverseDifference);
    public void Complement(Rectangle rect) => ApplyOp(new SKRectI(rect.Left, rect.Top, rect.Right, rect.Bottom), SKRegionOperation.ReverseDifference);
    public void Complement(GraphicsPath path)
    {
        using var other = new Region(path);
        Complement(other);
    }

    public void Complement(Region region)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(region);
        region.ThrowIfDisposed();
        if (_isInfinite)
        {
            MakeEmpty();
            return;
        }

        using SKRegion otherMat = region.CreateMaterializedRegion();
        _region.Op(otherMat, SKRegionOperation.ReverseDifference);
    }

    public void Translate(float dx, float dy) => Translate((int)MathF.Round(dx), (int)MathF.Round(dy));

    public void Translate(int dx, int dy)
    {
        ThrowIfDisposed();
        if (!_isInfinite)
        {
            _region.Translate(dx, dy);
        }
    }

    public void Transform(Matrix matrix)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(matrix);
        if (_isInfinite || _region.IsEmpty)
        {
            return;
        }

        using SKPath path = _region.GetBoundaryPath();
        path.Transform(matrix.ToSKMatrix());
        SKRect b = path.TightBounds;
        using var clip = new SKRegion(new SKRectI(
            (int)MathF.Floor(b.Left) - 1,
            (int)MathF.Floor(b.Top) - 1,
            (int)MathF.Ceiling(b.Right) + 1,
            (int)MathF.Ceiling(b.Bottom) + 1));
        _region.SetPath(path, clip);
    }

    public RectangleF GetBounds(Graphics g)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(g);
        if (_isInfinite)
        {
            return new RectangleF(-InfiniteBound, -InfiniteBound, InfiniteBound * 2f, InfiniteBound * 2f);
        }

        if (_region.IsEmpty)
        {
            return RectangleF.Empty;
        }

        SKRectI b = _region.Bounds;
        return new RectangleF(b.Left, b.Top, b.Width, b.Height);
    }

    public IntPtr GetHrgn(Graphics g)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(g);
        return IntPtr.Zero;
    }

    public bool IsEmpty(Graphics g)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(g);
        return !_isInfinite && _region.IsEmpty;
    }

    public bool IsInfinite(Graphics g)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(g);
        return _isInfinite;
    }

    public bool Equals(Region region, Graphics g)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(region);
        ArgumentNullException.ThrowIfNull(g);
        region.ThrowIfDisposed();
        if (_isInfinite != region._isInfinite)
        {
            return false;
        }

        if (_isInfinite)
        {
            return true;
        }

        using var diff = new SKRegion(_region);
        diff.Op(region._region, SKRegionOperation.XOR);
        return diff.IsEmpty;
    }

    public RegionData GetRegionData()
    {
        ThrowIfDisposed();
        List<SKRectI> rects = CollectRectangles();
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        bw.Write(RegionDataHeaderMagic);
        bw.Write(_isInfinite);
        bw.Write(rects.Count);
        foreach (SKRectI r in rects)
        {
            bw.Write(r.Left);
            bw.Write(r.Top);
            bw.Write(r.Right);
            bw.Write(r.Bottom);
        }

        return new RegionData(ms.ToArray());
    }

    public bool IsVisible(float x, float y) => IsVisible(x, y, null);
    public bool IsVisible(PointF point) => IsVisible(point.X, point.Y, null);

    public bool IsVisible(float x, float y, Graphics? g)
    {
        ThrowIfDisposed();
        return _isInfinite || _region.Contains((int)MathF.Floor(x), (int)MathF.Floor(y));
    }

    public bool IsVisible(PointF point, Graphics? g) => IsVisible(point.X, point.Y, g);
    public bool IsVisible(float x, float y, float width, float height) => IsVisible(new RectangleF(x, y, width, height), null);
    public bool IsVisible(RectangleF rect) => IsVisible(rect, null);

    public bool IsVisible(float x, float y, float width, float height, Graphics? g)
        => IsVisible(new RectangleF(x, y, width, height), g);

    public bool IsVisible(RectangleF rect, Graphics? g)
    {
        ThrowIfDisposed();
        return _isInfinite || _region.Intersects(ToSKRectI(rect));
    }

    public bool IsVisible(int x, int y, Graphics? g) => IsVisible((float)x, y, g);
    public bool IsVisible(Point point) => IsVisible((float)point.X, point.Y, null);
    public bool IsVisible(Point point, Graphics? g) => IsVisible((float)point.X, point.Y, g);
    public bool IsVisible(int x, int y, int width, int height) => IsVisible(new RectangleF(x, y, width, height), null);
    public bool IsVisible(Rectangle rect) => IsVisible((RectangleF)rect, null);
    public bool IsVisible(int x, int y, int width, int height, Graphics? g) => IsVisible(new RectangleF(x, y, width, height), g);
    public bool IsVisible(Rectangle rect, Graphics? g) => IsVisible((RectangleF)rect, g);

    public RectangleF[] GetRegionScans(Matrix matrix)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(matrix);
        if (_isInfinite)
        {
            return [new RectangleF(-InfiniteBound, -InfiniteBound, InfiniteBound * 2f, InfiniteBound * 2f)];
        }

        List<SKRectI> rects = CollectRectangles();
        var result = new RectangleF[rects.Count];
        for (int i = 0; i < rects.Count; i++)
        {
            SKRectI r = rects[i];
            PointF[] corners = [new(r.Left, r.Top), new(r.Right, r.Bottom)];
            matrix.TransformPoints(corners);
            float x = MathF.Min(corners[0].X, corners[1].X);
            float y = MathF.Min(corners[0].Y, corners[1].Y);
            result[i] = new RectangleF(x, y, MathF.Abs(corners[1].X - corners[0].X), MathF.Abs(corners[1].Y - corners[0].Y));
        }

        return result;
    }

    internal SKRegion NativeRegion => _region;
    internal bool IsInfiniteRegion => _isInfinite;

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            _region.Dispose();
        }

        GC.SuppressFinalize(this);
    }

    ~Region() => Dispose();

    private void ApplyOp(SKRectI rect, SKRegionOperation op)
    {
        ThrowIfDisposed();
        if (_isInfinite)
        {
            if (op == SKRegionOperation.Union)
            {
                return;
            }

            if (op == SKRegionOperation.Intersect)
            {
                _region.SetRect(rect);
                _isInfinite = false;
                return;
            }

            MaterializeIfInfinite();
        }

        _region.Op(rect, op);
    }

    private void MaterializeIfInfinite()
    {
        if (_isInfinite)
        {
            _region.SetRect(new SKRectI(-InfiniteBound, -InfiniteBound, InfiniteBound, InfiniteBound));
            _isInfinite = false;
        }
    }

    private SKRegion CreateMaterializedRegion()
        => _isInfinite
            ? new SKRegion(new SKRectI(-InfiniteBound, -InfiniteBound, InfiniteBound, InfiniteBound))
            : new SKRegion(_region);

    private List<SKRectI> CollectRectangles()
    {
        var list = new List<SKRectI>();
        if (_region.IsEmpty)
        {
            return list;
        }

        using SKRegion.RectIterator iter = _region.CreateRectIterator();
        while (iter.Next(out SKRectI rect))
        {
            list.Add(rect);
        }

        return list;
    }

    private static SKRectI ToSKRectI(RectangleF rect)
        => new(
            (int)MathF.Floor(rect.Left),
            (int)MathF.Floor(rect.Top),
            (int)MathF.Ceiling(rect.Right),
            (int)MathF.Ceiling(rect.Bottom));

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
}
