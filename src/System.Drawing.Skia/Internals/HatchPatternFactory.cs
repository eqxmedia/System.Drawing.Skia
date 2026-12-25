using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing.Internals;

internal static class HatchPatternFactory
{
    private const int TileSize = 8;
    private const int DiagonalCenterWeight = 233;
    private const int DiagonalEdgeWeight = 63;

    // Exact 8x8 pixel bitmasks extracted from Windows GDI+ for all 53 HatchStyle values (0..52).
    // Bit (y * 8 + x) is 1 for ForegroundColor and 0 for BackgroundColor.
    // Entries 2 (ForwardDiagonal), 3 (BackwardDiagonal), and 5 (DiagonalCross) are handled as
    // antialiased 8x8 masks in CreateDiagonalTile to match GDI+ diagonal hatch rendering.
    private static readonly ulong[] s_binaryMasks =
    [
        /*  0: Horizontal             */ 0x00000000000000FFUL,
        /*  1: Vertical               */ 0x0101010101010101UL,
        /*  2: ForwardDiagonal        */ 0x8040201008040201UL,
        /*  3: BackwardDiagonal       */ 0x0102040810204080UL,
        /*  4: Cross (Max)            */ 0x01010101010101FFUL,
        /*  5: DiagonalCross          */ 0x8142241818244281UL,
        /*  6: Percent05              */ 0x0000001000000001UL,
        /*  7: Percent10              */ 0x0010000100100001UL,
        /*  8: Percent20              */ 0x0044001100440011UL,
        /*  9: Percent25              */ 0x4411441144114411UL,
        /* 10: Percent30              */ 0x8855225588552255UL,
        /* 11: Percent40              */ 0xA855AA558A55AA55UL,
        /* 12: Percent50              */ 0xAA55AA55AA55AA55UL,
        /* 13: Percent60              */ 0xAADDAA77AADDAA77UL,
        /* 14: Percent70              */ 0xBBEEBBEEBBEEBBEEUL,
        /* 15: Percent75              */ 0xFFBBFFEEFFBBFFEEUL,
        /* 16: Percent80              */ 0xFF7FFFF7FF7FFFF7UL,
        /* 17: Percent90              */ 0xFEFFFFFFEFFFFFFFUL,
        /* 18: LightDownwardDiagonal  */ 0x8844221188442211UL,
        /* 19: LightUpwardDiagonal    */ 0x1122448811224488UL,
        /* 20: DarkDownwardDiagonal   */ 0x99CC663399CC6633UL,
        /* 21: DarkUpwardDiagonal     */ 0x993366CC993366CCUL,
        /* 22: WideDownwardDiagonal   */ 0xC1E070381C0E0783UL,
        /* 23: WideUpwardDiagonal     */ 0x83070E1C3870E0C1UL,
        /* 24: LightVertical          */ 0x1111111111111111UL,
        /* 25: LightHorizontal        */ 0x000000FF000000FFUL,
        /* 26: NarrowVertical         */ 0xAAAAAAAAAAAAAAAAUL,
        /* 27: NarrowHorizontal       */ 0x00FF00FF00FF00FFUL,
        /* 28: DarkVertical           */ 0x3333333333333333UL,
        /* 29: DarkHorizontal         */ 0x0000FFFF0000FFFFUL,
        /* 30: DashedDownwardDiagonal */ 0x0000884422110000UL,
        /* 31: DashedUpwardDiagonal   */ 0x0000112244880000UL,
        /* 32: DashedHorizontal       */ 0x000000F00000000FUL,
        /* 33: DashedVertical         */ 0x1010101001010101UL,
        /* 34: SmallConfetti          */ 0x2004800840021001UL,
        /* 35: LargeConfetti          */ 0xB130031BD8C00C8DUL,
        /* 36: ZigZag                 */ 0x1824428118244281UL,
        /* 37: Wave                   */ 0x03A4180003A41800UL,
        /* 38: DiagonalBrick          */ 0x8142241810204080UL,
        /* 39: HorizontalBrick        */ 0x101010FF010101FFUL,
        /* 40: Weave                  */ 0x8A442811A2442A11UL,
        /* 41: Plaid                  */ 0x0F0F0F0FAA55AA55UL,
        /* 42: Divot                  */ 0x0180010008100800UL,
        /* 43: DottedGrid             */ 0x0001000100010055UL,
        /* 44: DottedDiamond          */ 0x0044001000440001UL,
        /* 45: Shingle                */ 0x808040300C1221C0UL,
        /* 46: Trellis                */ 0x99FF66FF99FF66FFUL,
        /* 47: Sphere                 */ 0x1F1F19EEF1F191EEUL,
        /* 48: SmallGrid              */ 0x111111FF111111FFUL,
        /* 49: SmallCheckerBoard      */ 0x9966669999666699UL,
        /* 50: LargeCheckerBoard      */ 0xF0F0F0F00F0F0F0FUL,
        /* 51: OutlinedDiamond        */ 0x8041221408142241UL,
        /* 52: SolidDiamond           */ 0x00081C3E7F3E1C08UL,
    ];

