using System.Drawing.Internals;
using SkiaSharp;

namespace System.Drawing.Imaging.Effects;

/// <summary>Applies a Gaussian blur effect to a bitmap.</summary>
public class BlurEffect : Effect
{
    public BlurEffect(float radius, bool expandEdge)
    {
        if (float.IsNaN(radius) || radius < 0f || radius > 256f)
        {
            throw new ArgumentException("Radius must be between 0 and 256.", nameof(radius));
        }

        Radius = radius;
        ExpandEdge = expandEdge;
    }

    public float Radius { get; }
    public bool ExpandEdge { get; }

    internal override bool UsesSpatialFilter => Radius > 0f;

    internal override SKShaderTileMode EdgeTileMode => ExpandEdge ? SKShaderTileMode.Decal : SKShaderTileMode.Mirror;

    internal override SKImageFilter? CreateImageFilter(SKImageFilter? input)
    {
        if (Radius <= 0f)
        {
            return null;
        }

        float sigma = EffectHelpers.ComputeBlurSigma(Radius);
        return SKImageFilter.CreateBlur(sigma, 0f, EdgeTileMode, input);
    }
}
