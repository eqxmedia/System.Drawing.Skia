using System.Drawing.Internals;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing.Drawing2D;

/// <summary>
/// Represents a series of connected lines and curves. This class cannot be inherited.
/// </summary>
public sealed class GraphicsPath : MarshalByRefObject, ICloneable, IDisposable
{
    private const float DefaultFlatness = 0.25f;

    private List<PointF> _points = [];
    private List<byte> _types = [];
    private FillMode _fillMode;
    private SKPath? _cachedSkPath;
    private bool _startNewFigure = true;
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="GraphicsPath"/> class with a <see cref="FillMode"/> value of <see cref="FillMode.Alternate"/>.</summary>
    public GraphicsPath()
        : this(FillMode.Alternate)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="GraphicsPath"/> class with the specified <see cref="FillMode"/> enumeration.</summary>
    public GraphicsPath(FillMode fillMode)
    {
        FillMode = fillMode;
    }

    /// <summary>Initializes a new instance of the <see cref="GraphicsPath"/> class with the specified points and types.</summary>
    public GraphicsPath(PointF[] pts, byte[] types)
        : this(pts, types, FillMode.Alternate)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="GraphicsPath"/> class with the specified points, types, and fill mode.</summary>
    public GraphicsPath(PointF[] pts, byte[] types, FillMode fillMode)
    {
        ArgumentNullException.ThrowIfNull(pts);
        ArgumentNullException.ThrowIfNull(types);
        InitializeFrom(pts.AsSpan(), types.AsSpan(), fillMode);
    }

    /// <summary>Initializes a new instance of the <see cref="GraphicsPath"/> class with the specified points, types, and fill mode.</summary>
    public GraphicsPath(ReadOnlySpan<PointF> pts, ReadOnlySpan<byte> types, FillMode fillMode = FillMode.Alternate)
    {
        InitializeFrom(pts, types, fillMode);
    }

    /// <summary>Initializes a new instance of the <see cref="GraphicsPath"/> class with the specified points and types.</summary>
    public GraphicsPath(Point[] pts, byte[] types)
        : this(pts, types, FillMode.Alternate)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="GraphicsPath"/> class with the specified points, types, and fill mode.</summary>
    public GraphicsPath(Point[] pts, byte[] types, FillMode fillMode)
    {
        ArgumentNullException.ThrowIfNull(pts);
        ArgumentNullException.ThrowIfNull(types);
        InitializeFrom(ToPointFArray(pts), types.AsSpan(), fillMode);
    }

    /// <summary>Initializes a new instance of the <see cref="GraphicsPath"/> class with the specified points, types, and fill mode.</summary>
    public GraphicsPath(ReadOnlySpan<Point> pts, ReadOnlySpan<byte> types, FillMode fillMode = FillMode.Alternate)
    {
        InitializeFrom(ToPointFArray(pts), types, fillMode);
    }

    /// <summary>Gets or sets a <see cref="Drawing2D.FillMode"/> enumeration that determines how the interiors of shapes in this <see cref="GraphicsPath"/> are filled.</summary>
    public FillMode FillMode
    {
        get => _fillMode;
        set
        {
            _fillMode = value;
            if (_cachedSkPath is not null)
            {
                _cachedSkPath.FillType = value == FillMode.Winding ? SKPathFillType.Winding : SKPathFillType.EvenOdd;
            }
        }
    }

    /// <summary>Gets a <see cref="Drawing2D.PathData"/> that encapsulates arrays of points and types for this <see cref="GraphicsPath"/>.</summary>
    public PathData PathData
    {
        get
        {
            ThrowIfDisposed();
            return new PathData
            {
                Points = [.. _points],
                Types = [.. _types],
            };
        }
    }

    /// <summary>Gets the number of elements in the <see cref="PathPoints"/> or the <see cref="PathTypes"/> array.</summary>
    public int PointCount
    {
        get
        {
            ThrowIfDisposed();
            return _points.Count;
        }
    }

    /// <summary>Gets the types of the corresponding points in the <see cref="PathPoints"/> array.</summary>
    public byte[] PathTypes
    {
        get
        {
            ThrowIfDisposed();
            return [.. _types];
        }
    }

    /// <summary>Gets the points in the path.</summary>
    public PointF[] PathPoints
    {
        get
        {
            ThrowIfDisposed();
            return [.. _points];
        }
    }

    internal ReadOnlySpan<PointF> PointsSpan
    {
        get
        {
            ThrowIfDisposed();
            return CollectionsMarshal.AsSpan(_points);
        }
    }

    internal ReadOnlySpan<byte> TypesSpan
    {
        get
        {
            ThrowIfDisposed();
            return CollectionsMarshal.AsSpan(_types);
        }
    }

    /// <summary>Creates an exact copy of this path.</summary>
    public object Clone()
    {
        ThrowIfDisposed();
        var clone = new GraphicsPath(FillMode);
        clone._points.AddRange(_points);
        clone._types.AddRange(_types);
        clone._startNewFigure = _startNewFigure;
        return clone;
    }

    /// <summary>Empties the <see cref="PathPoints"/> and <see cref="PathTypes"/> arrays and sets the <see cref="FillMode"/> to <see cref="FillMode.Alternate"/>.</summary>
    public void Reset()
    {
        ThrowIfDisposed();
        _points.Clear();
        _types.Clear();
        InvalidateCache();
        FillMode = FillMode.Alternate;
        _startNewFigure = true;
    }