    public static SKBitmap CreateTile(HatchStyle style, Color foreColor, Color backColor)
    {
        var bmp = new SKBitmap(TileSize, TileSize, SKColorType.Bgra8888, SKAlphaType.Premul);
        Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(bmp.GetPixelSpan());
        int stride = bmp.RowBytes >> 2;

        if (style is HatchStyle.ForwardDiagonal or HatchStyle.BackwardDiagonal or HatchStyle.DiagonalCross)
        {
            FillAntialiasedDiagonal(pixels, stride, style, foreColor, backColor);
        }
        else
        {
            int index = (int)style;
            ulong mask = (uint)index < (uint)s_binaryMasks.Length ? s_binaryMasks[index] : s_binaryMasks[0];
            uint fore = PackPremulBgra(foreColor);
            uint back = PackPremulBgra(backColor);

            for (int y = 0; y < TileSize; y++)
            {
                Span<uint> row = pixels.Slice(y * stride, TileSize);
                byte rowBits = (byte)(mask >> (y * 8));
                for (int x = 0; x < TileSize; x++)
                {
                    row[x] = ((rowBits >> x) & 1) != 0 ? fore : back;
                }
            }
        }

        bmp.NotifyPixelsChanged();
        return bmp;
    }

    private static void FillAntialiasedDiagonal(
        Span<uint> pixels,
        int stride,
        HatchStyle style,
        Color foreColor,
        Color backColor)
    {
        uint back = PackPremulBgra(backColor);
        uint fore = PackPremulBgra(foreColor);
        uint center = PackBlendedPremulBgra(back, fore, DiagonalCenterWeight);
        uint edge = PackBlendedPremulBgra(back, fore, DiagonalEdgeWeight);

        for (int y = 0; y < TileSize; y++)
        {
            Span<uint> row = pixels.Slice(y * stride, TileSize);
            for (int x = 0; x < TileSize; x++)
            {
                int weight = style switch
                {
                    HatchStyle.ForwardDiagonal => GetForwardDiagonalWeight(x, y),
                    HatchStyle.BackwardDiagonal => GetBackwardDiagonalWeight(x, y),
                    _ => Math.Max(GetForwardDiagonalWeight(x, y), GetBackwardDiagonalWeight(x, y)),
                };

                row[x] = weight switch
                {
                    DiagonalCenterWeight => center,
                    DiagonalEdgeWeight => edge,
                    _ => back,
                };
            }
        }
    }

    private static int GetForwardDiagonalWeight(int x, int y)
    {
        int d = (x - y) & 7;
        return d switch
        {
            0 => DiagonalCenterWeight,
            1 or 7 => DiagonalEdgeWeight,
            _ => 0,
        };
    }

    private static int GetBackwardDiagonalWeight(int x, int y)
    {
        int d = (x + y) & 7;
        return d switch
        {
            7 => DiagonalCenterWeight,
            6 or 0 => DiagonalEdgeWeight,
            _ => 0,
        };
    }

    private static uint PackBlendedPremulBgra(uint backPremul, uint forePremul, int weight)
    {
        uint w = (uint)weight;
        uint inv = 255u - w;
        uint a = (((backPremul >> 24) & 0xFFu) * inv + ((forePremul >> 24) & 0xFFu) * w + 127u) / 255u;
        uint r = (((backPremul >> 16) & 0xFFu) * inv + ((forePremul >> 16) & 0xFFu) * w + 127u) / 255u;
        uint g = (((backPremul >> 8) & 0xFFu) * inv + ((forePremul >> 8) & 0xFFu) * w + 127u) / 255u;
        uint b = ((backPremul & 0xFFu) * inv + (forePremul & 0xFFu) * w + 127u) / 255u;
        return (a << 24) | (r << 16) | (g << 8) | b;
    }

    private static uint PackPremulBgra(Color color)
    {
        uint a = color.A;
        if (a == 255)
        {
            return (a << 24) | ((uint)color.R << 16) | ((uint)color.G << 8) | color.B;
        }

        uint r = (color.R * a + 127) / 255;
        uint g = (color.G * a + 127) / 255;
        uint b = (color.B * a + 127) / 255;
        return (a << 24) | (r << 16) | (g << 8) | b;
    }
}
