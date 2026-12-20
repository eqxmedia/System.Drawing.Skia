using System.Drawing.Internals;

namespace System.Drawing.Imaging.Effects;

/// <summary>Adjusts the contrast of an image.</summary>
public class ContrastCurveEffect : ColorCurveEffect
{
    private readonly double _bias;

    public ContrastCurveEffect(CurveChannel channel, int contrast)
        : base(channel)
    {
        if (contrast is < -100 or > 100)
        {
            throw new ArgumentException("Contrast must be between -100 and 100.", nameof(contrast));
        }

        Contrast = contrast;
        double p = contrast == 0 ? 1.0 : 1.0 / EffectHelpers.ComputeMidtoneGamma(Math.Abs(contrast));
        double a = 1.0 + 2.74 * (p - 1.0);
        _bias = contrast >= 0 ? a : 1.0 / a;
    }

    public int Contrast { get; }

    internal override byte EvaluateChannel(byte value)
    {
        if (Contrast == 0 || value == 0 || value == 255)
        {
            return value;
        }

        double norm = value / 255.0;
        double adjusted;
        if (norm < 0.5)
        {
            double u = norm * 2.0;
            adjusted = 0.5 * (u / (_bias * (1.0 - u) + u));
        }
        else
        {
            double u = (1.0 - norm) * 2.0;
            adjusted = 1.0 - 0.5 * (u / (_bias * (1.0 - u) + u));
        }

        return (byte)Math.Clamp((int)Math.Round(adjusted * 255.0, MidpointRounding.AwayFromZero), 0, 255);
    }
}
