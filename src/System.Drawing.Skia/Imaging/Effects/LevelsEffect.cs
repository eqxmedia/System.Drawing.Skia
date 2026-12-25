using System.Drawing.Internals;
using SkiaSharp;

namespace System.Drawing.Imaging.Effects;

/// <summary>Adjusts the highlight, midtone, and shadow levels of a bitmap.</summary>
public class LevelsEffect : Effect
{
    private const int TableLength = 256;

    public LevelsEffect(int highlight, int midtone, int shadow)
    {
        if (highlight is < 0 or > 100)
        {
            throw new ArgumentException("Highlight must be between 0 and 100.", nameof(highlight));
        }

        if (midtone is < -100 or > 100)
        {
            throw new ArgumentException("Midtone must be between -100 and 100.", nameof(midtone));
        }

        if (shadow is < 0 or > 100)
        {
            throw new ArgumentException("Shadow must be between 0 and 100.", nameof(shadow));
        }

        Highlight = highlight;
        Midtone = midtone;
        Shadow = shadow;
    }

    public int Highlight { get; }
    public int Midtone { get; }
    public int Shadow { get; }

    internal override SKColorFilter? CreateColorFilter()
    {
        if (Highlight == 100 && Midtone == 0 && Shadow == 0)
        {
            return null;
        }

        var lut = new byte[TableLength];
        double low = Shadow / 100.0;
        double high = Highlight / 100.0;
        double gamma = EffectHelpers.ComputeMidtoneGamma(Midtone);

        for (int i = 0; i < TableLength; i++)
        {
            double x = i / 255.0;
            double v;
            if (high <= low)
            {
                v = x >= high ? 1.0 : 0.0;
            }
            else
            {
                v = Math.Clamp((x - low) / (high - low), 0.0, 1.0);
            }

            double mapped;
            if (v <= 0.0)
            {
                mapped = 0.0;
            }
            else if (v >= 1.0)
            {
                mapped = 1.0;
            }
            else
            {
                mapped = Math.Pow(v, gamma);
            }

            lut[i] = (byte)Math.Clamp((int)Math.Round(mapped * 255.0, MidpointRounding.AwayFromZero), 0, 255);
        }

        return SKColorFilter.CreateTable(EffectHelpers.IdentityLut, lut, lut, lut);
    }
}
