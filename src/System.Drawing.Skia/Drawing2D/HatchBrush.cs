using System.Drawing.Internals;
using SkiaSharp;

namespace System.Drawing.Drawing2D;

/// <summary>
/// Defines a rectangular brush with a hatch style, a foreground color, and a background color. This class cannot be inherited.
/// </summary>
public sealed class HatchBrush : Brush
{
    private SKShader? _cachedShader;
    private SKShader? _cachedOffsetShader;

    /// <summary>Initializes a new instance of the <see cref="HatchBrush"/> class with the specified <see cref="Drawing2D.HatchStyle"/> enumeration and foreground color.</summary>
    public HatchBrush(HatchStyle hatchstyle, Color foreColor)
        : this(hatchstyle, foreColor, Color.FromArgb(255, 0, 0, 0))
    {
    }

    /// <summary>Initializes a new instance of the <see cref="HatchBrush"/> class with the specified <see cref="Drawing2D.HatchStyle"/> enumeration, foreground color, and background color.</summary>
    public HatchBrush(HatchStyle hatchstyle, Color foreColor, Color backColor)
    {
        HatchStyle = hatchstyle;
        ForegroundColor = foreColor;
        BackgroundColor = backColor;
        GC.SuppressFinalize(this);
    }

    /// <summary>Gets the hatch style of this <see cref="HatchBrush"/> object.</summary>
    public HatchStyle HatchStyle { get; }

    /// <summary>Gets the color of hatch lines drawn by this <see cref="HatchBrush"/> object.</summary>
    public Color ForegroundColor { get; }

    /// <summary>Gets the color of spaces between the hatch lines drawn by this <see cref="HatchBrush"/> object.</summary>
    public Color BackgroundColor { get; }

    /// <inheritdoc/>
    public override object Clone() => new HatchBrush(HatchStyle, ForegroundColor, BackgroundColor);

    internal override bool HasTranslucentColors => ForegroundColor.A < 255 || BackgroundColor.A < 255;

    internal override SKPaint CreateSKPaint() => CreateSKPaint(compensateHalfPixel: false);

    internal override bool TryGetCachedShader(bool compensateHalfPixel, out SKShader? shader)
    {
        shader = GetOrCreateShader(compensateHalfPixel);
        return true;
    }

    internal SKPaint CreateSKPaint(bool compensateHalfPixel)
    {
        SKShader shader = GetOrCreateShader(compensateHalfPixel);
        return new SKPaint
        {
            Shader = shader,
            Style = SKPaintStyle.Fill,
            IsAntialias = false,
        };
    }

    private SKShader GetOrCreateShader(bool compensateHalfPixel)
    {
        if (_cachedShader is null)
        {
            using SKBitmap tile = HatchPatternFactory.CreateTile(HatchStyle, ForegroundColor, BackgroundColor);
            _cachedShader = SKShader.CreateBitmap(tile, SKShaderTileMode.Repeat, SKShaderTileMode.Repeat);
            GC.ReRegisterForFinalize(this);
        }

        if (compensateHalfPixel)
        {
            return _cachedOffsetShader ??= _cachedShader.WithLocalMatrix(SKMatrix.CreateTranslation(-0.5f, -0.5f));
        }

        return _cachedShader;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        _cachedOffsetShader?.Dispose();
        _cachedOffsetShader = null;
        _cachedShader?.Dispose();
        _cachedShader = null;
        base.Dispose(disposing);
    }
}
