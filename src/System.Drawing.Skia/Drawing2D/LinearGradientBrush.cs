using System.Drawing.Internals;
using SkiaSharp;

namespace System.Drawing.Drawing2D;

/// <summary>
/// Encapsulates a <see cref="Brush"/> with a linear gradient. This class cannot be inherited.
/// </summary>
public sealed class LinearGradientBrush : Brush
{
    private const float DegreesToRadians = MathF.PI / 180f;

    private PointF _startPoint;
    private PointF _endPoint;
    private Color _color1;
    private Color _color2;
    private RectangleF _rectangle;
    private Blend? _blend;
    private ColorBlend? _interpolationColors;
    private WrapMode _wrapMode = WrapMode.Tile;
    private Matrix _transform = new();
    private SKShader? _cachedShader;

    /// <summary>Initializes a new instance of the <see cref="LinearGradientBrush"/> class with the specified points and colors.</summary>
    public LinearGradientBrush(PointF point1, PointF point2, Color color1, Color color2)
    {
        _startPoint = point1;
        _endPoint = point2;
        _color1 = color1;
        _color2 = color2;
        float x = MathF.Min(point1.X, point2.X);
        float y = MathF.Min(point1.Y, point2.Y);
        _rectangle = new RectangleF(x, y, MathF.Abs(point2.X - point1.X), MathF.Abs(point2.Y - point1.Y));
        GC.SuppressFinalize(this);
    }

    /// <summary>Initializes a new instance of the <see cref="LinearGradientBrush"/> class with the specified points and colors.</summary>
    public LinearGradientBrush(Point point1, Point point2, Color color1, Color color2)
        : this(new PointF(point1.X, point1.Y), new PointF(point2.X, point2.Y), color1, color2)
    {
    }

    /// <summary>Creates a new instance of the <see cref="LinearGradientBrush"/> based on a rectangle, starting and ending colors, and an orientation mode.</summary>
    public LinearGradientBrush(RectangleF rect, Color color1, Color color2, LinearGradientMode linearGradientMode)
        : this(rect, color1, color2, ModeToAngle(linearGradientMode), isAngleScaleable: false)
    {
    }

    /// <summary>Creates a new instance of the <see cref="LinearGradientBrush"/> based on a rectangle, starting and ending colors, and an orientation.</summary>
    public LinearGradientBrush(Rectangle rect, Color color1, Color color2, LinearGradientMode linearGradientMode)
        : this((RectangleF)rect, color1, color2, linearGradientMode)
    {
    }

    /// <summary>Creates a new instance of the <see cref="LinearGradientBrush"/> class based on a rectangle, starting and ending colors, and an orientation angle.</summary>
    public LinearGradientBrush(RectangleF rect, Color color1, Color color2, float angle)
        : this(rect, color1, color2, angle, isAngleScaleable: false)
    {
    }

    /// <summary>Creates a new instance of the <see cref="LinearGradientBrush"/> class based on a rectangle, starting and ending colors, and an orientation angle.</summary>
    public LinearGradientBrush(RectangleF rect, Color color1, Color color2, float angle, bool isAngleScaleable)
    {
        if (rect.Width == 0f || rect.Height == 0f)
        {
            throw new ArgumentException("Rectangle must have non-zero width and height.", nameof(rect));
        }

        _rectangle = rect;
        _color1 = color1;
        _color2 = color2;
        ComputeGradientEndpoints(rect, angle, out _startPoint, out _endPoint);
        GC.SuppressFinalize(this);
    }

    /// <summary>Creates a new instance of the <see cref="LinearGradientBrush"/> class based on a rectangle, starting and ending colors, and an orientation angle.</summary>
    public LinearGradientBrush(Rectangle rect, Color color1, Color color2, float angle)
        : this((RectangleF)rect, color1, color2, angle, isAngleScaleable: false)
    {
    }

    /// <summary>Creates a new instance of the <see cref="LinearGradientBrush"/> class based on a rectangle, starting and ending colors, and an orientation angle.</summary>
    public LinearGradientBrush(Rectangle rect, Color color1, Color color2, float angle, bool isAngleScaleable)
        : this((RectangleF)rect, color1, color2, angle, isAngleScaleable)
    {
    }

    /// <summary>Gets or sets the starting and ending colors of the gradient.</summary>
    public Color[] LinearColors
    {
        get => [_color1, _color2];
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value.Length != 2)
            {
                throw new ArgumentException("LinearColors must contain exactly 2 colors.", nameof(value));
            }

