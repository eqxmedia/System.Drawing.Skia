using System.Drawing.Drawing2D;
using System.Drawing.Internals;
using SkiaSharp;

namespace System.Drawing;

/// <summary>
/// Describes the interior of a graphics shape composed of rectangles and paths. This class cannot be inherited.
/// </summary>
public sealed class Region : MarshalByRefObject, IDisposable
{
    internal const float InfiniteBound = 4_194_304f;

    private const float MaterializedBound = 262_144f;
    private const int MaxRasterScanBound = 30_000;
    private const int LegacyRegionDataHeaderMagic = 0x52474E31; // "RGN1"
    private const int PathRegionDataHeaderMagic = 0x52474E32; // "RGN2"

    private SKPath? _path;
    private SKRect? _knownAxisAlignedRect;
    private bool _isInfinite;
    private bool _disposed;

    /// <summary>Initializes a new <see cref="Region"/>.</summary>
    public Region()
    {
        _isInfinite = true;
    }

    /// <summary>Initializes a new <see cref="Region"/> from the specified <see cref="RectangleF"/> structure.</summary>
    public Region(RectangleF rect)
    {
        _isInfinite = false;
        if (rect.Width > 0f && rect.Height > 0f)
        {
            _path = CreateRectPath(rect);
            _knownAxisAlignedRect = new SKRect(rect.Left, rect.Top, rect.Right, rect.Bottom);
        }
    }

    /// <summary>Initializes a new <see cref="Region"/> from the specified <see cref="Rectangle"/> structure.</summary>
    public Region(Rectangle rect)
        : this((RectangleF)rect)
    {
    }

    /// <summary>Initializes a new <see cref="Region"/> with the specified <see cref="GraphicsPath"/>.</summary>
    public Region(GraphicsPath path)
    {
        ArgumentNullException.ThrowIfNull(path);
        _isInfinite = false;
        SKPath skPath = path.GetSKPath();
        if (!skPath.IsEmpty)
        {
            _path = new SKPath(skPath);
        }
    }

    /// <summary>Initializes a new <see cref="Region"/> from the specified data.</summary>
    public Region(RegionData rgnData)
    {
        ArgumentNullException.ThrowIfNull(rgnData);
        if (rgnData.Data is not { Length: >= 5 })
        {
            return;
        }

        using var ms = new MemoryStream(rgnData.Data);
        using var br = new BinaryReader(ms);
        int magic = br.ReadInt32();
        if (magic == PathRegionDataHeaderMagic)
        {
            ReadPathRegionData(br, ms);
        }
        else if (magic == LegacyRegionDataHeaderMagic)
        {
            ReadLegacyRegionData(br, ms);
        }
    }

    private void ReadPathRegionData(BinaryReader br, MemoryStream ms)
    {
        _isInfinite = br.ReadBoolean();
        if (_isInfinite || ms.Length - ms.Position < 8)
        {
            return;
        }

        var fillType = (SKPathFillType)br.ReadInt32();
        int verbCount = br.ReadInt32();
        if (verbCount <= 0)
        {
            return;
        }

        var rebuilt = new SKPath { FillType = fillType };
        for (int i = 0; i < verbCount && ms.Position < ms.Length; i++)
        {
            ReadPathVerb(br, rebuilt);
        }

        if (!rebuilt.IsEmpty)
        {
            _path = rebuilt;
        }
        else
        {
            rebuilt.Dispose();
        }
    }

