using System.Drawing.Drawing2D;
using System.Drawing.Internals;
using SkiaSharp;

namespace System.Drawing;

/// <summary>
/// Defines an object used to draw lines and curves.
/// </summary>
public sealed class Pen : MarshalByRefObject, ICloneable, IDisposable
{
    private const float HairlineStrokeWidth = 0f;
    private const float DefaultPenWidth = 1f;
    private const float NominalCosmeticWidthThreshold = 1.5f;
    private const float DefaultMiterLimit = 10f;
    private static readonly float[] s_defaultDashPattern = [3f, 1f];
    private static readonly float[] s_defaultDotPattern = [1f, 1f];
    private static readonly float[] s_defaultDashDotPattern = [3f, 1f, 1f, 1f];
    private static readonly float[] s_defaultDashDotDotPattern = [3f, 1f, 1f, 1f, 1f, 1f];

    private Matrix? _transform;
    private float[]? _dashPattern;
    private float[]? _compoundArray;
    private SKPathEffect? _cachedPathEffect;
    private DashStyle _cachedDashStyle = DashStyle.Solid;
    private float _cachedDashWidth;
    private float _cachedDashOffset;
    private int _dashPatternVersion;
    private int _cachedDashPatternVersion;
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="Pen"/> class with the specified color.</summary>
    public Pen(Color color)
        : this(color, DefaultPenWidth)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="Pen"/> class with the specified <see cref="Color"/> and <see cref="Width"/>.</summary>
    public Pen(Color color, float width)
    {
        Color = color;
        Width = width;
    }

    /// <summary>Initializes a new instance of the <see cref="Pen"/> class with the specified <see cref="Brush"/>.</summary>
    public Pen(Brush brush)
        : this(brush, DefaultPenWidth)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="Pen"/> class with the specified <see cref="Brush"/> and <see cref="Width"/>.</summary>
    public Pen(Brush brush, float width)
    {
        ArgumentNullException.ThrowIfNull(brush);
        Brush = brush;
        Color = brush is SolidBrush sb ? sb.Color : Color.Black;
        Width = width;
    }

    /// <summary>Gets or sets the color of this <see cref="Pen"/>.</summary>
    public Color Color { get; set; }

    internal bool HasTranslucentColors
        => Brush is not null ? Brush.HasTranslucentColors : Color.A is > 0 and < 255;

    /// <summary>Gets or sets the <see cref="Brush"/> that determines attributes of this <see cref="Pen"/>.</summary>
    public Brush? Brush { get; set; }

    /// <summary>Gets or sets the width of this <see cref="Pen"/>, in units of the <see cref="Graphics"/> object used for drawing.</summary>
    public float Width { get; set; }

    /// <summary>Gets or sets the cap style used at the beginning of lines drawn with this <see cref="Pen"/>.</summary>
    public LineCap StartCap { get; set; } = LineCap.Flat;

    /// <summary>Gets or sets the cap style used at the end of lines drawn with this <see cref="Pen"/>.</summary>
    public LineCap EndCap { get; set; } = LineCap.Flat;

    /// <summary>Gets or sets a custom cap to use at the beginning of lines drawn with this <see cref="Pen"/>.</summary>
    public CustomLineCap? CustomStartCap { get; set; }

    /// <summary>Gets or sets a custom cap to use at the end of lines drawn with this <see cref="Pen"/>.</summary>
    public CustomLineCap? CustomEndCap { get; set; }

    /// <summary>Gets or sets the cap style used at the end of the dashes that make up dashed lines drawn with this <see cref="Pen"/>.</summary>
    public DashCap DashCap { get; set; } = DashCap.Flat;

    /// <summary>Gets or sets the join style for the ends of two consecutive lines drawn with this <see cref="Pen"/>.</summary>
    public LineJoin LineJoin { get; set; } = LineJoin.Miter;

    /// <summary>Gets or sets the limit of the thickness of the join on a mitered corner.</summary>
    public float MiterLimit { get; set; } = DefaultMiterLimit;

    /// <summary>Gets or sets the alignment for this <see cref="Pen"/>.</summary>
    public PenAlignment Alignment { get; set; } = PenAlignment.Center;

