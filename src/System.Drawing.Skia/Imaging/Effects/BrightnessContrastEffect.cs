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

        double halfB = BrightnessLevel * 0.5;
        byte[] lut = ContrastLevel == 100
            ? BuildMaxContrastLut(halfB)
            : BuildStandardLut(halfB);

        return SKColorFilter.CreateTable(EffectHelpers.IdentityLut, lut, lut, lut);
    }

    private byte[] BuildMaxContrastLut(double halfB)
    {
        var lut = new byte[256];
        if (BrightnessLevel >= 255)
        {
            Array.Fill(lut, (byte)255);
            return lut;
        }

        if (BrightnessLevel <= -255)
        {
            return lut;
        }

        for (int i = 0; i < 256; i++)
        {
            lut[i] = (i + halfB >= 127.5) ? (byte)255 : (byte)0;
        }

        return lut;
    }

    private byte[] BuildStandardLut(double halfB)
    {
        var lut = new byte[256];
        double slope = ContrastLevel >= 0
            ? 100.0 / (100.0 - ContrastLevel)
            : (100.0 + ContrastLevel) / 100.0;

        for (int i = 0; i < 256; i++)
        {
            double val = slope * (i + halfB - 127.5) + 127.5 + halfB;
            lut[i] = (byte)Math.Clamp((int)Math.Round(val, MidpointRounding.AwayFromZero), 0, 255);
        }

        return lut;
    }
}