    private static void ReadPathVerb(BinaryReader br, SKPath rebuilt)
    {
        var verb = (SKPathVerb)br.ReadByte();
        switch (verb)
        {
            case SKPathVerb.Move:
                {
                    rebuilt.MoveTo(br.ReadSingle(), br.ReadSingle());
                    break;
                }

            case SKPathVerb.Line:
                {
                    rebuilt.LineTo(br.ReadSingle(), br.ReadSingle());
                    break;
                }

            case SKPathVerb.Quad:
                {
                    float x0 = br.ReadSingle();
                    float y0 = br.ReadSingle();
                    float x1 = br.ReadSingle();
                    float y1 = br.ReadSingle();
                    rebuilt.QuadTo(x0, y0, x1, y1);
                    break;
                }

            case SKPathVerb.Conic:
                {
                    float x0 = br.ReadSingle();
                    float y0 = br.ReadSingle();
                    float x1 = br.ReadSingle();
                    float y1 = br.ReadSingle();
                    float w = br.ReadSingle();
                    rebuilt.ConicTo(x0, y0, x1, y1, w);
                    break;
                }

            case SKPathVerb.Cubic:
                {
                    float x0 = br.ReadSingle();
                    float y0 = br.ReadSingle();
                    float x1 = br.ReadSingle();
                    float y1 = br.ReadSingle();
                    float x2 = br.ReadSingle();
                    float y2 = br.ReadSingle();
                    rebuilt.CubicTo(x0, y0, x1, y1, x2, y2);
                    break;
                }

            case SKPathVerb.Close:
                {
                    rebuilt.Close();
                    break;
                }
        }
    }

    private void ReadLegacyRegionData(BinaryReader br, MemoryStream ms)
    {
        _isInfinite = br.ReadBoolean();
        int count = br.ReadInt32();
        if (_isInfinite || count <= 0)
        {
            return;
        }

        for (int i = 0; i < count && ms.Position + 16 <= ms.Length; i++)
        {
            int l = br.ReadInt32();
            int t = br.ReadInt32();
            int r = br.ReadInt32();
            int b = br.ReadInt32();
            if (r > l && b > t)
            {
                Union(new RectangleF(l, t, r - l, b - t));
            }
        }
    }

    private Region(SKPath? path, bool isInfinite)
    {
        _path = path;
        _isInfinite = isInfinite;
    }

    internal bool IsInfiniteRegion => _isInfinite;

    internal bool IsEmptyRegion => !_isInfinite && (_path is null || _path.IsEmpty);

    internal SKPath? InternalPath => _path;

    internal SKRect? KnownAxisAlignedRect => _knownAxisAlignedRect;

    internal static Region FromSKPath(SKPath? path, bool takeOwnership)
    {
        if (path is null || path.IsEmpty)
        {
            if (takeOwnership)
            {
                path?.Dispose();
            }

            return new Region(path: null, isInfinite: false);
        }

        return new Region(takeOwnership ? path : new SKPath(path), isInfinite: false);
    }

    public static Region FromHrgn(IntPtr hrgn) => GdiHandleInterop.RegionFromHrgn(hrgn);

    public Region Clone()
    {
        ThrowIfDisposed();
        if (_isInfinite)
        {
            return new Region(path: null, isInfinite: true);
        }

        SKPath? cloned = _path is not null && !_path.IsEmpty ? new SKPath(_path) : null;
        return new Region(cloned, isInfinite: false)
        {
            _knownAxisAlignedRect = _knownAxisAlignedRect,
        };
    }

    public void ReleaseHrgn(IntPtr regionHandle)
    {
        ThrowIfDisposed();
        if (regionHandle == IntPtr.Zero)
        {
            throw new ArgumentNullException(nameof(regionHandle));
        }

        GdiHandleInterop.ReleaseHrgn(regionHandle);
    }

    public void MakeInfinite()
    {
        ThrowIfDisposed();
        _path?.Dispose();
        _path = null;
        _knownAxisAlignedRect = null;
        _isInfinite = true;
    }

    public void MakeEmpty()
    {
        ThrowIfDisposed();
        _path?.Dispose();
        _path = null;
        _knownAxisAlignedRect = null;
        _isInfinite = false;
    }

    public void Intersect(RectangleF rect)
    {
        ThrowIfDisposed();
        if (rect.Width <= 0f || rect.Height <= 0f)
        {
            MakeEmpty();
            return;
        }

        using SKPath rectPath = CreateRectPath(rect);
        IntersectWithFinitePath(rectPath);
    }

