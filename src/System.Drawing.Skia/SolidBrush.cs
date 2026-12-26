using SkiaSharp;

namespace System.Drawing;

public sealed class SolidBrush : Brush
{
    /// <summary>Initializes a new <see cref="SolidBrush"/> object of the specified color.</summary>
    public SolidBrush(Color color)
    {
        Color = color;
        GC.SuppressFinalize(this);
    }

    /// <summary>Gets or sets the color of this <see cref="SolidBrush"/> object.</summary>
    public Color Color { get; set; }

    /// <inheritdoc/>
    public override object Clone() => new SolidBrush(Color);

    /// <inheritdoc/>
    protected override void Dispose(bool disposing) => base.Dispose(disposing);

    internal override bool HasTranslucentColors => Color.A is > 0 and < 255;

    internal override SKPaint CreateSKPaint() => new()
    {
        Color = Color.ToSKColor(),
        Style = SKPaintStyle.Fill,
        IsAntialias = true
    };
}
