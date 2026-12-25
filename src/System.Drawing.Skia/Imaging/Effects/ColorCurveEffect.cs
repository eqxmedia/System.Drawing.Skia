using System.Drawing.Internals;
using SkiaSharp;

namespace System.Drawing.Imaging.Effects;

/// <summary>
/// Base class for color curve adjustments.
/// </summary>
public abstract class ColorCurveEffect : Effect
{
    private const int TableLength = 256;

    private protected ColorCurveEffect(CurveChannel channel)
    {
        Channel = channel;
    }

    /// <summary>Gets the color channel to adjust.</summary>
    public CurveChannel Channel { get; }

    internal abstract byte EvaluateChannel(byte value);

    internal override SKColorFilter? CreateColorFilter()
    {
        var lut = new byte[TableLength];
        for (int i = 0; i < TableLength; i++)
        {
            lut[i] = EvaluateChannel((byte)i);
        }

        byte[] id = EffectHelpers.IdentityLut;
        return Channel switch
        {
            CurveChannel.Red => SKColorFilter.CreateTable(id, lut, id, id),
            CurveChannel.Green => SKColorFilter.CreateTable(id, id, lut, id),
            CurveChannel.Blue => SKColorFilter.CreateTable(id, id, id, lut),
            _ => SKColorFilter.CreateTable(id, lut, lut, lut),
        };
    }
}
