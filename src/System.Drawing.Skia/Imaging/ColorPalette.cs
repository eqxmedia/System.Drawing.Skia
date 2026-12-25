using SkiaSharp;

namespace System.Drawing.Imaging;

/// <summary>
/// Defines an array of colors that make up a color palette. The colors are 32-bit ARGB colors. Not inheritable.
/// </summary>
public sealed class ColorPalette
{
    /// <summary>Initializes a new instance of the <see cref="ColorPalette"/> class using custom colors.</summary>
    public ColorPalette(Color[] customColors)
    {
        ArgumentNullException.ThrowIfNull(customColors);
        Entries = (Color[])customColors.Clone();
        Flags = ComputeFlags(Entries);
    }

    /// <summary>Initializes a new instance of the <see cref="ColorPalette"/> class using a fixed palette type.</summary>
    public ColorPalette(PaletteType fixedPaletteType)
    {
        Entries = BuildFixedPalette(fixedPaletteType);
        Flags = fixedPaletteType == PaletteType.FixedBlackAndWhite
            ? (int)PaletteFlags.GrayScale
            : (int)PaletteFlags.Halftone;
    }

    internal ColorPalette(int flags, Color[] entries)
    {
        Flags = flags;
        Entries = entries;
    }

    /// <summary>Gets a value that specifies how to interpret the color information in the array of colors.</summary>
    public int Flags { get; }

    /// <summary>Gets an array of <see cref="Color"/> structures.</summary>
    public Color[] Entries { get; }

    /// <summary>Creates an optimal palette for the specified bitmap.</summary>
    public static ColorPalette CreateOptimalPalette(int colors, bool useTransparentColor, Bitmap bitmap)
    {
        ArgumentNullException.ThrowIfNull(bitmap);
        ArgumentOutOfRangeException.ThrowIfLessThan(colors, 2);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(colors, 256);

        var palette = new List<Color>(colors);
        if (useTransparentColor)
        {
            palette.Add(Color.Transparent);
        }

        if (bitmap.NativeBitmap is { } skBitmap)
        {
            Dictionary<uint, int> counts = SampleColorFrequencies(skBitmap);
            foreach (KeyValuePair<uint, int> kv in counts.OrderByDescending(k => k.Value))
            {
                if (palette.Count >= colors)
                {
                    break;
                }

                palette.Add(Color.FromArgb(unchecked((int)kv.Key)));
            }
        }

        while (palette.Count < colors)
        {
            palette.Add(Color.Black);
        }

        return new ColorPalette(palette.ToArray());
    }

    private static Dictionary<uint, int> SampleColorFrequencies(SKBitmap skBitmap)
    {
        var counts = new Dictionary<uint, int>();
        int stepX = Math.Max(1, skBitmap.Width / 64);
        int stepY = Math.Max(1, skBitmap.Height / 64);
        for (int y = 0; y < skBitmap.Height; y += stepY)
        {
            for (int x = 0; x < skBitmap.Width; x += stepX)
            {
                SKColor px = skBitmap.GetPixel(x, y);
                uint key = ((uint)px.Alpha << 24) | ((uint)px.Red << 16) | ((uint)px.Green << 8) | px.Blue;
                counts[key] = counts.TryGetValue(key, out int c) ? c + 1 : 1;
            }
        }

        return counts;
    }

    private static int ComputeFlags(Color[] entries)
    {
        int flags = 0;
        bool allGray = entries.Length > 0;
        foreach (Color c in entries)
        {
            if (c.A < byte.MaxValue)
            {
                flags |= (int)PaletteFlags.HasAlpha;
            }

            if (c.R != c.G || c.G != c.B)
            {
                allGray = false;
            }
        }

        if (allGray)
        {
            flags |= (int)PaletteFlags.GrayScale;
        }

        return flags;
    }

    private static Color[] BuildFixedPalette(PaletteType type)
    {
        if (type == PaletteType.FixedBlackAndWhite)
        {
            return [Color.Black, Color.White];
        }

        int levels = type switch
        {
            PaletteType.FixedHalftone8 => 2,
            PaletteType.FixedHalftone27 => 3,
            PaletteType.FixedHalftone64 => 4,
            PaletteType.FixedHalftone125 => 5,
            PaletteType.FixedHalftone216 or PaletteType.FixedHalftone252 or PaletteType.FixedHalftone256 => 6,
            _ => 2,
        };

        var list = new List<Color>();
        for (int r = 0; r < levels; r++)
        {
            byte rv = (byte)(r * 255 / (levels - 1));
            for (int g = 0; g < levels; g++)
            {
                byte gv = (byte)(g * 255 / (levels - 1));
                for (int b = 0; b < levels; b++)
                {
                    byte bv = (byte)(b * 255 / (levels - 1));
                    list.Add(Color.FromArgb(255, rv, gv, bv));
                }
            }
        }

        return [.. list];
    }
}