    /// <summary>Starts a new figure without closing the current figure.</summary>
    public void StartFigure()
    {
        ThrowIfDisposed();
        _startNewFigure = true;
    }

    /// <summary>Closes the current figure and starts a new figure.</summary>
    public void CloseFigure()
    {
        ThrowIfDisposed();
        if (_types.Count > 0)
        {
            _types[^1] |= PathGeometryHelper.FlagCloseSubpath;
            InvalidateCache();
        }

        _startNewFigure = true;
    }

    /// <summary>Closes all open figures in this path and starts a new figure.</summary>
    public void CloseAllFigures()
    {
        ThrowIfDisposed();
        for (int i = 0; i < _types.Count; i++)
        {
            bool isEndOfSubpath = i == _types.Count - 1 || (_types[i + 1] & PathGeometryHelper.TypeMask) == PathGeometryHelper.TypeStart;
            if (isEndOfSubpath)
            {
                _types[i] |= PathGeometryHelper.FlagCloseSubpath;
            }
        }

        _startNewFigure = true;
        InvalidateCache();
    }

    /// <summary>Sets a marker on this <see cref="GraphicsPath"/>.</summary>
    public void SetMarkers()
    {
        ThrowIfDisposed();
        if (_types.Count > 0)
        {
            _types[^1] |= PathGeometryHelper.FlagMarker;
        }
    }

    /// <summary>Clears all markers from this path.</summary>
    public void ClearMarkers()
    {
        ThrowIfDisposed();
        for (int i = 0; i < _types.Count; i++)
        {
            _types[i] = (byte)(_types[i] & ~PathGeometryHelper.FlagMarker);
        }
    }

    /// <summary>Reverses the order of points in the <see cref="PathPoints"/> array of this <see cref="GraphicsPath"/>.</summary>
    public void Reverse()
    {
        ThrowIfDisposed();
        if (_points.Count <= 1)
        {
            return;
        }

        var revPoints = new List<PointF>(_points.Count);
        var revTypes = new List<byte>(_types.Count);

        // Reverse subpaths and points within each subpath.
        int end = _points.Count - 1;
        while (end >= 0)
        {
            int start = end;
            while (start > 0 && (_types[start] & PathGeometryHelper.TypeMask) != PathGeometryHelper.TypeStart)
            {
                start--;
            }

            bool closed = (_types[end] & PathGeometryHelper.FlagCloseSubpath) != 0;
            revPoints.Add(_points[end]);
            revTypes.Add(PathGeometryHelper.TypeStart);

            for (int i = end - 1; i >= start; i--)
            {
                byte segType = (byte)(_types[i + 1] & PathGeometryHelper.TypeMask);
                if (segType == PathGeometryHelper.TypeStart)
                {
                    segType = PathGeometryHelper.TypeLine;
                }

                revPoints.Add(_points[i]);
                revTypes.Add(segType);
            }

            if (closed)
            {
                revTypes[^1] |= PathGeometryHelper.FlagCloseSubpath;
            }

            end = start - 1;
        }

        _points = revPoints;
        _types = revTypes;
        InvalidateCache();
    }

    /// <summary>Gets the last point in the <see cref="PathPoints"/> array of this <see cref="GraphicsPath"/>.</summary>
    public PointF GetLastPoint()
    {
        ThrowIfDisposed();
        if (_points.Count == 0)
        {
            throw new ArgumentException("The path contains no points.");
        }

        return _points[^1];
    }

    /// <summary>Indicates whether the specified point is contained within this <see cref="GraphicsPath"/>.</summary>
    public bool IsVisible(float x, float y) => IsVisible(x, y, null);

    /// <summary>Indicates whether the specified point is contained within this <see cref="GraphicsPath"/>.</summary>
    public bool IsVisible(PointF point) => IsVisible(point.X, point.Y, null);

    /// <summary>Indicates whether the specified point is contained within this <see cref="GraphicsPath"/>.</summary>
    public bool IsVisible(float x, float y, Graphics? graphics)
    {
        ThrowIfDisposed();
        return GetSKPath().Contains(x, y);
    }

    /// <summary>Indicates whether the specified point is contained within this <see cref="GraphicsPath"/>.</summary>
    public bool IsVisible(PointF pt, Graphics? graphics) => IsVisible(pt.X, pt.Y, graphics);

    /// <summary>Indicates whether the specified point is contained within this <see cref="GraphicsPath"/>.</summary>
    public bool IsVisible(int x, int y) => IsVisible((float)x, y, null);

    /// <summary>Indicates whether the specified point is contained within this <see cref="GraphicsPath"/>.</summary>
    public bool IsVisible(Point point) => IsVisible((float)point.X, point.Y, null);

    /// <summary>Indicates whether the specified point is contained within this <see cref="GraphicsPath"/>.</summary>
    public bool IsVisible(int x, int y, Graphics? graphics) => IsVisible((float)x, y, graphics);

    /// <summary>Indicates whether the specified point is contained within this <see cref="GraphicsPath"/>.</summary>
    public bool IsVisible(Point pt, Graphics? graphics) => IsVisible((float)pt.X, pt.Y, graphics);

    /// <summary>Indicates whether the specified point is contained within (under) the outline of this <see cref="GraphicsPath"/> when drawn with the specified <see cref="Pen"/>.</summary>
    public bool IsOutlineVisible(float x, float y, Pen pen) => IsOutlineVisible(x, y, pen, null);

