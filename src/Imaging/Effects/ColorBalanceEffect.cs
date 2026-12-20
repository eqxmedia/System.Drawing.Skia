using SkiaSharp;

namespace System.Drawing.Imaging.Effects;

/// <summary>Adjusts the relative proportions of red, green, and blue in a bitmap.</summary>
public class ColorBalanceEffect : Effect
{
    public ColorBalanceEffect(int cyanRed, int magentaGreen, int yellowBlue)
    {
        if (cyanRed is < -100 or > 100)
        {
            throw new ArgumentException("CyanRed must be between -100 and 100.", nameof(cyanRed));
        }

        if (magentaGreen is < -100 or > 100)
        {
            throw new ArgumentException("MagentaGreen must be between -100 and 100.", nameof(magentaGreen));
        }

        if (yellowBlue is < -100 or > 100)
        {
            throw new ArgumentException("YellowBlue must be between -100 and 100.", nameof(yellowBlue));
        }

        CyanRed = cyanRed;
        MagentaGreen = magentaGreen;
        YellowBlue = yellowBlue;
    }

    public int CyanRed { get; }
    public int MagentaGreen { get; }
    public int YellowBlue { get; }

    internal override SKColorFilter? CreateColorFilter()
    {
        if (CyanRed == 0 && MagentaGreen == 0 && YellowBlue == 0)
        {
            return null;
        }

        float r = (100f + CyanRed) / 100f;
        float g = (100f + MagentaGreen) / 100f;
        float b = (100f + YellowBlue) / 100f;
        return SKColorFilter.CreateColorMatrix(
        [
            r, 0f, 0f, 0f, 0f,
            0f, g, 0f, 0f, 0f,
            0f, 0f, b, 0f, 0f,
            0f, 0f, 0f, 1f, 0f,
        ]);
    }
}
