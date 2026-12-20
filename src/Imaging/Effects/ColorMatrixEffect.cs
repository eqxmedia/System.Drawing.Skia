using SkiaSharp;

namespace System.Drawing.Imaging.Effects;

/// <summary>Applies a 5x5 color matrix transformation to a bitmap.</summary>
public class ColorMatrixEffect : Effect
{
    public ColorMatrixEffect(ColorMatrix matrix)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        Matrix = matrix;
    }

    public ColorMatrix Matrix { get; }

    internal override SKColorFilter? CreateColorFilter() => Matrix.CreateSKColorFilter();
}