    /// <summary>Gets or sets a copy of the geometric transformation for this <see cref="Pen"/>.</summary>
    public Matrix Transform
    {
        get => _transform is not null ? _transform.Clone() : new Matrix();
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _transform?.Dispose();
            _transform = value.Clone();
        }
    }

    /// <summary>Gets the style of lines drawn with this <see cref="Pen"/>.</summary>
    public PenType PenType => Brush switch
    {
        HatchBrush => PenType.HatchFill,
        TextureBrush => PenType.TextureFill,
        PathGradientBrush => PenType.PathGradient,
        LinearGradientBrush => PenType.LinearGradient,
        _ => PenType.SolidColor,
    };

    /// <summary>Gets or sets the style used for dashed lines drawn with this <see cref="Pen"/>.</summary>
    public DashStyle DashStyle { get; set; } = DashStyle.Solid;

    /// <summary>Gets or sets the distance from the start of a line to the beginning of a dash pattern.</summary>
    public float DashOffset { get; set; }

    /// <summary>Gets or sets an array of custom dashes and spaces.</summary>
    public float[] DashPattern
    {
        get => _dashPattern is not null ? (float[])_dashPattern.Clone() : [];
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _dashPattern = (float[])value.Clone();
            _dashPatternVersion++;
            DashStyle = DashStyle.Custom;
        }
    }

    /// <summary>Gets or sets an array of values that specifies a compound pen.</summary>
    public float[] CompoundArray
    {
        get => _compoundArray is not null ? (float[])_compoundArray.Clone() : [];
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _compoundArray = (float[])value.Clone();
        }
    }

    /// <summary>Sets the values that determine the style of cap used to end lines drawn by this <see cref="Pen"/>.</summary>
    public void SetLineCap(LineCap startCap, LineCap endCap, DashCap dashCap)
    {
        StartCap = startCap;
        EndCap = endCap;
        DashCap = dashCap;
    }

    public void ResetTransform() => _transform?.Reset();
    public void MultiplyTransform(Matrix matrix) => (_transform ??= new Matrix()).Multiply(matrix);
    public void MultiplyTransform(Matrix matrix, MatrixOrder order) => (_transform ??= new Matrix()).Multiply(matrix, order);
    public void TranslateTransform(float dx, float dy) => (_transform ??= new Matrix()).Translate(dx, dy);
    public void TranslateTransform(float dx, float dy, MatrixOrder order) => (_transform ??= new Matrix()).Translate(dx, dy, order);
    public void ScaleTransform(float sx, float sy) => (_transform ??= new Matrix()).Scale(sx, sy);
    public void ScaleTransform(float sx, float sy, MatrixOrder order) => (_transform ??= new Matrix()).Scale(sx, sy, order);
    public void RotateTransform(float angle) => (_transform ??= new Matrix()).Rotate(angle);
    public void RotateTransform(float angle, MatrixOrder order) => (_transform ??= new Matrix()).Rotate(angle, order);

    internal bool TryGetReusableStrokeSettings(
        bool isAntialias,
        float deviceScale,
        out ReusableStrokeSettings settings)
    {
        if (Brush is not null and not SolidBrush)
        {
            settings = default;
            return false;
        }

        settings = new ReusableStrokeSettings(
            Color.ToSKColor(),
            ComputeEffectiveStrokeWidth(isAntialias, deviceScale),
            MapLineCap(StartCap, EndCap),
            MapLineJoin(LineJoin),
            MiterLimit,
            GetOrCreateDashPathEffect());
        return true;
    }

    internal SKPaint CreateSKPaint() => CreateSKPaint(isAntialias: false);

    internal SKPaint CreateSKPaint(bool isAntialias, float deviceScale = 1f)
    {
        SKPaint paint;
        if (Brush is not null and not SolidBrush)
        {
            // Clone copies the brush shader natively. Reading SKPaint.Shader would allocate a managed
            // wrapper on every call that can only be reclaimed by the finalizer.
            using SKPaint brushPaint = Brush.CreateSKPaint();
            paint = brushPaint.Clone();
            paint.ColorFilter = null;
        }
        else
        {
            paint = new SKPaint();
        }

        paint.Color = Color.ToSKColor();
        paint.StrokeWidth = ComputeEffectiveStrokeWidth(isAntialias, deviceScale);
        paint.Style = SKPaintStyle.Stroke;
        paint.IsAntialias = isAntialias;
        paint.StrokeCap = MapLineCap(StartCap, EndCap);
        paint.StrokeJoin = MapLineJoin(LineJoin);
        paint.StrokeMiter = MiterLimit;

        SKPathEffect? pathEffect = GetOrCreateDashPathEffect();
        if (pathEffect is not null)
        {
            paint.PathEffect = pathEffect;
        }

        return paint;
    }

    private SKPathEffect? GetOrCreateDashPathEffect()
    {
        DashStyle dashStyle = DashStyle;
        if (dashStyle == DashStyle.Solid)
        {
            return null;
        }

        const float Epsilon = 1e-6f;
        float scale = Math.Max(Width, DefaultPenWidth);
        if (_cachedPathEffect is not null
            && _cachedDashStyle == dashStyle
            && MathF.Abs(_cachedDashWidth - scale) < Epsilon
            && MathF.Abs(_cachedDashOffset - DashOffset) < Epsilon
            && _cachedDashPatternVersion == _dashPatternVersion)
        {
            return _cachedPathEffect;
        }

        _cachedPathEffect?.Dispose();
        _cachedPathEffect = null;

        var intervals = dashStyle switch
        {
            DashStyle.Dash => s_defaultDashPattern,
            DashStyle.Dot => s_defaultDotPattern,
            DashStyle.DashDot => s_defaultDashDotPattern,
            DashStyle.DashDotDot => s_defaultDashDotDotPattern,
            DashStyle.Custom => _dashPattern,
            _ => null,
        };

        if (intervals is { Length: >= 2 })
        {
            var scaled = new float[intervals.Length];
            for (int i = 0; i < intervals.Length; i++)
            {
                scaled[i] = intervals[i] * scale;
            }

            _cachedPathEffect = SKPathEffect.CreateDash(scaled, DashOffset * scale);
            _cachedDashStyle = dashStyle;
            _cachedDashWidth = scale;
            _cachedDashOffset = DashOffset;
            _cachedDashPatternVersion = _dashPatternVersion;
        }

        return _cachedPathEffect;
    }

    /// <inheritdoc/>
    public object Clone()
    {
        Pen clone = Brush is not null ? new Pen((Brush)Brush.Clone(), Width) : new Pen(Color, Width);
        clone.DashStyle = DashStyle;
        clone.StartCap = StartCap;
        clone.EndCap = EndCap;
        clone.DashCap = DashCap;
        clone.LineJoin = LineJoin;
        clone.MiterLimit = MiterLimit;
        clone.Alignment = Alignment;
        clone.DashOffset = DashOffset;
        if (_dashPattern is not null)
        {
            clone._dashPattern = (float[])_dashPattern.Clone();
        }

        if (_compoundArray is not null)
        {
            clone._compoundArray = (float[])_compoundArray.Clone();
        }

        if (_transform is not null)
        {
            clone.Transform = _transform;
        }

        return clone;
    }

    /// <summary>Releases all resources used by this <see cref="Pen"/>.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _cachedPathEffect?.Dispose();
        _cachedPathEffect = null;
        _transform?.Dispose();
        _transform = null;
        GC.SuppressFinalize(this);
    }

    private float ComputeEffectiveStrokeWidth(bool isAntialias, float deviceScale)
    {
        if (!isAntialias)
        {
            return Width <= HairlineStrokeWidth || Width * deviceScale <= NominalCosmeticWidthThreshold
                ? HairlineStrokeWidth
                : Width;
        }

        if (Width <= HairlineStrokeWidth)
        {
            return deviceScale > 1e-4f ? DefaultPenWidth / deviceScale : DefaultPenWidth;
        }

        float deviceWidth = Width * deviceScale;
        if (deviceScale > 1.01f)
        {
            // Under viewBox/zoom upscaling, clamp only sub-pixel strokes (<= 1 device px)
            // to 1 device pixel instead of inflating them to 1 world unit (deviceScale px).
            return deviceWidth <= DefaultPenWidth ? DefaultPenWidth / deviceScale : Width;
        }

        // At 1:1 or downscaled transforms, GDI+ renders pens with device width <= 1.5px as nominal 1px strokes.
        return deviceWidth <= NominalCosmeticWidthThreshold ? DefaultPenWidth : Width;
    }

    internal bool RequiresExplicitLineCaps
        => StartCap != EndCap
            || StartCap == LineCap.Triangle
            || EndCap == LineCap.Triangle;

    private static SKStrokeCap MapLineCap(LineCap start, LineCap end)
    {
        LineCap effective = start != LineCap.Flat ? start : end;
        return effective switch
        {
            LineCap.Round or LineCap.RoundAnchor => SKStrokeCap.Round,
            LineCap.Square or LineCap.SquareAnchor => SKStrokeCap.Square,
            _ => SKStrokeCap.Butt,
        };
    }

    private static SKStrokeJoin MapLineJoin(LineJoin join) => join switch
    {
        LineJoin.Bevel => SKStrokeJoin.Bevel,
        LineJoin.Round => SKStrokeJoin.Round,
        _ => SKStrokeJoin.Miter,
    };
}
