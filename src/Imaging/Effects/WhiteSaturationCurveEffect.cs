namespace System.Drawing.Imaging.Effects;

/// <summary>Adjusts the white saturation of an image.</summary>
public class WhiteSaturationCurveEffect : ColorCurveEffect
{
    public WhiteSaturationCurveEffect(CurveChannel channel, int whiteSaturation)
        : base(channel)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(whiteSaturation, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(whiteSaturation, 255);
        WhiteSaturation = whiteSaturation;
    }

    public int WhiteSaturation { get; }

    internal override byte EvaluateChannel(byte value)
        => value >= WhiteSaturation ? (byte)255 : (byte)Math.Clamp(value * 255 / WhiteSaturation, 0, 255);
}
