using System.Drawing.Internals;

namespace System.Drawing.Imaging.Effects;

/// <summary>Adjusts the midtones of an image.</summary>
public class MidtoneCurveEffect : ColorCurveEffect
{
    private readonly double _gamma;

    public MidtoneCurveEffect(CurveChannel channel, int midtone)
        : base(channel)
    {
        if (midtone is < -100 or > 100)
        {
            throw new ArgumentException("Midtone must be between -100 and 100.", nameof(midtone));
        }

        Midtone = midtone;
        _gamma = EffectHelpers.ComputeMidtoneGamma(midtone);
    }

    public int Midtone { get; }

    internal override byte EvaluateChannel(byte value)
    {
        if (Midtone == 0 || value == 0 || value == 255)
        {
            return value;
        }

        double mapped = Math.Pow(value / 255.0, _gamma);
        return (byte)Math.Clamp((int)Math.Round(mapped * 255.0, MidpointRounding.AwayFromZero), 0, 255);
    }
}
