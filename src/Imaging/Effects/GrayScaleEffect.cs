namespace System.Drawing.Imaging.Effects;

/// <summary>Converts a bitmap to grayscale.</summary>
public sealed class GrayScaleEffect : ColorMatrixEffect
{
    public GrayScaleEffect()
        : base(new ColorMatrix(
        [
            [0.299f, 0.299f, 0.299f, 0f, 0f],
            [0.587f, 0.587f, 0.587f, 0f, 0f],
            [0.114f, 0.114f, 0.114f, 0f, 0f],
            [0f, 0f, 0f, 1f, 0f],
            [0f, 0f, 0f, 0f, 1f],
        ]))
    {
    }
}
