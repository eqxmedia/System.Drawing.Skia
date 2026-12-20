namespace System.Drawing.Imaging.Effects;

/// <summary>Inverts the colors of a bitmap.</summary>
public sealed class InvertEffect : ColorMatrixEffect
{
    public InvertEffect()
        : base(new ColorMatrix(
        [
            [-1f, 0f, 0f, 0f, 0f],
            [0f, -1f, 0f, 0f, 0f],
            [0f, 0f, -1f, 0f, 0f],
            [0f, 0f, 0f, 1f, 0f],
            [1f, 1f, 1f, 1f, 1f],
        ]))
    {
    }
}
