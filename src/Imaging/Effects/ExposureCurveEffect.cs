namespace System.Drawing.Imaging.Effects;

/// <summary>Adjusts the exposure of an image.</summary>
public class ExposureCurveEffect : ColorCurveEffect
{
    public ExposureCurveEffect(CurveChannel channel, int exposure)
        : base(channel)
    {
        if (exposure is < -256 or > 256)
        {
            throw new ArgumentException("Exposure must be between -256 and 256.", nameof(exposure));
        }

        Exposure = exposure;
    }

    public int Exposure { get; }

    internal override byte EvaluateChannel(byte value)
        => (byte)Math.Clamp(value + Exposure, 0, 255);
}