    public void Intersect(Rectangle rect) => Intersect((RectangleF)rect);

    public void Intersect(GraphicsPath path)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(path);
        SKPath skPath = path.GetSKPath();
        if (skPath.IsEmpty)
        {
            MakeEmpty();
            return;
        }

        IntersectWithFinitePath(skPath);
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

        if (region.IsEmptyRegion)
        {
            MakeEmpty();
            return;
        }

        IntersectWithFinitePath(region._path!);
    }

    public void Union(RectangleF rect)
    {
        ThrowIfDisposed();
        if (_isInfinite || rect.Width <= 0f || rect.Height <= 0f)
        {
            return;
        }

        using SKPath rectPath = CreateRectPath(rect);
        UnionWithFinitePath(rectPath);
    }

    public void Union(Rectangle rect) => Union((RectangleF)rect);

    public void Union(GraphicsPath path)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(path);
        if (_isInfinite)
        {
            return;
        }

        SKPath skPath = path.GetSKPath();
        if (skPath.IsEmpty)
        {
            return;
        }

        UnionWithFinitePath(skPath);
    }

    public void Union(Region region)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(region);
        region.ThrowIfDisposed();
        if (_isInfinite || region.IsEmptyRegion)
        {
            return;
        }

        if (region._isInfinite)
        {
            MakeInfinite();
            return;
        }

        UnionWithFinitePath(region._path!);
    }

    public void Xor(RectangleF rect)
    {
        ThrowIfDisposed();
        if (rect.Width <= 0f || rect.Height <= 0f)
        {
            return;
        }

        using SKPath rectPath = CreateRectPath(rect);
        XorWithFinitePath(rectPath);
    }

    public void Xor(Rectangle rect) => Xor((RectangleF)rect);

    public void Xor(GraphicsPath path)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(path);
        SKPath skPath = path.GetSKPath();
        if (skPath.IsEmpty)
        {
            return;
        }

        XorWithFinitePath(skPath);
    }

    public void Xor(Region region)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(region);
        region.ThrowIfDisposed();
        if (region.IsEmptyRegion)
        {
            return;
        }

        if (region._isInfinite)
        {
            if (_isInfinite)
            {
                MakeEmpty();
                return;
            }

            if (IsEmptyRegion)
            {
                MakeInfinite();
                return;
            }

            using SKPath inf = CreateMaterializedInfinitePath();
            _knownAxisAlignedRect = null;
            ApplyBinaryOp(inf, SKPathOp.Xor);
            return;
        }

        XorWithFinitePath(region._path!);
    }

    public void Exclude(RectangleF rect)
    {
        ThrowIfDisposed();
        if (rect.Width <= 0f || rect.Height <= 0f)
        {
            return;
        }

        using SKPath rectPath = CreateRectPath(rect);
        ExcludeFinitePath(rectPath);
    }

    public void Exclude(Rectangle rect) => Exclude((RectangleF)rect);

    public void Exclude(GraphicsPath path)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(path);
        SKPath skPath = path.GetSKPath();
        if (skPath.IsEmpty)
        {
            return;
        }

        ExcludeFinitePath(skPath);
    }

    public void Exclude(Region region)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(region);
        region.ThrowIfDisposed();
        if (region.IsEmptyRegion)
        {
            return;
        }

        if (region._isInfinite)
        {
            MakeEmpty();
            return;
        }

        ExcludeFinitePath(region._path!);
    }

    public void Complement(RectangleF rect)
    {
        ThrowIfDisposed();
        if (_isInfinite || rect.Width <= 0f || rect.Height <= 0f)
        {
            MakeEmpty();
            return;
        }

        using SKPath rectPath = CreateRectPath(rect);
        ComplementWithFinitePath(rectPath);
    }

    public void Complement(Rectangle rect) => Complement((RectangleF)rect);

    public void Complement(GraphicsPath path)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(path);
        SKPath skPath = path.GetSKPath();
        if (_isInfinite || skPath.IsEmpty)
        {
            MakeEmpty();
            return;
        }

        ComplementWithFinitePath(skPath);
    }

    public void Complement(Region region)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(region);
        region.ThrowIfDisposed();
        if (_isInfinite || region.IsEmptyRegion)
        {
            MakeEmpty();
            return;
        }

        if (region._isInfinite)
        {
            if (IsEmptyRegion)
            {
                MakeInfinite();
                return;
            }

            using SKPath inf = CreateMaterializedInfinitePath();
            _knownAxisAlignedRect = null;
            ApplyBinaryOp(inf, SKPathOp.ReverseDifference);
            return;
        }

        ComplementWithFinitePath(region._path!);
    }

    public void Translate(float dx, float dy)
    {
        ThrowIfDisposed();
        if (!_isInfinite && _path is not null && (dx != 0f && dx is not float.NaN || dy != 0f && dy is not float.NaN))
        {
            _path.Offset(dx, dy);
            if (_knownAxisAlignedRect is { } r)
            {
                _knownAxisAlignedRect = new SKRect(r.Left + dx, r.Top + dy, r.Right + dx, r.Bottom + dy);
            }
        }
    }

    public void Translate(int dx, int dy) => Translate((float)dx, dy);

    public void Transform(Matrix matrix)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(matrix);
        if (_isInfinite || IsEmptyRegion)
        {
            return;
        }

        _knownAxisAlignedRect = null;
        _path!.Transform(matrix.ToSKMatrix());
    }

    public RectangleF GetBounds(Graphics g)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(g);
        if (_isInfinite)
        {
            return new RectangleF(-InfiniteBound, -InfiniteBound, InfiniteBound * 2f, InfiniteBound * 2f);
        }

        if (IsEmptyRegion)
        {
            return RectangleF.Empty;
        }

        SKRect b = _path!.TightBounds;
        if (b.Width <= 0f || b.Height <= 0f)
        {
            return RectangleF.Empty;
        }

        return new RectangleF(b.Left, b.Top, b.Width, b.Height);
    }

    public IntPtr GetHrgn(Graphics g)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(g);
        return GdiHandleInterop.CreateHrgn(this, g);
    }

    public bool IsEmpty(Graphics g)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(g);
        if (_isInfinite)
        {
            return false;
        }

        if (_path is null || _path.IsEmpty)
        {
            return true;
        }

        SKRect b = _path.TightBounds;
        return b.Width <= 0f || b.Height <= 0f;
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
        if (ReferenceEquals(this, region))
        {
            return true;
        }

        if (_isInfinite != region._isInfinite)
        {
            return false;
        }

        if (_isInfinite)
        {
            return true;
        }

        bool thisEmpty = IsEmpty(g);
        bool otherEmpty = region.IsEmpty(g);
        if (thisEmpty != otherEmpty)
        {
            return false;
        }

        if (thisEmpty)
        {
            return true;
        }

        using SKPath? diff = _path!.Op(region._path!, SKPathOp.Xor);
        if (diff is null)
        {
            return false;
        }

        if (diff.IsEmpty)
        {
            return true;
        }

        SKRect b = diff.TightBounds;
        return b.Width <= 1e-4f || b.Height <= 1e-4f;
    }

    public RegionData GetRegionData()
    {
        ThrowIfDisposed();
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        bw.Write(PathRegionDataHeaderMagic);
        bw.Write(_isInfinite);
        if (!_isInfinite)
        {
            if (_path is null || _path.IsEmpty)
            {
                bw.Write((int)SKPathFillType.EvenOdd);
                bw.Write(0);
            }
            else
            {
                WritePathRegionData(bw, _path);
            }
        }

        return new RegionData(ms.ToArray());
    }

    private static void WritePathRegionData(BinaryWriter bw, SKPath path)
    {
        bw.Write((int)path.FillType);
        bw.Write(path.VerbCount);
        using SKPath.RawIterator iter = path.CreateRawIterator();
        var pts = new SKPoint[4];
        SKPathVerb verb;
        while ((verb = iter.Next(pts)) != SKPathVerb.Done)
        {
            WritePathVerb(bw, verb, pts, iter);
        }
    }

    private static void WritePathVerb(BinaryWriter bw, SKPathVerb verb, SKPoint[] pts, SKPath.RawIterator iter)
    {
        bw.Write((byte)verb);
        switch (verb)
        {
            case SKPathVerb.Move:
            case SKPathVerb.Line:
                {
                    SKPoint pt = pts[verb == SKPathVerb.Move ? 0 : 1];
                    bw.Write(pt.X);
                    bw.Write(pt.Y);
                    break;
                }

            case SKPathVerb.Quad:
                {
                    bw.Write(pts[1].X);
                    bw.Write(pts[1].Y);
                    bw.Write(pts[2].X);
                    bw.Write(pts[2].Y);
                    break;
                }

            case SKPathVerb.Conic:
                {
                    bw.Write(pts[1].X);
                    bw.Write(pts[1].Y);
                    bw.Write(pts[2].X);
                    bw.Write(pts[2].Y);
                    bw.Write(iter.ConicWeight());
                    break;
                }

            case SKPathVerb.Cubic:
                {
                    bw.Write(pts[1].X);
                    bw.Write(pts[1].Y);
                    bw.Write(pts[2].X);
                    bw.Write(pts[2].Y);
                    bw.Write(pts[3].X);
                    bw.Write(pts[3].Y);
                    break;
                }
        }
    }

    public bool IsVisible(float x, float y) => IsVisible(x, y, null);

    public bool IsVisible(PointF point) => IsVisible(point.X, point.Y, null);

    public bool IsVisible(float x, float y, Graphics? g)
    {
        ThrowIfDisposed();
        if (_isInfinite)
        {
            return true;
        }

        if (_path is null || _path.IsEmpty)
        {
            return false;
        }

        return _path.Contains(x, y);
    }

    public bool IsVisible(PointF point, Graphics? g) => IsVisible(point.X, point.Y, g);

    public bool IsVisible(float x, float y, float width, float height) => IsVisible(new RectangleF(x, y, width, height), null);

    public bool IsVisible(RectangleF rect) => IsVisible(rect, null);

    public bool IsVisible(float x, float y, float width, float height, Graphics? g)
        => IsVisible(new RectangleF(x, y, width, height), g);

    public bool IsVisible(RectangleF rect, Graphics? g)
    {
        ThrowIfDisposed();
        if (rect.Width <= 0f || rect.Height <= 0f)
        {
            return false;
        }

        if (_isInfinite)
        {
            return true;
        }

        if (_path is null || _path.IsEmpty)
        {
            return false;
        }

        var skRect = new SKRect(rect.Left, rect.Top, rect.Right, rect.Bottom);
        if (!_path.TightBounds.IntersectsWith(skRect))
        {
            return false;
        }

        if (TryExtractAxisAlignedRect(_path, out SKRect pathRect))
        {
            return skRect.Left < pathRect.Right
                && skRect.Right > pathRect.Left
                && skRect.Top < pathRect.Bottom
                && skRect.Bottom > pathRect.Top;
        }

        using SKPath rectPath = CreateRectPath(rect);
        using SKPath? inter = _path.Op(rectPath, SKPathOp.Intersect);
        if (inter is null || inter.IsEmpty)
        {
            return false;
        }

        SKRect b = inter.TightBounds;
        return b.Width > 0f && b.Height > 0f;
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

        if (_path is null || _path.IsEmpty)
        {
            return [];
        }

        using var transformed = new SKPath(_path);
        SKMatrix skMatrix = matrix.ToSKMatrix();
        if (!skMatrix.IsIdentity)
        {
            transformed.Transform(skMatrix);
        }

        if (TryExtractAxisAlignedRect(transformed, out SKRect singleRect))
        {
            if (singleRect.Width <= 0f || singleRect.Height <= 0f)
            {
                return [];
            }

            return [new RectangleF(singleRect.Left, singleRect.Top, singleRect.Width, singleRect.Height)];
        }

        SKRect bounds = transformed.TightBounds;
        if (bounds.Width <= 0f || bounds.Height <= 0f)
        {
            return [];
        }

        int clipL = Math.Clamp((int)MathF.Floor(bounds.Left) - 1, -MaxRasterScanBound, MaxRasterScanBound);
        int clipT = Math.Clamp((int)MathF.Floor(bounds.Top) - 1, -MaxRasterScanBound, MaxRasterScanBound);
        int clipR = Math.Clamp((int)MathF.Ceiling(bounds.Right) + 1, -MaxRasterScanBound, MaxRasterScanBound);
        int clipB = Math.Clamp((int)MathF.Ceiling(bounds.Bottom) + 1, -MaxRasterScanBound, MaxRasterScanBound);
        if (clipR <= clipL || clipB <= clipT)
        {
            return [];
        }

        using var skRegion = new SKRegion();
        using var clipRegion = new SKRegion(new SKRectI(clipL, clipT, clipR, clipB));
        skRegion.SetPath(transformed, clipRegion);
        if (skRegion.IsEmpty)
        {
            return [];
        }

        var scans = new List<RectangleF>();
        using SKRegion.RectIterator iter = skRegion.CreateRectIterator();
        while (iter.Next(out SKRectI r))
        {
            scans.Add(new RectangleF(r.Left, r.Top, r.Width, r.Height));
        }

        return scans.ToArray();
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            _path?.Dispose();
            _path = null;
        }

        GC.SuppressFinalize(this);
    }

    ~Region() => Dispose();

    internal static bool TryExtractAxisAlignedRect(SKPath path, out SKRect rect)
    {
        rect = default;
        if (path.PointCount is < 4 or > 5 || path.VerbCount is < 4 or > 6)
        {
            return false;
        }

        Span<SKPoint> vertices = stackalloc SKPoint[5];
        if (!TryCollectQuadVertices(path, vertices))
        {
            return false;
        }

        ReadOnlySpan<SKPoint> quad = vertices[..4];
        float minX = quad[0].X;
        float maxX = quad[0].X;
        float minY = quad[0].Y;
        float maxY = quad[0].Y;
        for (int i = 1; i < 4; i++)
        {
            minX = MathF.Min(minX, quad[i].X);
            maxX = MathF.Max(maxX, quad[i].X);
            minY = MathF.Min(minY, quad[i].Y);
            maxY = MathF.Max(maxY, quad[i].Y);
        }

        float width = maxX - minX;
        float height = maxY - minY;
        if (width <= 0f || height <= 0f || !AreEdgesAxisAligned(quad))
        {
            return false;
        }

        float area = ComputeQuadArea(quad);
        if (MathF.Abs(area - (width * height)) > MathF.Max(1e-2f, width * height * 1e-4f))
        {
            return false;
        }

        rect = new SKRect(minX, minY, maxX, maxY);
        return true;
    }

    private static bool TryCollectQuadVertices(SKPath path, Span<SKPoint> vertices)
    {
        using SKPath.RawIterator iter = path.CreateRawIterator();
        var verbPts = new SKPoint[4];
        int vCount = 0;
        int moveCount = 0;
        SKPathVerb verb;
        while ((verb = iter.Next(verbPts)) != SKPathVerb.Done)
        {
            switch (verb)
            {
                case SKPathVerb.Move:
                    {
                        moveCount++;
                        if (moveCount > 1 || vCount >= 5)
                        {
                            return false;
                        }

                        vertices[vCount++] = verbPts[0];
                        break;
                    }

                case SKPathVerb.Line:
                    {
                        if (vCount >= 5)
                        {
                            return false;
                        }

                        vertices[vCount++] = verbPts[1];
                        break;
                    }

                case SKPathVerb.Close:
                    {
                        break;
                    }

                default:
                    {
                        return false;
                    }
            }
        }

        if (vCount == 5)
        {
            if (MathF.Abs(vertices[4].X - vertices[0].X) > 1e-4f || MathF.Abs(vertices[4].Y - vertices[0].Y) > 1e-4f)
            {
                return false;
            }

            vCount = 4;
        }

        return vCount == 4;
    }

    private static bool AreEdgesAxisAligned(ReadOnlySpan<SKPoint> quad)
    {
        for (int i = 0; i < 4; i++)
        {
            SKPoint a = quad[i];
            SKPoint b = quad[(i + 1) & 3];
            bool horizontal = MathF.Abs(a.Y - b.Y) <= 1e-3f;
            bool vertical = MathF.Abs(a.X - b.X) <= 1e-3f;
            if (!horizontal && !vertical)
            {
                return false;
            }
        }

        return true;
    }

    private static float ComputeQuadArea(ReadOnlySpan<SKPoint> quad)
    {
        float twiceArea = 0f;
        for (int i = 0; i < 4; i++)
        {
            SKPoint a = quad[i];
            SKPoint b = quad[(i + 1) & 3];
            twiceArea += (a.X * b.Y) - (b.X * a.Y);
        }

        return MathF.Abs(twiceArea) * 0.5f;
    }

    private static SKPath CreateRectPath(RectangleF rect)
    {
        var path = new SKPath { FillType = SKPathFillType.EvenOdd };
        path.AddRect(new SKRect(rect.Left, rect.Top, rect.Right, rect.Bottom));
        return path;
    }

    private static SKPath CreateMaterializedInfinitePath()
    {
        var path = new SKPath { FillType = SKPathFillType.EvenOdd };
        path.AddRect(new SKRect(-MaterializedBound, -MaterializedBound, MaterializedBound, MaterializedBound));
        return path;
    }

    private void IntersectWithFinitePath(SKPath other)
    {
        _knownAxisAlignedRect = null;
        if (_isInfinite)
        {
            _isInfinite = false;
            _path = new SKPath(other);
            return;
        }

        if (_path is null || _path.IsEmpty)
        {
            return;
        }

        ApplyBinaryOp(other, SKPathOp.Intersect);
    }

    private void UnionWithFinitePath(SKPath other)
    {
        _knownAxisAlignedRect = null;
        if (_path is null || _path.IsEmpty)
        {
            _path?.Dispose();
            _path = new SKPath(other);
            return;
        }

        ApplyBinaryOp(other, SKPathOp.Union);
    }

    private void XorWithFinitePath(SKPath other)
    {
        _knownAxisAlignedRect = null;
        if (_isInfinite)
        {
            _path = CreateMaterializedInfinitePath();
            _isInfinite = false;
        }
        else if (_path is null || _path.IsEmpty)
        {
            _path?.Dispose();
            _path = new SKPath(other);
            return;
        }

        ApplyBinaryOp(other, SKPathOp.Xor);
    }

    private void ExcludeFinitePath(SKPath other)
    {
        _knownAxisAlignedRect = null;
        if (_isInfinite)
        {
            _path = CreateMaterializedInfinitePath();
            _isInfinite = false;
        }
        else if (_path is null || _path.IsEmpty)
        {
            return;
        }

        ApplyBinaryOp(other, SKPathOp.Difference);
    }

    private void ComplementWithFinitePath(SKPath other)
    {
        _knownAxisAlignedRect = null;
        if (_path is null || _path.IsEmpty)
        {
            _path?.Dispose();
            _path = new SKPath(other);
            return;
        }

        ApplyBinaryOp(other, SKPathOp.ReverseDifference);
    }

    private void ApplyBinaryOp(SKPath other, SKPathOp op)
    {
        SKPath? combined = _path!.Op(other, op);
        if (combined is null)
        {
            return;
        }

        _path.Dispose();
        if (combined.IsEmpty)
        {
            combined.Dispose();
            _path = null;
        }
        else
        {
            _path = combined;
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
}
