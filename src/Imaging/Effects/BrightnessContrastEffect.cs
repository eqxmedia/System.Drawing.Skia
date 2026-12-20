using System.Drawing.Internals;
using SkiaSharp;

namespace System.Drawing.Imaging.Effects;

/// <summary>Adjusts the brightness and contrast of a bitmap.</summary>
public class BrightnessContrastEffect : Effect
{
    public BrightnessContrastEffect(int brightnessLevel, int contrastLevel)
    {
        if (brightnessLevel is < -255 or > 255)
        {
            throw new ArgumentException("Brightness level must be between -255 and 255.", nameof(brightnessLevel));
        }

        if (contrastLevel is < -100 or > 100)
        {
            throw new ArgumentException("Contrast level must be between -100 and 100.", nameof(contrastLevel));
        }

        BrightnessLevel = brightnessLevel;
        ContrastLevel = contrastLevel;
    }

    public int BrightnessLevel { get; }
    public int ContrastLevel { get; }

    internal override SKColorFilter? CreateColorFilter()
    {
        if (BrightnessLevel == 0 && ContrastLevel == 0)
        {
            return null;
        }

        var lut = new byte[256];
        double halfB = BrightnessLevel * 0.5;

        if (ContrastLevel == 100)
        {
            for (int i = 0; i < 256; i++)
            {
                if (BrightnessLevel >= 255)
                {
                    lut[i] = 255;
                }
                else if (BrightnessLevel <= -255)
                {
                    lut[i] = 0;
                }
                else
                {
                    lut[i] = (i + halfB >= 127.5) ? (byte)255 : (byte)0;
                }
            }
        }
        else
        {
            double slope = ContrastLevel >= 0
                ? 100.0 / (100.0 - ContrastLevel)
                : (100.0 + ContrastLevel) / 100.0;

            for (int i = 0; i < 256; i++)
            {
                double val = slope * (i + halfB - 127.5) + 127.5 + halfB;
                lut[i] = (byte)Math.Clamp((int)Math.Round(val, MidpointRounding.AwayFromZero), 0, 255);
            }
        }

        return SKColorFilter.CreateTable(EffectHelpers.IdentityLut, lut, lut, lut);
    }
}
