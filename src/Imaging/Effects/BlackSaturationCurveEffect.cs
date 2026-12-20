namespace System.Drawing.Imaging.Effects;

/// <summary>Adjusts the black saturation of an image.</summary>
public class BlackSaturationCurveEffect : ColorCurveEffect
{
    public BlackSaturationCurveEffect(CurveChannel channel, int blackSaturation)
        : base(channel)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(blackSaturation, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(blackSaturation, 254);
        BlackSaturation = blackSaturation;
    }

    public int BlackSaturation { get; }

    internal override byte EvaluateChannel(byte value)
        => value <= BlackSaturation ? (byte)0 : (byte)Math.Clamp((value - BlackSaturation) * 255 / (255 - BlackSaturation), 0, 255);
}
