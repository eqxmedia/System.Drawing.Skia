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
    private Color[] _surroundColors = [Color.White];
    private Blend? _blend;
    private ColorBlend? _interpolationColors;
    private Matrix _transform = new();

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
    }

    /// <summary>Initializes a new instance of the <see cref="PathGradientBrush"/> class with the specified path.</summary>
    public PathGradientBrush(GraphicsPath path)
    {
        ArgumentNullException.ThrowIfNull(path);
        _bounds = path.GetBounds();
        PointF[] rawPoints = path.PathPoints;
        var rawTypes = path.PathTypes;
        _isSingleEllipse = IsSingleEllipsePath(rawPoints, rawTypes, _bounds);
        _boundaryPoints = _isSingleEllipse ? [] : ExtractFlattenedBoundary(path);
        CenterPoint = rawPoints.Length > 0
            ? ComputeCentroid(rawPoints)
            : new PointF(_bounds.X + _bounds.Width * 0.5f, _bounds.Y + _bounds.Height * 0.5f);
        CenterColor = Color.Black;
        WrapMode = WrapMode.Clamp;
    }

    private PathGradientBrush(RectangleF bounds, PointF[] boundaryPoints, bool isSingleEllipse)
    {
        _bounds = bounds;
        _boundaryPoints = boundaryPoints;
        _isSingleEllipse = isSingleEllipse;
    }

    /// <summary>Gets or sets the color at the center of the path gradient.</summary>
    public Color CenterColor { get; set; }

    /// <summary>Gets or sets an array of colors that correspond to the points in the path this <see cref="PathGradientBrush"/> fills.</summary>
    public Color[] SurroundColors
    {
        get => (Color[])_surroundColors.Clone();
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _surroundColors = (Color[])value.Clone();
        }
    }

    /// <summary>Gets or sets the center point of the path gradient.</summary>
    public PointF CenterPoint { get; set; }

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
        }
    }

    /// <summary>Gets or sets the focus point for the gradient falloff.</summary>
    public PointF FocusScales { get; set; }

    /// <summary>Gets or sets a <see cref="Drawing2D.WrapMode"/> that indicates the wrap mode for this <see cref="PathGradientBrush"/>.</summary>
    public WrapMode WrapMode { get; set; }

    /// <summary>Creates a gradient falloff based on a bell-shaped curve.</summary>
    public void SetSigmaBellShape(float focus) => SetSigmaBellShape(focus, 1f);

    /// <summary>Creates a gradient falloff based on a bell-shaped curve.</summary>
    public void SetSigmaBellShape(float focus, float scale)
    {
        _blend = GradientShaderHelper.CreateSigmaBellBlend(focus, scale);
        _interpolationColors = null;
    }

    /// <summary>Creates a gradient with a center color and a linear falloff to each surrounding color.</summary>
    public void SetBlendTriangularShape(float focus) => SetBlendTriangularShape(focus, 1f);

    /// <summary>Creates a gradient with a center color and a linear falloff to each surrounding color.</summary>
    public void SetBlendTriangularShape(float focus, float scale)
    {
        _blend = GradientShaderHelper.CreateTriangularBlend(focus, scale);
        _interpolationColors = null;
    }

    /// <summary>Resets the <see cref="Transform"/> property to identity.</summary>
    public void ResetTransform() => _transform.Reset();

    /// <summary>Updates the brush's transformation matrix with the product of brush's transformation matrix multiplied by another matrix.</summary>
    public void MultiplyTransform(Matrix matrix) => _transform.Multiply(matrix);

    /// <summary>Updates the brush's transformation matrix with the product of the brush's transformation matrix multiplied by another matrix.</summary>
    public void MultiplyTransform(Matrix matrix, MatrixOrder order) => _transform.Multiply(matrix, order);

    /// <summary>Applies the specified translation to the local geometric transform.</summary>
    public void TranslateTransform(float dx, float dy) => _transform.Translate(dx, dy);

    /// <summary>Applies the specified translation to the local geometric transform in the specified order.</summary>
    public void TranslateTransform(float dx, float dy, MatrixOrder order) => _transform.Translate(dx, dy, order);

    /// <summary>Scales the local geometric transform by the specified amounts.</summary>
    public void ScaleTransform(float sx, float sy) => _transform.Scale(sx, sy);

    /// <summary>Scales the local geometric transform by the specified amounts in the specified order.</summary>
    public void ScaleTransform(float sx, float sy, MatrixOrder order) => _transform.Scale(sx, sy, order);

    /// <summary>Rotates the local geometric transform by the specified amount.</summary>
    public void RotateTransform(float angle) => _transform.Rotate(angle);

    /// <summary>Rotates the local geometric transform by the specified amount in the specified order.</summary>
    public void RotateTransform(float angle, MatrixOrder order) => _transform.Rotate(angle, order);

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

    internal override SKPaint CreateSKPaint()
    {
        var style = new GradientShaderHelper.PathGradientStyle(
            CenterColor,
            _blend,
            _interpolationColors,
            WrapMode,
            _transform.ToSKMatrix());

        SKShader shader;
        if (_isSingleEllipse && _surroundColors.Length <= 1 && MathF.Abs(FocusScales.X - FocusScales.Y) < 0.001f)
        {
            Color surroundColor = _surroundColors.Length > 0 ? _surroundColors[0] : Color.Transparent;
            shader = GradientShaderHelper.CreateEllipticalPathGradientShader(
                _bounds,
                CenterPoint,
                surroundColor,
                FocusScales.X,
                style);
        }
        else
        {
            PointF[] boundary = _boundaryPoints.Length > 0 ? _boundaryPoints : BuildEllipseBoundary(_bounds);
            shader = GradientShaderHelper.CreatePathGradientShader(
                boundary,
                _bounds,
                CenterPoint,
                _surroundColors,
                FocusScales,
                style);
        }

        return new SKPaint
        {
            Shader = shader,
            Style = SKPaintStyle.Fill,
            IsAntialias = true,
        };
    }

    private static bool IsSingleEllipsePath(PointF[] pts, byte[] types, RectangleF bounds)
    {
        if (pts.Length != 13 || types.Length != 13 || bounds.Width <= 0f || bounds.Height <= 0f)
        {
            return false;
        }

        if ((types[0] & PathGeometryHelper.TypeMask) != PathGeometryHelper.TypeStart ||
            (types[12] & PathGeometryHelper.FlagCloseSubpath) == 0)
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

        float cx = bounds.X + bounds.Width * 0.5f;
        float cy = bounds.Y + bounds.Height * 0.5f;
        float rx = bounds.Width * 0.5f;
        float ry = bounds.Height * 0.5f;
        const float Eps = 0.05f;
        return MathF.Abs(pts[0].X - (cx + rx)) < Eps && MathF.Abs(pts[0].Y - cy) < Eps
               && MathF.Abs(pts[3].X - cx) < Eps && MathF.Abs(pts[3].Y - (cy + ry)) < Eps
               && MathF.Abs(pts[6].X - (cx - rx)) < Eps && MathF.Abs(pts[6].Y - cy) < Eps
               && MathF.Abs(pts[9].X - cx) < Eps && MathF.Abs(pts[9].Y - (cy - ry)) < Eps;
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
