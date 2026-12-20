using System.Drawing.Internals;

namespace System.Drawing.Imaging.Effects;

/// <summary>Adjusts the highlights of an image.</summary>
public class HighlightCurveEffect : ColorCurveEffect
{
    private readonly double _bias;

    public HighlightCurveEffect(CurveChannel channel, int highlight)
        : base(channel)
    {
        if (highlight is < -100 or > 100)
        {
            throw new ArgumentException("Highlight must be between -100 and 100.", nameof(highlight));
        }

        Highlight = highlight;
        double p = highlight == 0 ? 1.0 : 1.0 / EffectHelpers.ComputeMidtoneGamma(Math.Abs(highlight));
        double a = 1.0 + 2.0 * (p - 1.0);
        _bias = highlight >= 0 ? a : 1.0 / a;
    }

    public int Highlight { get; }

    internal override byte EvaluateChannel(byte value)
    {
        if (Highlight == 0 || value <= 128 || value == 255)
        {
            return value;
        }

        double u = (255.0 - value) / 127.0;
        double mapped = 1.0 - (u / (_bias * (1.0 - u) + u));
        double result = 128.0 + mapped * 127.0;
        return (byte)Math.Clamp((int)Math.Round(result, MidpointRounding.AwayFromZero), 128, 255);
    }
}
