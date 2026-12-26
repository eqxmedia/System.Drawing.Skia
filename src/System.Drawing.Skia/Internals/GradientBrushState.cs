using System.Drawing.Drawing2D;
using SkiaSharp;

namespace System.Drawing.Internals;

/// <summary>
/// Shared mutable blend, transform, wrap-mode, and cached <see cref="SKShader"/> state
/// composed by <see cref="LinearGradientBrush"/> and <see cref="PathGradientBrush"/>.
/// </summary>
internal sealed class GradientBrushState : IDisposable
{
    private Blend? _blend;
    private ColorBlend? _interpolationColors;
    private WrapMode _wrapMode;
    private Matrix _transform = new();
    private SKShader? _cachedShader;

    public GradientBrushState(WrapMode initialWrapMode)
    {
        _wrapMode = initialWrapMode;
    }

    public Blend? RawBlend => _blend;

    public ColorBlend? RawInterpolationColors => _interpolationColors;

    public Matrix RawTransform => _transform;

    public SKShader? CachedShader
    {
        get => _cachedShader;
        set => _cachedShader = value;
    }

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

    public void SetSigmaBellShape(float focus, float scale)
    {
        _blend = GradientShaderHelper.CreateSigmaBellBlend(focus, scale);
        _interpolationColors = null;
        InvalidateShader();
    }

    public void SetBlendTriangularShape(float focus, float scale)
    {
        _blend = GradientShaderHelper.CreateTriangularBlend(focus, scale);
        _interpolationColors = null;
        InvalidateShader();
    }

    public void ResetTransform()
    {
        _transform.Reset();
        InvalidateShader();
    }

    public void MultiplyTransform(Matrix matrix)
    {
        _transform.Multiply(matrix);
        InvalidateShader();
    }

    public void MultiplyTransform(Matrix matrix, MatrixOrder order)
    {
        _transform.Multiply(matrix, order);
        InvalidateShader();
    }

    public void TranslateTransform(float dx, float dy)
    {
        _transform.Translate(dx, dy);
        InvalidateShader();
    }

    public void TranslateTransform(float dx, float dy, MatrixOrder order)
    {
        _transform.Translate(dx, dy, order);
        InvalidateShader();
    }

    public void ScaleTransform(float sx, float sy)
    {
        _transform.Scale(sx, sy);
        InvalidateShader();
    }

    public void ScaleTransform(float sx, float sy, MatrixOrder order)
    {
        _transform.Scale(sx, sy, order);
        InvalidateShader();
    }

    public void RotateTransform(float angle)
    {
        _transform.Rotate(angle);
        InvalidateShader();
    }

    public void RotateTransform(float angle, MatrixOrder order)
    {
        _transform.Rotate(angle, order);
        InvalidateShader();
    }

    public bool TryGetInterpolationTranslucency(out bool hasTranslucent)
    {
        if (_interpolationColors is { Colors: { Length: >= 2 } colors })
        {
            for (int i = 0; i < colors.Length; i++)
            {
                if (colors[i].A < 255)
                {
                    hasTranslucent = true;
                    return true;
                }
            }

            hasTranslucent = false;
            return true;
        }

        hasTranslucent = false;
        return false;
    }

    public void CopyTo(GradientBrushState target)
    {
        target.WrapMode = _wrapMode;
        target.Transform = _transform;
        if (_blend is not null)
        {
            target._blend = new Blend(_blend.Factors.Length)
            {
                Factors = (float[])_blend.Factors.Clone(),
                Positions = (float[])_blend.Positions.Clone(),
            };
        }

        if (_interpolationColors is not null)
        {
            target._interpolationColors = new ColorBlend(_interpolationColors.Colors.Length)
            {
                Colors = (Color[])_interpolationColors.Colors.Clone(),
                Positions = (float[])_interpolationColors.Positions.Clone(),
            };
        }
    }

    public static SKPaint CreateFillPaint(SKShader shader)
        => new()
        {
            Shader = shader,
            Style = SKPaintStyle.Fill,
            IsAntialias = true,
        };

    public void InvalidateShader()
    {
        if (_cachedShader is not null)
        {
            _cachedShader.Dispose();
            _cachedShader = null;
        }
    }

    public void Dispose()
    {
        InvalidateShader();
        _transform.Dispose();
    }
}