            _color1 = value[0];
            _color2 = value[1];
            InvalidateShader();
        }
    }

    /// <summary>Gets a rectangular region that defines the starting and ending points of the gradient.</summary>
    public RectangleF Rectangle => _rectangle;

    /// <summary>Gets or sets a value indicating whether gamma correction is enabled for this <see cref="LinearGradientBrush"/>.</summary>
    public bool GammaCorrection { get; set; }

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

    /// <summary>Gets or sets a <see cref="Drawing2D.WrapMode"/> enumeration that indicates the wrap mode for this <see cref="LinearGradientBrush"/>.</summary>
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

    /// <summary>Gets or sets a copy of the <see cref="Matrix"/> that defines a local geometric transform for this <see cref="LinearGradientBrush"/>.</summary>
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

    /// <summary>Creates a gradient falloff based on a bell-shaped curve.</summary>
    public void SetSigmaBellShape(float focus) => SetSigmaBellShape(focus, 1f);

    /// <summary>Creates a gradient falloff based on a bell-shaped curve.</summary>
    public void SetSigmaBellShape(float focus, float scale)
    {
        _blend = GradientShaderHelper.CreateSigmaBellBlend(focus, scale);
        _interpolationColors = null;
        InvalidateShader();
    }

    /// <summary>Creates a linear gradient with a center color and a linear falloff to a single color on both ends.</summary>
    public void SetBlendTriangularShape(float focus) => SetBlendTriangularShape(focus, 1f);

    /// <summary>Creates a linear gradient with a center color and a linear falloff to a single color on both ends.</summary>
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

    /// <summary>Multiplies the <see cref="Matrix"/> that represents the local geometric transform of this <see cref="LinearGradientBrush"/> by the specified <see cref="Matrix"/> by prepending the specified <see cref="Matrix"/>.</summary>
    public void MultiplyTransform(Matrix matrix)
    {
        _transform.Multiply(matrix);
        InvalidateShader();
    }

    /// <summary>Multiplies the <see cref="Matrix"/> that represents the local geometric transform of this <see cref="LinearGradientBrush"/> by the specified <see cref="Matrix"/> in the specified order.</summary>
    public void MultiplyTransform(Matrix matrix, MatrixOrder order)
    {
        _transform.Multiply(matrix, order);
        InvalidateShader();
    }

    /// <summary>Translates the local geometric transform by the specified dimensions.</summary>
    public void TranslateTransform(float dx, float dy)
    {
        _transform.Translate(dx, dy);
        InvalidateShader();
    }

    /// <summary>Translates the local geometric transform by the specified dimensions in the specified order.</summary>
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

            return _color1.A < 255 || _color2.A < 255;
        }
    }

    /// <inheritdoc/>
    public override object Clone()
    {
        var clone = new LinearGradientBrush(_startPoint, _endPoint, _color1, _color2)
        {
            _rectangle = _rectangle,
            GammaCorrection = GammaCorrection,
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

        (SKColor[]? colors, float[]? positions) = GradientShaderHelper.BuildStops(_color1, _color2, _blend, _interpolationColors);
        SKShaderTileMode tileMode = GradientShaderHelper.ToSKShaderTileMode(_wrapMode);
        SKMatrix localMatrix = _transform.ToSKMatrix();
        _cachedShader = SKShader.CreateLinearGradient(
            _startPoint.ToSKPoint(),
            _endPoint.ToSKPoint(),
            colors,
            positions,
            tileMode,
            localMatrix);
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

    private static float ModeToAngle(LinearGradientMode mode) => mode switch
    {
        LinearGradientMode.Horizontal => 0f,
        LinearGradientMode.Vertical => 90f,
        LinearGradientMode.ForwardDiagonal => 45f,
        LinearGradientMode.BackwardDiagonal => 135f,
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    private static void ComputeGradientEndpoints(RectangleF rect, float angle, out PointF start, out PointF end)
    {
        float rad = angle * DegreesToRadians;
        float cos = MathF.Cos(rad);
        float sin = MathF.Sin(rad);
        float cx = rect.X + rect.Width * 0.5f;
        float cy = rect.Y + rect.Height * 0.5f;
        float halfSpan = 0.5f * (MathF.Abs(rect.Width * cos) + MathF.Abs(rect.Height * sin));
        start = new PointF(cx - cos * halfSpan, cy - sin * halfSpan);
        end = new PointF(cx + cos * halfSpan, cy + sin * halfSpan);
    }
}
