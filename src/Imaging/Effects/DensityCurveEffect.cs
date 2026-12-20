namespace System.Drawing.Imaging.Effects;

/// <summary>Adjusts the density of an image.</summary>
public class DensityCurveEffect : ColorCurveEffect
{
    public DensityCurveEffect(CurveChannel channel, int density)
        : base(channel)
    {
        if (density is < -256 or > 256)
        {
            throw new ArgumentException("Density must be between -256 and 256.", nameof(density));
        }

        Density = density;
    }

    public int Density { get; }

    internal override byte EvaluateChannel(byte value)
        => (byte)Math.Clamp(value + Density, 0, 255);
}
