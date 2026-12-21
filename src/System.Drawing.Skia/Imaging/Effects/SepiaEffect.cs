namespace System.Drawing.Imaging.Effects;

/// <summary>Applies a sepia tone color matrix effect to a bitmap.</summary>
public sealed class SepiaEffect : ColorMatrixEffect
{
    public SepiaEffect()
        : base(new ColorMatrix(
        [
            [0.393f, 0.349f, 0.272f, 0f, 0f],
            [0.769f, 0.686f, 0.534f, 0f, 0f],
            [0.189f, 0.168f, 0.131f, 0f, 0f],
            [0f, 0f, 0f, 1f, 0f],
            [0f, 0f, 0f, 0f, 1f],
        ]))
    {
    }
}
