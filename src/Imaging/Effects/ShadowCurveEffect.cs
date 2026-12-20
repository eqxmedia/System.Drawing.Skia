using System.Drawing.Internals;

namespace System.Drawing.Imaging.Effects;

/// <summary>Adjusts the shadows of an image.</summary>
public class ShadowCurveEffect : ColorCurveEffect
{
    private readonly double _bias;

    public ShadowCurveEffect(CurveChannel channel, int shadow)
        : base(channel)
    {
        if (shadow is < -100 or > 100)
        {
            throw new ArgumentException("Shadow must be between -100 and 100.", nameof(shadow));
        }

        Shadow = shadow;
        double p = shadow == 0 ? 1.0 : 1.0 / EffectHelpers.ComputeMidtoneGamma(Math.Abs(shadow));
        double a = 1.0 + 2.0 * (p - 1.0);
        _bias = shadow >= 0 ? 1.0 / a : a;
    }

    public int Shadow { get; }

    internal override byte EvaluateChannel(byte value)
    {
        if (Shadow == 0 || value == 0 || value >= 128)
        {
            return value;
        }

        double u = value / 128.0;
        double mapped = u / (_bias * (1.0 - u) + u);
        return (byte)Math.Clamp((int)Math.Round(mapped * 128.0, MidpointRounding.AwayFromZero), 0, 128);
    }
}
