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
        bool isSourceCopy = compositingMode == CompositingMode.SourceCopy;
        SKBlendMode blendMode = isSourceCopy ? SKBlendMode.Src : SKBlendMode.SrcOver;
        SKBlender? gammaBlender = !isSourceCopy && allowGammaCompositing && brush.HasTranslucentColors && gammaCompositingEnabled
            ? GammaCompositingHelper.SrcOverBlender
            : null;
        bool useGamma = gammaBlender is not null;

        if (brush is SolidBrush solidBrush)
        {
            SKColor color = solidBrush.Color.ToSKColor();
            SKPaint? paint = _reusableFillPaint;
            if (paint is null)
            {
                paint = new SKPaint
                {
                    Style = SKPaintStyle.Fill,
                    Color = color,
                    IsAntialias = isAntialias,
                };
                if (useGamma)
                {
                    paint.Blender = gammaBlender;
                }
                else
                {
                    paint.BlendMode = blendMode;
                }

                _reusableFillPaint = paint;
                _reusableFillColor = color;
                _reusableFillAntialias = isAntialias;
                _reusableFillBlendMode = blendMode;
                _reusableFillGamma = useGamma;
            }
            else
            {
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
                    if (useGamma)
                    {
                        paint.Blender = gammaBlender;
                    }
                    else
                    {
                        paint.Blender = null;
                        paint.BlendMode = blendMode;
                    }

                    _reusableFillGamma = useGamma;
                    _reusableFillBlendMode = blendMode;
                }
            }

            ownsPaint = false;
            return paint;
        }

        SKPaint created = brush switch
        {
            HatchBrush hatchBrush => hatchBrush.CreateSKPaint(compensateHalfPixel),
            TextureBrush textureBrush => textureBrush.CreateSKPaint(compensateHalfPixel),
            _ => brush.CreateSKPaint(),
        };
        created.IsAntialias = isAntialias;
        if (useGamma)
        {
            created.Blender = gammaBlender;
        }
        else if (isSourceCopy)
        {
            created.BlendMode = SKBlendMode.Src;
        }

        ownsPaint = true;
        return created;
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
        bool useGamma = gammaBlender is not null;

        if (pen.TryGetReusableStrokeSettings(
                antialias,
                deviceScale,
                out SKColor color,
                out float strokeWidth,
                out SKStrokeCap cap,
                out SKStrokeJoin join,
                out float miterLimit,
                out SKPathEffect? pathEffect))
        {
            SKPaint? paint = _reusableStrokePaint;
            if (paint is null)
            {
                paint = new SKPaint
                {
                    Style = SKPaintStyle.Stroke,
                    Color = color,
                    StrokeWidth = strokeWidth,
                    IsAntialias = antialias,
                    StrokeCap = cap,
                    StrokeJoin = join,
                    StrokeMiter = miterLimit,
                    PathEffect = pathEffect,
                };
                if (useGamma)
                {
                    paint.Blender = gammaBlender;
                }
                else
                {
                    paint.BlendMode = blendMode;
                }

                _reusableStrokePaint = paint;
                _reusableStrokeColor = color;
                _reusableStrokeWidth = strokeWidth;
                _reusableStrokeAntialias = antialias;
                _reusableStrokeCap = cap;
                _reusableStrokeJoin = join;
                _reusableStrokeMiter = miterLimit;
                _reusableStrokePathEffect = pathEffect;
                _reusableStrokeBlendMode = blendMode;
                _reusableStrokeGamma = useGamma;
            }
            else
            {
                if (_reusableStrokeColor != color)
                {
                    paint.Color = color;
                    _reusableStrokeColor = color;
                }

                if (_reusableStrokeWidth != strokeWidth)
                {
                    paint.StrokeWidth = strokeWidth;
                    _reusableStrokeWidth = strokeWidth;
                }

                if (_reusableStrokeAntialias != antialias)
                {
                    paint.IsAntialias = antialias;
                    _reusableStrokeAntialias = antialias;
                }

                if (_reusableStrokeCap != cap)
                {
                    paint.StrokeCap = cap;
                    _reusableStrokeCap = cap;
                }

                if (_reusableStrokeJoin != join)
                {
                    paint.StrokeJoin = join;
                    _reusableStrokeJoin = join;
                }

                if (_reusableStrokeMiter != miterLimit)
                {
                    paint.StrokeMiter = miterLimit;
                    _reusableStrokeMiter = miterLimit;
                }

                if (!ReferenceEquals(_reusableStrokePathEffect, pathEffect))
                {
                    paint.PathEffect = pathEffect;
                    _reusableStrokePathEffect = pathEffect;
                }

                if (_reusableStrokeGamma != useGamma || _reusableStrokeBlendMode != blendMode)
                {
                    if (useGamma)
                    {
                        paint.Blender = gammaBlender;
                    }
                    else
                    {
                        paint.Blender = null;
                        paint.BlendMode = blendMode;
                    }

                    _reusableStrokeGamma = useGamma;
                    _reusableStrokeBlendMode = blendMode;
                }
            }

            ownsPaint = false;
            return paint;
        }

        ownsPaint = true;
        SKPaint createdStroke = pen.CreateSKPaint(antialias, deviceScale);
        if (useGamma)
        {
            createdStroke.Blender = gammaBlender;
        }
        else if (isSourceCopy)
        {
            createdStroke.BlendMode = SKBlendMode.Src;
        }

        return createdStroke;
    }

    public void Dispose()
    {
        _reusableFillPaint?.Dispose();
        _reusableFillPaint = null;
        _reusableStrokePaint?.Dispose();
        _reusableStrokePaint = null;
        _reusableStrokePathEffect = null;
    }
}
