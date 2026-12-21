using System.Drawing.Internals;
using SkiaSharp;

namespace System.Drawing.Imaging.Effects;

/// <summary>Sharpens a bitmap.</summary>
public class SharpenEffect : Effect
{
    public SharpenEffect(float radius, float amount)
    {
        if (float.IsNaN(radius) || radius < 0f || radius > 256f)
        {
            throw new ArgumentException("Radius must be between 0 and 256.", nameof(radius));
        }

        if (float.IsNaN(amount) || amount < 0f || amount > 100f)
        {
            throw new ArgumentException("Amount must be between 0 and 100.", nameof(amount));
        }

        Radius = radius;
        Amount = amount;
    }

    public float Radius { get; }
    public float Amount { get; }

    internal override bool UsesSpatialFilter => Amount > 0f && Radius > 0.5f;

    internal override SKShaderTileMode EdgeTileMode => SKShaderTileMode.Mirror;

    internal override SKImageFilter? CreateImageFilter(SKImageFilter? input)
    {
        if (Amount <= 0f || Radius <= 0.5f)
        {
            return null;
        }

        float sigma = EffectHelpers.ComputeBlurSigma(Radius);
        float k = Amount / (250f - 2f * Amount);

        using var blurred = SKImageFilter.CreateBlur(sigma, 0f, SKShaderTileMode.Mirror, input);
        return SKImageFilter.CreateArithmetic(
            k1: 0f,
            k2: 1f + k,
            k3: -k,
            k4: 0f,
            enforcePMColor: true,
            background: blurred,
            foreground: input);
    }
}
