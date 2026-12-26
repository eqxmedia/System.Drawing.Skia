using System.Drawing.Internals;
using SkiaSharp;

namespace System.Drawing.Drawing2D;

/// <summary>
/// Encapsulates a <see cref="Brush"/> object that fills the interior of a <see cref="GraphicsPath"/> object with a gradient. This class cannot be inherited.
/// </summary>
public sealed class PathGradientBrush : Brush
{
    private readonly RectangleF _bounds;
    private readonly PointF[] _boundaryPoints;
    private readonly bool _isSingleEllipse;
    private Color _centerColor;
    private PointF _centerPoint;
    private PointF _focusScales;
    private WrapMode _wrapMode;
    private Color[] _surroundColors = [Color.White];
    private Blend? _blend;
    private ColorBlend? _interpolationColors;
    private Matrix _transform = new();
    private SKShader? _cachedShader;

    /// <summary>Initializes a new instance of the <see cref="PathGradientBrush"/> class with the specified points.</summary>
    public PathGradientBrush(PointF[] points)
        : this(points, WrapMode.Clamp)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="PathGradientBrush"/> class with the specified points.</summary>
    public PathGradientBrush(ReadOnlySpan<PointF> points)
        : this(WrapMode.Clamp, points)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="PathGradientBrush"/> class with the specified points and wrap mode.</summary>
    public PathGradientBrush(PointF[] points, WrapMode wrapMode)
        : this(wrapMode, points is null ? throw new ArgumentNullException(nameof(points)) : points.AsSpan())
    {
    }

    /// <summary>Initializes a new instance of the <see cref="PathGradientBrush"/> class with the specified wrap mode and points.</summary>
    public PathGradientBrush(WrapMode wrapMode, ReadOnlySpan<PointF> points)
    {
        if (points.Length < 2)
        {
            throw new ArgumentException("At least 2 points are required.", nameof(points));
        }

        _boundaryPoints = points.ToArray();
        _bounds = ComputeBounds(_boundaryPoints);
        CenterPoint = ComputeCentroid(_boundaryPoints);
        CenterColor = Color.Black;
        WrapMode = wrapMode;
        GC.SuppressFinalize(this);
    }

    /// <summary>Initializes a new instance of the <see cref="PathGradientBrush"/> class with the specified points.</summary>
    public PathGradientBrush(Point[] points)
        : this(points, WrapMode.Clamp)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="PathGradientBrush"/> class with the specified points.</summary>
    public PathGradientBrush(ReadOnlySpan<Point> points)
        : this(WrapMode.Clamp, points)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="PathGradientBrush"/> class with the specified points and wrap mode.</summary>
    public PathGradientBrush(Point[] points, WrapMode wrapMode)
        : this(wrapMode, points is null ? throw new ArgumentNullException(nameof(points)) : points.AsSpan())
    {
    }

    /// <summary>Initializes a new instance of the <see cref="PathGradientBrush"/> class with the specified wrap mode and points.</summary>
    public PathGradientBrush(WrapMode wrapMode, ReadOnlySpan<Point> points)
    {
        if (points.Length < 2)
        {
            throw new ArgumentException("At least 2 points are required.", nameof(points));
        }

        var ptsF = new PointF[points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            ptsF[i] = new PointF(points[i].X, points[i].Y);
        }

        _boundaryPoints = ptsF;
        _bounds = ComputeBounds(ptsF);
        CenterPoint = ComputeCentroid(ptsF);
        CenterColor = Color.Black;
        WrapMode = wrapMode;
        GC.SuppressFinalize(this);
    }

