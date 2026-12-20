namespace System.Drawing.Imaging.Effects;

/// <summary>Applies a vivid saturation enhancement effect to a bitmap.</summary>
public sealed class VividEffect : ColorMatrixEffect
{
    public VividEffect()
        : base(new ColorMatrix(
        [
            [1.2f, -0.1f, -0.1f, 0f, 0f],
            [-0.1f, 1.2f, -0.1f, 0f, 0f],
            [-0.1f, -0.1f, 1.2f, 0f, 0f],
            [0f, 0f, 0f, 1f, 0f],
            [0f, 0f, 0f, 0f, 1f],
        ]))
    {
    }
}
