using System.Drawing.Drawing2D;
using SkiaSharp;

namespace System.Drawing.Internals;

internal sealed class GraphicsPaintCache : IDisposable
{
    private SKPaint? _reusableFillPaint;
    private SKColor _reusableFillColor;
    private bool _reusableFillAntialias;
    private SKBlendMode _reusableFillBlendMode;
    private bool _reusableFillGamma;

    private SKPaint? _reusableShaderFillPaint;
    private SKShader? _reusableShader;
    private bool _reusableShaderAntialias;
    private SKBlendMode _reusableShaderBlendMode;
    private bool _reusableShaderGamma;

    private SKPaint? _reusableStrokePaint;
    private SKColor _reusableStrokeColor;
    private float _reusableStrokeWidth;
    private bool _reusableStrokeAntialias;
    private SKStrokeCap _reusableStrokeCap;
    private SKStrokeJoin _reusableStrokeJoin;
    private float _reusableStrokeMiter;
    private SKPathEffect? _reusableStrokePathEffect;
    private SKBlendMode _reusableStrokeBlendMode;
    private bool _reusableStrokeGamma;

    public SKPaint AcquireFillPaint(
        Brush brush,
        bool isAntialias,
        bool compensateHalfPixel,
        CompositingMode compositingMode,
        bool gammaCompositingEnabled,
        bool allowGammaCompositing,
        out bool ownsPaint)
    {
        var context = new FillPaintContext(
            isAntialias,
            compensateHalfPixel,
            new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None),
            compositingMode,
            gammaCompositingEnabled,
            allowGammaCompositing);
        return AcquireFillPaint(brush, in context, out ownsPaint);
    }

    public SKPaint AcquireFillPaint(
        Brush brush,
        in FillPaintContext context,
        out bool ownsPaint)
    {
        bool isSourceCopy = context.CompositingMode == CompositingMode.SourceCopy;
        SKBlendMode blendMode = isSourceCopy ? SKBlendMode.Src : SKBlendMode.SrcOver;
        SKBlender? gammaBlender = !isSourceCopy && context.AllowGammaCompositing && brush.HasTranslucentColors && context.GammaCompositingEnabled
            ? GammaCompositingHelper.SrcOverBlender
            : null;
        if (brush is SolidBrush solidBrush)
        {
            ownsPaint = false;
            return AcquireReusableSolidFillPaint(solidBrush.Color.ToSKColor(), context.IsAntialias, blendMode, gammaBlender);
        }

        if (brush.TryGetCachedShader(context.CompensateHalfPixel, out SKShader? cachedShader) && cachedShader is not null)
        {
            ownsPaint = false;
            return AcquireReusableShaderFillPaint(cachedShader, context.IsAntialias, blendMode, gammaBlender);
        }

        ownsPaint = true;
        return CreateNonSolidFillPaint(brush, in context, isSourceCopy, gammaBlender);
    }

    public SKPaint AcquireStrokePaint(
        Pen pen,
        bool antialias,
        float deviceScale,
        CompositingMode compositingMode,
        bool gammaCompositingEnabled,
        out bool ownsPaint)
    {
        bool isSourceCopy = compositingMode == CompositingMode.SourceCopy;
        SKBlendMode blendMode = isSourceCopy ? SKBlendMode.Src : SKBlendMode.SrcOver;
        SKBlender? gammaBlender = !isSourceCopy && pen.HasTranslucentColors && gammaCompositingEnabled
            ? GammaCompositingHelper.SrcOverBlender
            : null;

        if (pen.TryGetReusableStrokeSettings(antialias, deviceScale, out ReusableStrokeSettings settings))
        {
            ownsPaint = false;
            return AcquireReusableStrokePaint(in settings, antialias, blendMode, gammaBlender);
        }

        ownsPaint = true;
        return CreateNonReusableStrokePaint(pen, antialias, deviceScale, isSourceCopy, gammaBlender);
    }

    private SKPaint AcquireReusableSolidFillPaint(SKColor color, bool isAntialias, SKBlendMode blendMode, SKBlender? gammaBlender)
    {
        bool useGamma = gammaBlender is not null;
        SKPaint? paint = _reusableFillPaint;
        if (paint is null)
        {
            paint = new SKPaint
            {
                Style = SKPaintStyle.Fill,
                Color = color,
                IsAntialias = isAntialias,
            };
            ApplyReusableCompositing(paint, blendMode, gammaBlender);

            _reusableFillPaint = paint;
            _reusableFillColor = color;
            _reusableFillAntialias = isAntialias;
            _reusableFillBlendMode = blendMode;
            _reusableFillGamma = useGamma;
            return paint;
        }

        if (_reusableFillColor != color)
        {
            paint.Color = color;
            _reusableFillColor = color;
        }

        if (_reusableFillAntialias != isAntialias)
        {
            paint.IsAntialias = isAntialias;
            _reusableFillAntialias = isAntialias;
        }

        if (_reusableFillGamma != useGamma || _reusableFillBlendMode != blendMode)
        {
            ApplyReusableCompositing(paint, blendMode, gammaBlender);
            _reusableFillGamma = useGamma;
            _reusableFillBlendMode = blendMode;
        }

        return paint;
    }

    private SKPaint AcquireReusableShaderFillPaint(SKShader shader, bool isAntialias, SKBlendMode blendMode, SKBlender? gammaBlender)
    {
        bool useGamma = gammaBlender is not null;
        SKPaint? paint = _reusableShaderFillPaint;
        if (paint is null)
        {
            paint = new SKPaint
            {
                Style = SKPaintStyle.Fill,
                Shader = shader,
                IsAntialias = isAntialias,
            };
            ApplyReusableCompositing(paint, blendMode, gammaBlender);

            _reusableShaderFillPaint = paint;
            _reusableShader = shader;
            _reusableShaderAntialias = isAntialias;
            _reusableShaderBlendMode = blendMode;
            _reusableShaderGamma = useGamma;
            return paint;
        }

        if (!ReferenceEquals(_reusableShader, shader))
        {
            paint.Shader = shader;
            _reusableShader = shader;
        }

        if (_reusableShaderAntialias != isAntialias)
        {
            paint.IsAntialias = isAntialias;
            _reusableShaderAntialias = isAntialias;
        }

        if (_reusableShaderGamma != useGamma || _reusableShaderBlendMode != blendMode)
        {
            ApplyReusableCompositing(paint, blendMode, gammaBlender);
            _reusableShaderGamma = useGamma;
            _reusableShaderBlendMode = blendMode;
        }

        return paint;
    }

    private static SKPaint CreateNonSolidFillPaint(
        Brush brush,
        in FillPaintContext context,
        bool isSourceCopy,
        SKBlender? gammaBlender)
    {
        SKPaint created = brush switch
        {
            HatchBrush hatchBrush => hatchBrush.CreateSKPaint(context.CompensateHalfPixel),
            TextureBrush textureBrush => textureBrush.CreateSKPaint(context.CompensateHalfPixel, context.Sampling),
            _ => brush.CreateSKPaint(),
        };
        created.IsAntialias = context.IsAntialias;
        ApplyCreatedCompositing(created, isSourceCopy, gammaBlender);
        return created;
    }

    private SKPaint AcquireReusableStrokePaint(
        in ReusableStrokeSettings settings,
        bool antialias,
        SKBlendMode blendMode,
        SKBlender? gammaBlender)
    {
        SKPaint? paint = _reusableStrokePaint;
        if (paint is null)
        {
            return CreateReusableStrokePaint(in settings, antialias, blendMode, gammaBlender);
        }

        UpdateReusableStrokePaint(paint, in settings, antialias, blendMode, gammaBlender);
        return paint;
    }

    private SKPaint CreateReusableStrokePaint(
        in ReusableStrokeSettings settings,
        bool antialias,
        SKBlendMode blendMode,
        SKBlender? gammaBlender)
    {
        bool useGamma = gammaBlender is not null;
        var paint = new SKPaint
        {
            Style = SKPaintStyle.Stroke,
            Color = settings.Color,
            StrokeWidth = settings.StrokeWidth,
            IsAntialias = antialias,
            StrokeCap = settings.Cap,
            StrokeJoin = settings.Join,
            StrokeMiter = settings.MiterLimit,
            PathEffect = settings.PathEffect,
        };
        ApplyReusableCompositing(paint, blendMode, gammaBlender);

        _reusableStrokePaint = paint;
        _reusableStrokeColor = settings.Color;
        _reusableStrokeWidth = settings.StrokeWidth;
        _reusableStrokeAntialias = antialias;
        _reusableStrokeCap = settings.Cap;
        _reusableStrokeJoin = settings.Join;
        _reusableStrokeMiter = settings.MiterLimit;
        _reusableStrokePathEffect = settings.PathEffect;
        _reusableStrokeBlendMode = blendMode;
        _reusableStrokeGamma = useGamma;
        return paint;
    }

    private void UpdateReusableStrokePaint(
        SKPaint paint,
        in ReusableStrokeSettings settings,
        bool antialias,
        SKBlendMode blendMode,
        SKBlender? gammaBlender)
    {
        if (_reusableStrokeColor != settings.Color)
        {
            paint.Color = settings.Color;
            _reusableStrokeColor = settings.Color;
        }

        if (MathF.Abs(_reusableStrokeWidth - settings.StrokeWidth) >= 1e-6f)
        {
            paint.StrokeWidth = settings.StrokeWidth;
            _reusableStrokeWidth = settings.StrokeWidth;
        }

        if (_reusableStrokeAntialias != antialias)
        {
            paint.IsAntialias = antialias;
            _reusableStrokeAntialias = antialias;
        }

        if (_reusableStrokeCap != settings.Cap)
        {
            paint.StrokeCap = settings.Cap;
            _reusableStrokeCap = settings.Cap;
        }

        if (_reusableStrokeJoin != settings.Join)
        {
            paint.StrokeJoin = settings.Join;
            _reusableStrokeJoin = settings.Join;
        }

        if (MathF.Abs(_reusableStrokeMiter - settings.MiterLimit) >= 1e-6f)
        {
            paint.StrokeMiter = settings.MiterLimit;
            _reusableStrokeMiter = settings.MiterLimit;
        }

        if (!ReferenceEquals(_reusableStrokePathEffect, settings.PathEffect))
        {
            paint.PathEffect = settings.PathEffect;
            _reusableStrokePathEffect = settings.PathEffect;
        }

        bool useGamma = gammaBlender is not null;
        if (_reusableStrokeGamma != useGamma || _reusableStrokeBlendMode != blendMode)
        {
            ApplyReusableCompositing(paint, blendMode, gammaBlender);
            _reusableStrokeGamma = useGamma;
            _reusableStrokeBlendMode = blendMode;
        }
    }

    private static SKPaint CreateNonReusableStrokePaint(
        Pen pen,
        bool antialias,
        float deviceScale,
        bool isSourceCopy,
        SKBlender? gammaBlender)
    {
        SKPaint createdStroke = pen.CreateSKPaint(antialias, deviceScale);
        ApplyCreatedCompositing(createdStroke, isSourceCopy, gammaBlender);
        return createdStroke;
    }

    private static void ApplyReusableCompositing(SKPaint paint, SKBlendMode blendMode, SKBlender? gammaBlender)
    {
        if (gammaBlender is not null)
        {
            paint.Blender = gammaBlender;
        }
        else
        {
            paint.Blender = null;
            paint.BlendMode = blendMode;
        }
    }

    private static void ApplyCreatedCompositing(SKPaint paint, bool isSourceCopy, SKBlender? gammaBlender)
    {
        if (gammaBlender is not null)
        {
            paint.Blender = gammaBlender;
        }
        else if (isSourceCopy)
        {
            paint.BlendMode = SKBlendMode.Src;
        }
    }

    public void Dispose()
    {
        _reusableFillPaint?.Dispose();
        _reusableFillPaint = null;
        _reusableShaderFillPaint?.Dispose();
        _reusableShaderFillPaint = null;
        _reusableShader = null;
        _reusableStrokePaint?.Dispose();
        _reusableStrokePaint = null;
        _reusableStrokePathEffect = null;
    }
}