    /// <summary>Initializes a new instance of the <see cref="PathGradientBrush"/> class with the specified path.</summary>
    public PathGradientBrush(GraphicsPath path)
    {
        ArgumentNullException.ThrowIfNull(path);
        ReadOnlySpan<PointF> rawPoints = path.PointsSpan;
        ReadOnlySpan<byte> rawTypes = path.TypesSpan;
        if (TryMatchSingleEllipsePath(rawPoints, rawTypes, out RectangleF ellipseBounds))
        {
            _bounds = ellipseBounds;
            _isSingleEllipse = true;
            _boundaryPoints = [];
            CenterPoint = ComputeCentroid(rawPoints);
        }
        else
        {
            _bounds = path.GetBounds();
            _isSingleEllipse = false;
            _boundaryPoints = ExtractFlattenedBoundary(path);
            CenterPoint = rawPoints.Length > 0
                ? ComputeCentroid(rawPoints)
                : new PointF(_bounds.X + _bounds.Width * 0.5f, _bounds.Y + _bounds.Height * 0.5f);
        }

        CenterColor = Color.Black;
        WrapMode = WrapMode.Clamp;
        GC.SuppressFinalize(this);
    }

    private PathGradientBrush(RectangleF bounds, PointF[] boundaryPoints, bool isSingleEllipse)
    {
        _bounds = bounds;
        _boundaryPoints = boundaryPoints;
        _isSingleEllipse = isSingleEllipse;
        GC.SuppressFinalize(this);
    }

    /// <summary>Gets or sets the color at the center of the path gradient.</summary>
    public Color CenterColor
    {
        get => _centerColor;
        set
        {
            if (_centerColor != value)
            {
                _centerColor = value;
                InvalidateShader();
            }
        }
    }