    /// <summary>Indicates whether the specified point is contained within (under) the outline of this <see cref="GraphicsPath"/> when drawn with the specified <see cref="Pen"/>.</summary>
    public bool IsOutlineVisible(PointF point, Pen pen) => IsOutlineVisible(point.X, point.Y, pen, null);

    /// <summary>Indicates whether the specified point is contained within (under) the outline of this <see cref="GraphicsPath"/> when drawn with the specified <see cref="Pen"/>.</summary>
    public bool IsOutlineVisible(float x, float y, Pen pen, Graphics? graphics)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(pen);
        SKPath skPath = GetSKPath();
        using SKPaint paint = pen.CreateSKPaint();
        using var fillPath = new SKPath();
        paint.GetFillPath(skPath, fillPath);
        return fillPath.Contains(x, y);
    }

    /// <summary>Indicates whether the specified point is contained within (under) the outline of this <see cref="GraphicsPath"/> when drawn with the specified <see cref="Pen"/>.</summary>
    public bool IsOutlineVisible(PointF pt, Pen pen, Graphics? graphics) => IsOutlineVisible(pt.X, pt.Y, pen, graphics);

    /// <summary>Indicates whether the specified point is contained within (under) the outline of this <see cref="GraphicsPath"/> when drawn with the specified <see cref="Pen"/>.</summary>
    public bool IsOutlineVisible(int x, int y, Pen pen) => IsOutlineVisible((float)x, y, pen, null);

    /// <summary>Indicates whether the specified point is contained within (under) the outline of this <see cref="GraphicsPath"/> when drawn with the specified <see cref="Pen"/>.</summary>
    public bool IsOutlineVisible(Point point, Pen pen) => IsOutlineVisible((float)point.X, point.Y, pen, null);

    /// <summary>Indicates whether the specified point is contained within (under) the outline of this <see cref="GraphicsPath"/> when drawn with the specified <see cref="Pen"/>.</summary>
    public bool IsOutlineVisible(int x, int y, Pen pen, Graphics? graphics) => IsOutlineVisible((float)x, y, pen, graphics);

    /// <summary>Indicates whether the specified point is contained within (under) the outline of this <see cref="GraphicsPath"/> when drawn with the specified <see cref="Pen"/>.</summary>
    public bool IsOutlineVisible(Point pt, Pen pen, Graphics? graphics) => IsOutlineVisible((float)pt.X, pt.Y, pen, graphics);

    /// <summary>Appends a line segment to this <see cref="GraphicsPath"/>.</summary>
    public void AddLine(PointF pt1, PointF pt2) => AddLine(pt1.X, pt1.Y, pt2.X, pt2.Y);

    /// <summary>Appends a line segment to this <see cref="GraphicsPath"/>.</summary>
    public void AddLine(float x1, float y1, float x2, float y2)
    {
        ThrowIfDisposed();
        AddStartOrConnect(new PointF(x1, y1));
        _points.Add(new PointF(x2, y2));
        _types.Add(PathGeometryHelper.TypeLine);
        InvalidateCache();
    }

    /// <summary>Appends a line segment to this <see cref="GraphicsPath"/>.</summary>
    public void AddLine(Point pt1, Point pt2) => AddLine((float)pt1.X, pt1.Y, pt2.X, pt2.Y);

    /// <summary>Appends a line segment to this <see cref="GraphicsPath"/>.</summary>
    public void AddLine(int x1, int y1, int x2, int y2) => AddLine((float)x1, y1, x2, y2);

    /// <summary>Appends a series of connected line segments to the end of this <see cref="GraphicsPath"/>.</summary>
    public void AddLines(PointF[] points)
    {
        ArgumentNullException.ThrowIfNull(points);
        AddLines(points.AsSpan());
    }

    /// <summary>Appends a series of connected line segments to the end of this <see cref="GraphicsPath"/>.</summary>
    public void AddLines(ReadOnlySpan<PointF> points)
    {
        ThrowIfDisposed();
        if (points.Length == 0)
        {
            throw new ArgumentException("Points cannot be empty.", nameof(points));
        }

        _points.EnsureCapacity(_points.Count + points.Length);
        _types.EnsureCapacity(_types.Count + points.Length);
        AddStartOrConnect(points[0]);
        for (int i = 1; i < points.Length; i++)
        {
            _points.Add(points[i]);
            _types.Add(PathGeometryHelper.TypeLine);
        }

        InvalidateCache();
    }

    /// <summary>Appends a series of connected line segments to the end of this <see cref="GraphicsPath"/>.</summary>
    public void AddLines(Point[] points)
    {
        ArgumentNullException.ThrowIfNull(points);
        AddLines(points.AsSpan());
    }

    /// <summary>Appends a series of connected line segments to the end of this <see cref="GraphicsPath"/>.</summary>
    public void AddLines(ReadOnlySpan<Point> points) => AddLines(ToPointFArray(points));

    /// <summary>Appends an elliptical arc to the current figure.</summary>
    public void AddArc(RectangleF rect, float startAngle, float sweepAngle)
        => AddArc(rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);

    /// <summary>Appends an elliptical arc to the current figure.</summary>
    public void AddArc(float x, float y, float width, float height, float startAngle, float sweepAngle)
    {
        ThrowIfDisposed();
        using var skPath = new SKPath();
        skPath.AddArc(new SKRect(x, y, x + width, y + height), startAngle, sweepAngle);
        PathGeometryHelper.AppendSKPath(skPath, _points, _types, !_startNewFigure);
        _startNewFigure = false;
        InvalidateCache();
    }

    /// <summary>Appends an elliptical arc to the current figure.</summary>
    public void AddArc(Rectangle rect, float startAngle, float sweepAngle)
        => AddArc((float)rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);

    /// <summary>Appends an elliptical arc to the current figure.</summary>
    public void AddArc(int x, int y, int width, int height, float startAngle, float sweepAngle)
        => AddArc((float)x, y, width, height, startAngle, sweepAngle);

    /// <summary>Adds a cubic Bézier curve to the current figure.</summary>
    public void AddBezier(PointF pt1, PointF pt2, PointF pt3, PointF pt4)
        => AddBezier(pt1.X, pt1.Y, pt2.X, pt2.Y, pt3.X, pt3.Y, pt4.X, pt4.Y);

    /// <summary>Adds a cubic Bézier curve to the current figure.</summary>
    public void AddBezier(float x1, float y1, float x2, float y2, float x3, float y3, float x4, float y4)
    {
        ThrowIfDisposed();
        AddStartOrConnect(new PointF(x1, y1));
        _points.Add(new PointF(x2, y2));
        _types.Add(PathGeometryHelper.TypeBezier);
        _points.Add(new PointF(x3, y3));
        _types.Add(PathGeometryHelper.TypeBezier);
        _points.Add(new PointF(x4, y4));
        _types.Add(PathGeometryHelper.TypeBezier);
        InvalidateCache();
    }

    /// <summary>Adds a cubic Bézier curve to the current figure.</summary>
    public void AddBezier(Point pt1, Point pt2, Point pt3, Point pt4)
        => AddBezier((float)pt1.X, pt1.Y, pt2.X, pt2.Y, pt3.X, pt3.Y, pt4.X, pt4.Y);

    /// <summary>Adds a cubic Bézier curve to the current figure.</summary>
    public void AddBezier(int x1, int y1, int x2, int y2, int x3, int y3, int x4, int y4)
        => AddBezier((float)x1, y1, x2, y2, x3, y3, x4, y4);

    /// <summary>Adds a sequence of connected cubic Bézier curves to the current figure.</summary>
    public void AddBeziers(PointF[] points)
    {
        ArgumentNullException.ThrowIfNull(points);
        AddBeziers(points.AsSpan());
    }

    /// <summary>Adds a sequence of connected cubic Bézier curves to the current figure.</summary>
    public void AddBeziers(ReadOnlySpan<PointF> points)
    {
        ThrowIfDisposed();
        if (points.Length < 4 || (points.Length - 1) % 3 != 0)
        {
            throw new ArgumentException("Invalid number of Bezier points.", nameof(points));
        }

        _points.EnsureCapacity(_points.Count + points.Length);
        _types.EnsureCapacity(_types.Count + points.Length);
        AddStartOrConnect(points[0]);
        for (int i = 1; i < points.Length; i++)
        {
            _points.Add(points[i]);
            _types.Add(PathGeometryHelper.TypeBezier);
        }

        InvalidateCache();
    }

    /// <summary>Adds a sequence of connected cubic Bézier curves to the current figure.</summary>
    public void AddBeziers(Point[] points)
    {
        ArgumentNullException.ThrowIfNull(points);
        AddBeziers(points.AsSpan());
    }

    /// <summary>Adds a sequence of connected cubic Bézier curves to the current figure.</summary>
    public void AddBeziers(ReadOnlySpan<Point> points) => AddBeziers(ToPointFArray(points));

    /// <summary>Adds a spline curve to the current figure.</summary>
    public void AddCurve(PointF[] points) => AddCurve(points, PathGeometryHelper.DefaultCurveTension);

    /// <summary>Adds a spline curve to the current figure.</summary>
    public void AddCurve(PointF[] points, float tension)
    {
        ArgumentNullException.ThrowIfNull(points);
        AddCurve(points.AsSpan(), tension);
    }

    /// <summary>Adds a spline curve to the current figure.</summary>
    public void AddCurve(PointF[] points, int offset, int numberOfSegments, float tension)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(points);
        PathGeometryHelper.AppendCardinalSpline(
            points,
            new PathGeometryHelper.CardinalSplineOptions(offset, numberOfSegments, tension, Closed: false, ConnectToCurrent: !_startNewFigure),
            _points,
            _types);
        _startNewFigure = false;
        InvalidateCache();
    }

    /// <summary>Adds a spline curve to the current figure.</summary>
    public void AddCurve(ReadOnlySpan<PointF> points) => AddCurve(points, PathGeometryHelper.DefaultCurveTension);

    /// <summary>Adds a spline curve to the current figure.</summary>
    public void AddCurve(ReadOnlySpan<PointF> points, float tension)
    {
        ThrowIfDisposed();
        if (points.Length < 2)
        {
            throw new ArgumentException("At least 2 points are required.", nameof(points));
        }

        PathGeometryHelper.AppendCardinalSpline(
            points,
            new PathGeometryHelper.CardinalSplineOptions(0, points.Length - 1, tension, Closed: false, ConnectToCurrent: !_startNewFigure),
            _points,
            _types);
        _startNewFigure = false;
        InvalidateCache();
    }

    /// <summary>Adds a spline curve to the current figure.</summary>
    public void AddCurve(Point[] points) => AddCurve(points, PathGeometryHelper.DefaultCurveTension);

    /// <summary>Adds a spline curve to the current figure.</summary>
    public void AddCurve(Point[] points, float tension)
    {
        ArgumentNullException.ThrowIfNull(points);
        AddCurve(ToPointFArray(points), tension);
    }

    /// <summary>Adds a spline curve to the current figure.</summary>
    public void AddCurve(Point[] points, int offset, int numberOfSegments, float tension)
    {
        ArgumentNullException.ThrowIfNull(points);
        AddCurve(ToPointFArray(points), offset, numberOfSegments, tension);
    }

    /// <summary>Adds a spline curve to the current figure.</summary>
    public void AddCurve(ReadOnlySpan<Point> points) => AddCurve(points, PathGeometryHelper.DefaultCurveTension);

    /// <summary>Adds a spline curve to the current figure.</summary>
    public void AddCurve(ReadOnlySpan<Point> points, float tension) => AddCurve(ToPointFArray(points), tension);

    /// <summary>Adds a closed curve to this path.</summary>
    public void AddClosedCurve(PointF[] points) => AddClosedCurve(points, PathGeometryHelper.DefaultCurveTension);

    /// <summary>Adds a closed curve to this path.</summary>
    public void AddClosedCurve(PointF[] points, float tension)
    {
        ArgumentNullException.ThrowIfNull(points);
        AddClosedCurve(points.AsSpan(), tension);
    }

    /// <summary>Adds a closed curve to this path.</summary>
    public void AddClosedCurve(ReadOnlySpan<PointF> points) => AddClosedCurve(points, PathGeometryHelper.DefaultCurveTension);

    /// <summary>Adds a closed curve to this path.</summary>
    public void AddClosedCurve(ReadOnlySpan<PointF> points, float tension)
    {
        ThrowIfDisposed();
        if (points.Length < 3)
        {
            throw new ArgumentException("At least 3 points are required.", nameof(points));
        }

        PathGeometryHelper.AppendCardinalSpline(
            points,
            new PathGeometryHelper.CardinalSplineOptions(0, points.Length, tension, Closed: true, ConnectToCurrent: false),
            _points,
            _types);
        _startNewFigure = true;
        InvalidateCache();
    }

    /// <summary>Adds a closed curve to this path.</summary>
    public void AddClosedCurve(Point[] points) => AddClosedCurve(points, PathGeometryHelper.DefaultCurveTension);

    /// <summary>Adds a closed curve to this path.</summary>
    public void AddClosedCurve(Point[] points, float tension)
    {
        ArgumentNullException.ThrowIfNull(points);
        AddClosedCurve(ToPointFArray(points), tension);
    }

    /// <summary>Adds a closed curve to this path.</summary>
    public void AddClosedCurve(ReadOnlySpan<Point> points) => AddClosedCurve(points, PathGeometryHelper.DefaultCurveTension);

    /// <summary>Adds a closed curve to this path.</summary>
    public void AddClosedCurve(ReadOnlySpan<Point> points, float tension) => AddClosedCurve(ToPointFArray(points), tension);

    /// <summary>Adds a rectangle to this path.</summary>
    public void AddRectangle(RectangleF rect)
    {
        ThrowIfDisposed();
        if (rect.Width == 0f || rect.Height == 0f)
        {
            return;
        }

        _points.EnsureCapacity(_points.Count + 4);
        _types.EnsureCapacity(_types.Count + 4);
        _points.Add(new PointF(rect.X, rect.Y));
        _types.Add(PathGeometryHelper.TypeStart);
        _points.Add(new PointF(rect.Right, rect.Y));
        _types.Add(PathGeometryHelper.TypeLine);
        _points.Add(new PointF(rect.Right, rect.Bottom));
        _types.Add(PathGeometryHelper.TypeLine);
        _points.Add(new PointF(rect.X, rect.Bottom));
        _types.Add((byte)(PathGeometryHelper.TypeLine | PathGeometryHelper.FlagCloseSubpath));
        _startNewFigure = true;
        InvalidateCache();
    }

    /// <summary>Adds a rectangle to this path.</summary>
    public void AddRectangle(Rectangle rect) => AddRectangle((RectangleF)rect);

    /// <summary>Adds a series of rectangles to this path.</summary>
    public void AddRectangles(RectangleF[] rects)
    {
        ArgumentNullException.ThrowIfNull(rects);
        AddRectangles(rects.AsSpan());
    }

    /// <summary>Adds a series of rectangles to this path.</summary>
    public void AddRectangles(ReadOnlySpan<RectangleF> rects)
    {
        foreach (RectangleF rect in rects)
        {
            AddRectangle(rect);
        }
    }

    /// <summary>Adds a series of rectangles to this path.</summary>
    public void AddRectangles(Rectangle[] rects)
    {
        ArgumentNullException.ThrowIfNull(rects);
        AddRectangles(rects.AsSpan());
    }

    /// <summary>Adds a series of rectangles to this path.</summary>
    public void AddRectangles(ReadOnlySpan<Rectangle> rects)
    {
        foreach (Rectangle rect in rects)
        {
            AddRectangle((RectangleF)rect);
        }
    }

    /// <summary>Adds a rounded rectangle to this path.</summary>
    public void AddRoundedRectangle(Rectangle rect, Size radius)
        => AddRoundedRectangle((RectangleF)rect, new SizeF(radius.Width, radius.Height));

    /// <summary>Adds a rounded rectangle to this path.</summary>
    public void AddRoundedRectangle(RectangleF rect, SizeF radius)
    {
        ThrowIfDisposed();
        using var skPath = new SKPath();
        skPath.AddRoundRect(rect.ToSKRect(), radius.Width, radius.Height);
        PathGeometryHelper.AppendSKPath(skPath, _points, _types, connectFirstFigure: false);
        _startNewFigure = true;
        InvalidateCache();
    }

    /// <summary>Adds an ellipse to the current path.</summary>
    public void AddEllipse(RectangleF rect)
    {
        ThrowIfDisposed();
        _points.EnsureCapacity(_points.Count + 13);
        _types.EnsureCapacity(_types.Count + 13);
        PathGeometryHelper.AppendEllipse(rect, _points, _types);
        _startNewFigure = true;
        InvalidateCache();
    }

    /// <summary>Adds an ellipse to the current path.</summary>
    public void AddEllipse(float x, float y, float width, float height)
        => AddEllipse(new RectangleF(x, y, width, height));

    /// <summary>Adds an ellipse to the current path.</summary>
    public void AddEllipse(Rectangle rect) => AddEllipse((RectangleF)rect);

    /// <summary>Adds an ellipse to the current path.</summary>
    public void AddEllipse(int x, int y, int width, int height)
        => AddEllipse(new RectangleF(x, y, width, height));

    /// <summary>Adds the outline of a pie shape to this path.</summary>
    public void AddPie(Rectangle rect, float startAngle, float sweepAngle)
        => AddPie((float)rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);

    /// <summary>Adds the outline of a pie shape to this path.</summary>
    public void AddPie(float x, float y, float width, float height, float startAngle, float sweepAngle)
    {
        ThrowIfDisposed();
        using var skPath = new SKPath();
        float cx = x + width * 0.5f;
        float cy = y + height * 0.5f;
        skPath.MoveTo(cx, cy);
        skPath.ArcTo(new SKRect(x, y, x + width, y + height), startAngle, sweepAngle, forceMoveTo: false);
        skPath.Close();
        PathGeometryHelper.AppendSKPath(skPath, _points, _types, connectFirstFigure: false);
        _startNewFigure = true;
        InvalidateCache();
    }

    /// <summary>Adds the outline of a pie shape to this path.</summary>
    public void AddPie(int x, int y, int width, int height, float startAngle, float sweepAngle)
        => AddPie((float)x, y, width, height, startAngle, sweepAngle);

    /// <summary>Adds a polygon to this path.</summary>
    public void AddPolygon(PointF[] points)
    {
        ArgumentNullException.ThrowIfNull(points);
        AddPolygon(points.AsSpan());
    }

    /// <summary>Adds a polygon to this path.</summary>
    public void AddPolygon(ReadOnlySpan<PointF> points)
    {
        ThrowIfDisposed();
        if (points.Length < 3)
        {
            throw new ArgumentException("At least 3 points are required for a polygon.", nameof(points));
        }

        _points.EnsureCapacity(_points.Count + points.Length);
        _types.EnsureCapacity(_types.Count + points.Length);
        _points.Add(points[0]);
        _types.Add(PathGeometryHelper.TypeStart);
        for (int i = 1; i < points.Length; i++)
        {
            _points.Add(points[i]);
            byte t = PathGeometryHelper.TypeLine;
            if (i == points.Length - 1)
            {
                t |= PathGeometryHelper.FlagCloseSubpath;
            }

            _types.Add(t);
        }

        _startNewFigure = true;
        InvalidateCache();
    }

    /// <summary>Adds a polygon to this path.</summary>
    public void AddPolygon(Point[] points)
    {
        ArgumentNullException.ThrowIfNull(points);
        AddPolygon(points.AsSpan());
    }

    /// <summary>Adds a polygon to this path.</summary>
    public void AddPolygon(ReadOnlySpan<Point> points) => AddPolygon(ToPointFArray(points));

    /// <summary>Appends the specified <see cref="GraphicsPath"/> to this path.</summary>
    public void AddPath(GraphicsPath addingPath, bool connect)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(addingPath);
        addingPath.ThrowIfDisposed();
        if (addingPath._points.Count == 0)
        {
            return;
        }

        _points.EnsureCapacity(_points.Count + addingPath._points.Count);
        _types.EnsureCapacity(_types.Count + addingPath._types.Count);
        for (int i = 0; i < addingPath._points.Count; i++)
        {
            byte t = addingPath._types[i];
            if (i == 0 && connect && !_startNewFigure && _points.Count > 0 &&
                (t & PathGeometryHelper.TypeMask) == PathGeometryHelper.TypeStart)
            {
                t = (byte)(PathGeometryHelper.TypeLine | (t & ~PathGeometryHelper.TypeMask));
            }

            _points.Add(addingPath._points[i]);
            _types.Add(t);
        }

        _startNewFigure = addingPath._startNewFigure;
        InvalidateCache();
    }

    /// <summary>Adds a text string to this path.</summary>
    public void AddString(string s, FontFamily family, int style, float emSize, PointF origin, StringFormat? format)
        => AddString(s, family, style, emSize, new RectangleF(origin.X, origin.Y, 0f, 0f), format);

    /// <summary>Adds a text string to this path.</summary>
    public void AddString(string s, FontFamily family, int style, float emSize, Point origin, StringFormat? format)
        => AddString(s, family, style, emSize, new RectangleF(origin.X, origin.Y, 0f, 0f), format);

    /// <summary>Adds a text string to this path.</summary>
    public void AddString(string s, FontFamily family, int style, float emSize, RectangleF layoutRect, StringFormat? format)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(s);
        ArgumentNullException.ThrowIfNull(family);
        if (s.Length == 0)
        {
            return;
        }

        TextLayoutEngine.AddStringToPath(s, family, (FontStyle)style, emSize, layoutRect, format, _points, _types);
        _startNewFigure = true;
        InvalidateCache();
    }

    /// <summary>Adds a text string to this path.</summary>
    public void AddString(string s, FontFamily family, int style, float emSize, Rectangle layoutRect, StringFormat? format)
        => AddString(s, family, style, emSize, (RectangleF)layoutRect, format);

    /// <summary>Applies a transform matrix to this <see cref="GraphicsPath"/>.</summary>
    public void Transform(Matrix matrix)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(matrix);
        if (_points.Count == 0)
        {
            return;
        }

        matrix.TransformPoints(CollectionsMarshal.AsSpan(_points));
        InvalidateCache();
    }

    /// <summary>Returns a rectangle that bounds this <see cref="GraphicsPath"/>.</summary>
    public RectangleF GetBounds() => GetBounds(null, null);

    /// <summary>Returns a rectangle that bounds this <see cref="GraphicsPath"/> when this path is transformed by the specified <see cref="Matrix"/>.</summary>
    public RectangleF GetBounds(Matrix? matrix) => GetBounds(matrix, null);

    /// <summary>Returns a rectangle that bounds this <see cref="GraphicsPath"/> when the current path is transformed by the specified <see cref="Matrix"/> and drawn with the specified <see cref="Pen"/>.</summary>
    public RectangleF GetBounds(Matrix? matrix, Pen? pen)
    {
        ThrowIfDisposed();
        if (_points.Count == 0)
        {
            return RectangleF.Empty;
        }

        if (pen is null)
        {
            return ComputeControlPointBounds(CollectionsMarshal.AsSpan(_points), matrix);
        }

        SKPath? ownedPath = null;
        SKPath skPath;
        if (matrix is not null)
        {
            ownedPath = ToSKPath();
            ownedPath.Transform(matrix.ToSKMatrix());
            skPath = ownedPath;
        }
        else
        {
            skPath = GetSKPath();
        }

        try
        {
            using SKPaint paint = pen.CreateSKPaint();
            using var fillPath = new SKPath();
            paint.GetFillPath(skPath, fillPath);
            SKRect bounds = fillPath.TightBounds;
            return new RectangleF(bounds.Left, bounds.Top, bounds.Width, bounds.Height);
        }
        finally
        {
            ownedPath?.Dispose();
        }
    }

    private static RectangleF ComputeControlPointBounds(ReadOnlySpan<PointF> points, Matrix? matrix)
    {
        if (matrix is null)
        {
            float minX = points[0].X;
            float minY = points[0].Y;
            float maxX = minX;
            float maxY = minY;
            for (int i = 1; i < points.Length; i++)
            {
                PointF p = points[i];
                minX = MathF.Min(minX, p.X);
                minY = MathF.Min(minY, p.Y);
                maxX = MathF.Max(maxX, p.X);
                maxY = MathF.Max(maxY, p.Y);
            }

            return new RectangleF(minX, minY, maxX - minX, maxY - minY);
        }

        SKMatrix skMatrix = matrix.ToSKMatrix();
        SKPoint first = skMatrix.MapPoint(points[0].X, points[0].Y);
        float tMinX = first.X;
        float tMinY = first.Y;
        float tMaxX = tMinX;
        float tMaxY = tMinY;
        for (int i = 1; i < points.Length; i++)
        {
            SKPoint mapped = skMatrix.MapPoint(points[i].X, points[i].Y);
            tMinX = MathF.Min(tMinX, mapped.X);
            tMinY = MathF.Min(tMinY, mapped.Y);
            tMaxX = MathF.Max(tMaxX, mapped.X);
            tMaxY = MathF.Max(tMaxY, mapped.Y);
        }

        return new RectangleF(tMinX, tMinY, tMaxX - tMinX, tMaxY - tMinY);
    }

    /// <summary>Converts each curve in this path into a sequence of connected line segments.</summary>
    public void Flatten() => Flatten(null, DefaultFlatness);

    /// <summary>Applies the specified transform and then converts each curve in this <see cref="GraphicsPath"/> into a sequence of connected line segments.</summary>
    public void Flatten(Matrix? matrix) => Flatten(matrix, DefaultFlatness);

    /// <summary>Converts each curve in this <see cref="GraphicsPath"/> into a sequence of connected line segments.</summary>
    public void Flatten(Matrix? matrix, float flatness)
    {
        ThrowIfDisposed();
        if (matrix is not null)
        {
            Transform(matrix);
        }

        PathGeometryHelper.FlattenPath(
            CollectionsMarshal.AsSpan(_points),
            CollectionsMarshal.AsSpan(_types),
            flatness,
            out _points,
            out _types);
        InvalidateCache();
    }

    /// <summary>Adds an additional outline to the path.</summary>
    public void Widen(Pen pen) => Widen(pen, null, DefaultFlatness);

    /// <summary>Adds an additional outline to the <see cref="GraphicsPath"/>.</summary>
    public void Widen(Pen pen, Matrix? matrix) => Widen(pen, matrix, DefaultFlatness);

    /// <summary>Replaces this <see cref="GraphicsPath"/> with curves that enclose the area that is filled when this path is drawn by the specified pen.</summary>
    public void Widen(Pen pen, Matrix? matrix, float flatness)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(pen);
        using SKPath skPath = ToSKPath();
        if (matrix is not null)
        {
            skPath.Transform(matrix.ToSKMatrix());
        }

        using SKPaint paint = pen.CreateSKPaint();
        using var widened = new SKPath();
        paint.GetFillPath(skPath, widened);
        _points.Clear();
        _types.Clear();
        PathGeometryHelper.AppendSKPath(widened, _points, _types, connectFirstFigure: false);
        _startNewFigure = true;
        InvalidateCache();
    }

    /// <summary>Applies a warp transform, defined by a rectangle and a parallelogram, to this <see cref="GraphicsPath"/>.</summary>
    public void Warp(PointF[] destPoints, RectangleF srcRect)
        => Warp(destPoints, srcRect, null, WarpMode.Perspective, DefaultFlatness);

    /// <summary>Applies a warp transform, defined by a rectangle and a parallelogram, to this <see cref="GraphicsPath"/>.</summary>
    public void Warp(PointF[] destPoints, RectangleF srcRect, Matrix? matrix)
        => Warp(destPoints, srcRect, matrix, WarpMode.Perspective, DefaultFlatness);

    /// <summary>Applies a warp transform, defined by a rectangle and a parallelogram, to this <see cref="GraphicsPath"/>.</summary>
    public void Warp(PointF[] destPoints, RectangleF srcRect, Matrix? matrix, WarpMode warpMode)
        => Warp(destPoints, srcRect, matrix, warpMode, DefaultFlatness);

    /// <summary>Applies a warp transform, defined by a rectangle and a parallelogram, to this <see cref="GraphicsPath"/>.</summary>
    public void Warp(PointF[] destPoints, RectangleF srcRect, Matrix? matrix, WarpMode warpMode, float flatness)
    {
        ArgumentNullException.ThrowIfNull(destPoints);
        Warp(destPoints.AsSpan(), srcRect, matrix, warpMode, flatness);
    }

    /// <summary>Applies a warp transform, defined by a rectangle and a parallelogram, to this <see cref="GraphicsPath"/>.</summary>
    public void Warp(ReadOnlySpan<PointF> destPoints, RectangleF srcRect, Matrix? matrix = null, WarpMode warpMode = WarpMode.Perspective, float flatness = DefaultFlatness)
    {
        ThrowIfDisposed();
        if (destPoints.Length is not (3 or 4))
        {
            throw new ArgumentException("destPoints must contain 3 or 4 points.", nameof(destPoints));
        }

        if (matrix is not null)
        {
            Transform(matrix);
        }

        PathGeometryHelper.WarpPoints(CollectionsMarshal.AsSpan(_points), srcRect, destPoints, warpMode);
        InvalidateCache();
    }

    /// <summary>Copies the types of the corresponding points in the path to the specified span.</summary>
    public int GetPathTypes(Span<byte> destination)
    {
        ThrowIfDisposed();
        int count = Math.Min(destination.Length, _types.Count);
        for (int i = 0; i < count; i++)
        {
            destination[i] = _types[i];
        }

        return count;
    }

    /// <summary>Copies the points in the path to the specified span.</summary>
    public int GetPathPoints(Span<PointF> destination)
    {
        ThrowIfDisposed();
        int count = Math.Min(destination.Length, _points.Count);
        for (int i = 0; i < count; i++)
        {
            destination[i] = _points[i];
        }

        return count;
    }

    internal SKPath GetSKPath()
    {
        ThrowIfDisposed();
        return _cachedSkPath ??= PathGeometryHelper.BuildSKPath(
            CollectionsMarshal.AsSpan(_points),
            CollectionsMarshal.AsSpan(_types),
            _fillMode);
    }

    internal SKPath ToSKPath()
    {
        ThrowIfDisposed();
        return _cachedSkPath is not null
            ? new SKPath(_cachedSkPath)
            : PathGeometryHelper.BuildSKPath(
                CollectionsMarshal.AsSpan(_points),
                CollectionsMarshal.AsSpan(_types),
                _fillMode);
    }

    private void InvalidateCache()
    {
        if (_cachedSkPath is not null)
        {
            _cachedSkPath.Dispose();
            _cachedSkPath = null;
        }
    }

    /// <summary>Releases all resources used by this <see cref="GraphicsPath"/>.</summary>
    public void Dispose()
    {
        _disposed = true;
        InvalidateCache();
        GC.SuppressFinalize(this);
    }

    private void InitializeFrom(ReadOnlySpan<PointF> pts, ReadOnlySpan<byte> types, FillMode fillMode)
    {
        if (pts.Length != types.Length)
        {
            throw new ArgumentException("Point and type arrays must have the same length.");
        }

        FillMode = fillMode;
        _points = new List<PointF>(pts.Length);
        _types = new List<byte>(types.Length);
        for (int i = 0; i < pts.Length; i++)
        {
            _points.Add(pts[i]);
            _types.Add(types[i]);
        }

        _startNewFigure = pts.Length == 0 || (types[^1] & PathGeometryHelper.FlagCloseSubpath) != 0;
    }

    private void AddStartOrConnect(PointF pt)
    {
        if (_startNewFigure || _points.Count == 0)
        {
            _points.Add(pt);
            _types.Add(PathGeometryHelper.TypeStart);
            _startNewFigure = false;
        }
        else if (_points[^1] != pt)
        {
            _points.Add(pt);
            _types.Add(PathGeometryHelper.TypeLine);
        }
    }

    private static PointF[] ToPointFArray(ReadOnlySpan<Point> pts)
    {
        var result = new PointF[pts.Length];
        for (int i = 0; i < pts.Length; i++)
        {
            result[i] = new PointF(pts[i].X, pts[i].Y);
        }

        return result;
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
}
