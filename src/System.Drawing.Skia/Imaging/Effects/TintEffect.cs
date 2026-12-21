using System.Drawing.Internals;
using SkiaSharp;

namespace System.Drawing.Imaging.Effects;

/// <summary>Applies a tint adjustment to a bitmap.</summary>
public class TintEffect : Effect
{
    public TintEffect(Color color, int amount)
        : this(
            (int)color.GetHue(),
            color.IsEmpty || color == Color.White ? 0 : amount)
    {
    }

    public TintEffect(int hue, int amount)
    {
        if (hue is < 0 or > 360)
        {
            throw new ArgumentOutOfRangeException(nameof(hue));
        }

        if (amount is < -100 or > 100)
        {
            throw new ArgumentException("Amount must be between -100 and 100.", nameof(amount));
        }

        Hue = hue == 360 ? 0 : hue;
        Amount = amount;
    }

    public int Hue { get; }
    public int Amount { get; }

    internal override SKColorFilter? CreateColorFilter()
        => EffectHelpers.CreateTintColorFilter(Hue, Amount);
}