    /// <summary>Gets or sets an array of colors that correspond to the points in the path this <see cref="PathGradientBrush"/> fills.</summary>
    public Color[] SurroundColors
    {
        get => (Color[])_surroundColors.Clone();
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _surroundColors = (Color[])value.Clone();
            InvalidateShader();
        }
    }

    /// <summary>Gets or sets the center point of the path gradient.</summary>
    public PointF CenterPoint
    {
        get => _centerPoint;
        set
        {
            if (_centerPoint != value)
            {
                _centerPoint = value;
                InvalidateShader();
            }
        }
    }

    /// <summary>Gets a bounding rectangle for this <see cref="PathGradientBrush"/>.</summary>
    public RectangleF Rectangle => _bounds;

    /// <summary>Gets or sets a <see cref="Drawing2D.Blend"/> that specifies positions and factors that define a custom falloff for the gradient.</summary>
    public Blend Blend
    {
        get => _blend ?? new Blend(1);
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _blend = value;
            _interpolationColors = null;
            InvalidateShader();
        }
    }

    /// <summary>Gets or sets a <see cref="ColorBlend"/> that defines a multicolor linear gradient.</summary>
    public ColorBlend InterpolationColors
    {
        get => _interpolationColors ?? new ColorBlend(1);
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _interpolationColors = value;
            _blend = null;
            InvalidateShader();
        }
    }

    /// <summary>Gets or sets a copy of the <see cref="Matrix"/> that defines a local geometric transform for this <see cref="PathGradientBrush"/>.</summary>
    public Matrix Transform
    {
        get => _transform.Clone();
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _transform.Dispose();
            _transform = value.Clone();
            InvalidateShader();
        }
    }

    /// <summary>Gets or sets the focus point for the gradient falloff.</summary>
    public PointF FocusScales
    {
        get => _focusScales;
        set
        {
            if (_focusScales != value)
            {
                _focusScales = value;
                InvalidateShader();
            }
        }
    }

    /// <summary>Gets or sets a <see cref="Drawing2D.WrapMode"/> that indicates the wrap mode for this <see cref="PathGradientBrush"/>.</summary>
    public WrapMode WrapMode
    {
        get => _wrapMode;
        set
        {
            if (_wrapMode != value)
            {
                _wrapMode = value;
                InvalidateShader();
            }
        }
    }

    /// <summary>Creates a gradient falloff based on a bell-shaped curve.</summary>
    public void SetSigmaBellShape(float focus) => SetSigmaBellShape(focus, 1f);

    /// <summary>Creates a gradient falloff based on a bell-shaped curve.</summary>
    public void SetSigmaBellShape(float focus, float scale)
    {
        _blend = GradientShaderHelper.CreateSigmaBellBlend(focus, scale);
        _interpolationColors = null;
        InvalidateShader();
    }

    /// <summary>Creates a gradient with a center color and a linear falloff to each surrounding color.</summary>
    public void SetBlendTriangularShape(float focus) => SetBlendTriangularShape(focus, 1f);

    /// <summary>Creates a gradient with a center color and a linear falloff to each surrounding color.</summary>
    public void SetBlendTriangularShape(float focus, float scale)
    {
        _blend = GradientShaderHelper.CreateTriangularBlend(focus, scale);
        _interpolationColors = null;
        InvalidateShader();
    }

    /// <summary>Resets the <see cref="Transform"/> property to identity.</summary>
    public void ResetTransform()
    {
        _transform.Reset();
        InvalidateShader();
    }

    /// <summary>Updates the brush's transformation matrix with the product of brush's transformation matrix multiplied by another matrix.</summary>
    public void MultiplyTransform(Matrix matrix)
    {
        _transform.Multiply(matrix);
        InvalidateShader();
    }

    /// <summary>Updates the brush's transformation matrix with the product of the brush's transformation matrix multiplied by another matrix.</summary>
    public void MultiplyTransform(Matrix matrix, MatrixOrder order)
    {
        _transform.Multiply(matrix, order);
        InvalidateShader();
    }

    /// <summary>Applies the specified translation to the local geometric transform.</summary>
    public void TranslateTransform(float dx, float dy)
    {
        _transform.Translate(dx, dy);
        InvalidateShader();
    }

    /// <summary>Applies the specified translation to the local geometric transform in the specified order.</summary>
    public void TranslateTransform(float dx, float dy, MatrixOrder order)
    {
        _transform.Translate(dx, dy, order);
        InvalidateShader();
    }

    /// <summary>Scales the local geometric transform by the specified amounts.</summary>
    public void ScaleTransform(float sx, float sy)
    {
        _transform.Scale(sx, sy);
        InvalidateShader();
    }

    /// <summary>Scales the local geometric transform by the specified amounts in the specified order.</summary>
    public void ScaleTransform(float sx, float sy, MatrixOrder order)
    {
        _transform.Scale(sx, sy, order);
        InvalidateShader();
    }

    /// <summary>Rotates the local geometric transform by the specified amount.</summary>
    public void RotateTransform(float angle)
    {
        _transform.Rotate(angle);
        InvalidateShader();
    }

    /// <summary>Rotates the local geometric transform by the specified amount in the specified order.</summary>
    public void RotateTransform(float angle, MatrixOrder order)
    {
        _transform.Rotate(angle, order);
        InvalidateShader();
    }

    internal override bool HasTranslucentColors
    {
        get
        {
            if (_interpolationColors is { Colors: { Length: >= 2 } colors })
            {
                for (int i = 0; i < colors.Length; i++)
                {
                    if (colors[i].A < 255)
                    {
                        return true;
                    }
                }

                return false;
            }

            if (CenterColor.A < 255)
            {
                return true;
            }

            for (int i = 0; i < _surroundColors.Length; i++)
            {
                if (_surroundColors[i].A < 255)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <inheritdoc/>
    public override object Clone()
    {
        var clone = new PathGradientBrush(_bounds, (PointF[])_boundaryPoints.Clone(), _isSingleEllipse)
        {
            CenterColor = CenterColor,
            SurroundColors = _surroundColors,
            CenterPoint = CenterPoint,
            FocusScales = FocusScales,
            WrapMode = WrapMode,
            Transform = _transform,
        };
        if (_blend is not null)
        {
            clone._blend = new Blend(_blend.Factors.Length)
            {
                Factors = (float[])_blend.Factors.Clone(),
                Positions = (float[])_blend.Positions.Clone(),
            };
        }

        if (_interpolationColors is not null)
        {
            clone._interpolationColors = new ColorBlend(_interpolationColors.Colors.Length)
            {
                Colors = (Color[])_interpolationColors.Colors.Clone(),
                Positions = (float[])_interpolationColors.Positions.Clone(),
            };
        }

        return clone;
    }

    internal override bool TryGetCachedShader(bool compensateHalfPixel, out SKShader? shader)
    {
        shader = GetOrCreateShader();
        return true;
    }

    internal override SKPaint CreateSKPaint()
    {
        return new SKPaint
        {
            Shader = GetOrCreateShader(),
            Style = SKPaintStyle.Fill,
            IsAntialias = true,
        };
    }

    private SKShader GetOrCreateShader()
    {
        if (_cachedShader is not null)
        {
            return _cachedShader;
        }

        var style = new GradientShaderHelper.PathGradientStyle(
            _centerColor,
            _blend,
            _interpolationColors,
            _wrapMode,
            _transform.ToSKMatrix());

        if (_isSingleEllipse && TryGetUniformSurroundColor(out Color surroundColor) && MathF.Abs(_focusScales.X - _focusScales.Y) < 0.001f)
        {
            _cachedShader = GradientShaderHelper.CreateEllipticalPathGradientShader(
                _bounds,
                _centerPoint,
                surroundColor,
                _focusScales.X,
                style);
        }
        else
        {
            PointF[] boundary = _boundaryPoints.Length > 0 ? _boundaryPoints : BuildEllipseBoundary(_bounds);
            _cachedShader = GradientShaderHelper.CreatePathGradientShader(
                boundary,
                _bounds,
                _centerPoint,
                _surroundColors,
                _focusScales,
                style);
        }

        if (_cachedShader is not null)
        {
            GC.ReRegisterForFinalize(this);
        }

        return _cachedShader!;
    }

    private void InvalidateShader()
    {
        if (_cachedShader is not null)
        {
            _cachedShader.Dispose();
            _cachedShader = null;
        }
    }

    private bool TryGetUniformSurroundColor(out Color surroundColor)
    {
        if (_interpolationColors is { Colors.Length: >= 2 } || _surroundColors.Length == 0)
        {
            surroundColor = Color.Transparent;
            return true;
        }

        Color first = _surroundColors[0];
        int firstArgb = first.ToArgb();
        for (int i = 1; i < _surroundColors.Length; i++)
        {
            if (_surroundColors[i].ToArgb() != firstArgb)
            {
                surroundColor = default;
                return false;
            }
        }

        surroundColor = first;
        return true;
    }

    private static bool TryMatchSingleEllipsePath(ReadOnlySpan<PointF> pts, ReadOnlySpan<byte> types, out RectangleF bounds)
    {
        bounds = default;
        if (pts.Length != 13 || !HasClosedCubicRingTypes(types))
        {
            return false;
        }

        float minX = MathF.Min(MathF.Min(pts[0].X, pts[3].X), MathF.Min(pts[6].X, pts[9].X));
        float maxX = MathF.Max(MathF.Max(pts[0].X, pts[3].X), MathF.Max(pts[6].X, pts[9].X));
        float minY = MathF.Min(MathF.Min(pts[0].Y, pts[3].Y), MathF.Min(pts[6].Y, pts[9].Y));
        float maxY = MathF.Max(MathF.Max(pts[0].Y, pts[3].Y), MathF.Max(pts[6].Y, pts[9].Y));
        float width = maxX - minX;
        float height = maxY - minY;
        if (width <= 0f || height <= 0f || !ArePointsWithinBox(pts, minX, minY, maxX, maxY))
        {
            return false;
        }

        if (!AreEllipseCardinalsAligned(pts, minX, minY, width, height))
        {
            return false;
        }

        bounds = new RectangleF(minX, minY, width, height);
        return true;
    }

    private static bool HasClosedCubicRingTypes(ReadOnlySpan<byte> types)
    {
        if (types.Length != 13
            || (types[0] & PathGeometryHelper.TypeMask) != PathGeometryHelper.TypeStart
            || (types[12] & PathGeometryHelper.FlagCloseSubpath) == 0)
        {
            return false;
        }

        for (int i = 1; i < 13; i++)
        {
            if ((types[i] & PathGeometryHelper.TypeMask) != PathGeometryHelper.TypeBezier)
            {
                return false;
            }
        }

        return true;
    }

    private static bool ArePointsWithinBox(ReadOnlySpan<PointF> pts, float minX, float minY, float maxX, float maxY)
    {
        const float Eps = 0.05f;
        for (int i = 0; i < pts.Length; i++)
        {
            PointF p = pts[i];
            if (p.X < minX - Eps || p.X > maxX + Eps || p.Y < minY - Eps || p.Y > maxY + Eps)
            {
                return false;
            }
        }

        return true;
    }

    private static bool AreEllipseCardinalsAligned(ReadOnlySpan<PointF> pts, float minX, float minY, float width, float height)
    {
        const float Eps = 0.05f;
        float cx = minX + width * 0.5f;
        float cy = minY + height * 0.5f;
        if (MathF.Abs(pts[0].Y - cy) < Eps && MathF.Abs(pts[6].Y - cy) < Eps
            && MathF.Abs(pts[3].X - cx) < Eps && MathF.Abs(pts[9].X - cx) < Eps)
        {
            return MathF.Abs(MathF.Abs(pts[0].X - pts[6].X) - width) < Eps
                && MathF.Abs(MathF.Abs(pts[3].Y - pts[9].Y) - height) < Eps;
        }

        return MathF.Abs(pts[0].X - cx) < Eps && MathF.Abs(pts[6].X - cx) < Eps
            && MathF.Abs(pts[3].Y - cy) < Eps && MathF.Abs(pts[9].Y - cy) < Eps
            && MathF.Abs(MathF.Abs(pts[0].Y - pts[6].Y) - height) < Eps
            && MathF.Abs(MathF.Abs(pts[3].X - pts[9].X) - width) < Eps;
    }

    private static PointF[] BuildEllipseBoundary(RectangleF bounds)
    {
        const int Segments = 48;
        var pts = new PointF[Segments];
        float cx = bounds.X + bounds.Width * 0.5f;
        float cy = bounds.Y + bounds.Height * 0.5f;
        float rx = bounds.Width * 0.5f;
        float ry = bounds.Height * 0.5f;
        for (int i = 0; i < Segments; i++)
        {
            float a = i * (2f * MathF.PI / Segments);
            pts[i] = new PointF(cx + MathF.Cos(a) * rx, cy + MathF.Sin(a) * ry);
        }

        return pts;
    }

    private static PointF[] ExtractFlattenedBoundary(GraphicsPath path)
    {
        using var copy = (GraphicsPath)path.Clone();
        copy.Flatten(null, 0.25f);
        PointF[] pts = copy.PathPoints;
        if (pts.Length >= 2 && pts[0] == pts[^1])
        {
            return pts[..^1];
        }

        return pts;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        InvalidateShader();
        if (disposing)
        {
            _transform.Dispose();
        }

        base.Dispose(disposing);
    }

    private static PointF ComputeCentroid(ReadOnlySpan<PointF> points)
    {
        if (points.Length == 0)
        {
            return PointF.Empty;
        }

        double sumX = 0;
        double sumY = 0;
        for (int i = 0; i < points.Length; i++)
        {
            sumX += points[i].X;
            sumY += points[i].Y;
        }

        return new PointF((float)(sumX / points.Length), (float)(sumY / points.Length));
    }

    private static RectangleF ComputeBounds(ReadOnlySpan<PointF> points)
    {
        float minX = points[0].X;
        float minY = points[0].Y;
        float maxX = minX;
        float maxY = minY;
        for (int i = 1; i < points.Length; i++)
        {
            minX = MathF.Min(minX, points[i].X);
            minY = MathF.Min(minY, points[i].Y);
            maxX = MathF.Max(maxX, points[i].X);
            maxY = MathF.Max(maxY, points[i].Y);
        }

        return new RectangleF(minX, minY, maxX - minX, maxY - minY);
    }
}
