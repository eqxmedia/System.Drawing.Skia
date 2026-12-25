using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using DrawingShowcase.Abstractions;

namespace DrawingShowcase.Scenes;

internal sealed class ImageAttributesStudioScene : IShowcaseScene
{
    private static readonly string[] s_filterModes =
    [
        "ColorMap Palette Remap",
        "ColorKey Chroma Cutout",
        "SkipGrays Hue Matrix",
        "AltGrays Split-Tone",
        "CMYK Cyan Plate",
        "Gamma & Threshold",
    ];

    public SceneDescriptor Descriptor { get; } = new(
        Id: "imaging-attributes",
        Title: "ImageAttributes Filter & Wrap Studio",
        Subtitle: "SetRemapTable, SetColorKey, SkipGrays/AltGrays, SetOutputChannel, SetGamma, SetThreshold & SetWrapMode",
        Category: SceneCategory.Effects,
        Description: "Exercises the complete ImageAttributes per-pixel pipeline: ColorMap[] palette remapping, RGB chroma-key cutouts, gray-aware ColorMatrixFlag (SkipGrays & AltGrays), CMYK prepress plate separation, gamma/threshold LUTs, and WrapMode.TileFlipXY shader tiling.",
        Highlights:
        [
            "SetRemapTable (ColorMap[])",
            "SetColorKey RGB chroma range",
            "SkipGrays & AltGrays matrices",
            "SetOutputChannel CMYK & WrapMode",
        ],
        Parameters:
        [
            new("EffectIndex", "Filter Pipeline", ParameterControlKind.Choice, Choices: s_filterModes),
            new("EffectIntensity", "Intensity / Threshold", ParameterControlKind.Slider, 15, 90, 5, Suffix: "%"),
            new("PaletteIndex", "Accent Theme", ParameterControlKind.Choice, Choices: ["Indigo", "Emerald", "Amber", "Rose"]),
        ],
        SourceCode: """
            using var attr = new ImageAttributes();
            attr.SetRemapTable([new ColorMap { OldColor = crimson, NewColor = emerald }]);
            attr.SetColorKey(Color.FromArgb(245, 0, 120), Color.FromArgb(255, 20, 145));
            attr.SetColorMatrices(chromaMatrix, grayMatrix, ColorMatrixFlag.AltGrays);
            attr.SetWrapMode(WrapMode.TileFlipXY);
            g.DrawImage(artwork, destRect, 0, 0, srcW, srcH, GraphicsUnit.Pixel, attr);
            """);

    public string? Render(Graphics g, int width, int height, SceneParameters p)
    {
        bool dark = p.DarkTheme;
        SceneHelpers.DrawSubtleGrid(g, width, height, dark);
        Color accent = SceneHelpers.GetAccent(p.PaletteIndex, dark);
        int modeIdx = Math.Abs(p.EffectIndex) % s_filterModes.Length;
        string modeName = s_filterModes[modeIdx];

        int pad = 12;
        float topH = height * 0.61f;
        float heroW = (width - (pad * 3)) * 0.54f;
        float tileCardW = width - (pad * 3) - heroW;

        using Bitmap studioArt = CreateChromaCalibrationArtwork(232, 156);
        Color innerBorderColor = SceneHelpers.InnerBorder(dark);

        // 1. Top-Left: Active ImageAttributes Filter Card
        var heroCard = new RectangleF(pad, pad, heroW, topH - pad);
        SceneHelpers.DrawCard(g, heroCard, $"{modeName} ({p.EffectIntensity:F0}%)", accent, dark);
        var heroInner = new Rectangle(
            (int)MathF.Round(heroCard.X + 10f),
            (int)MathF.Round(heroCard.Y + 30f),
            (int)MathF.Round(heroCard.Width - 20f),
            (int)MathF.Round(heroCard.Height - 40f));

        DrawCheckerboardBackdrop(g, heroInner, dark);
        using (ImageAttributes activeAttr = BuildFilterAttributes(modeIdx, p.EffectIntensity))
        {
            g.DrawImage(
                studioArt,
                heroInner,
                0,
                0,
                studioArt.Width,
                studioArt.Height,
                GraphicsUnit.Pixel,
                activeAttr);
        }

        using (var borderPen = new Pen(innerBorderColor, 1f))
        {
            g.DrawRectangle(borderPen, heroInner);
        }

        // 2. Top-Right: ImageAttributes.SetWrapMode(WrapMode.TileFlipXY)
        var wrapCard = new RectangleF((pad * 2) + heroW, pad, tileCardW, topH - pad);
        SceneHelpers.DrawCard(g, wrapCard, "SetWrapMode (TileFlipXY)", Color.FromArgb(255, 14, 165, 233), dark);
        var wrapInner = new Rectangle(
            (int)MathF.Round(wrapCard.X + 10f),
            (int)MathF.Round(wrapCard.Y + 30f),
            (int)MathF.Round(wrapCard.Width - 20f),
            (int)MathF.Round(wrapCard.Height - 40f));

        using (Bitmap motifTile = CreateOrnamentalTile(48, 48, accent))
        using (var wrapAttr = new ImageAttributes())
        {
            wrapAttr.SetWrapMode(WrapMode.TileFlipXY);
            g.DrawImage(
                motifTile,
                wrapInner,
                0,
                0,
                motifTile.Width * 4,
                motifTile.Height * 3,
                GraphicsUnit.Pixel,
                wrapAttr);
        }

        using (var borderPen = new Pen(innerBorderColor, 1f))
        {
            g.DrawRectangle(borderPen, wrapInner);
        }

        // 3. Bottom Strip: 4 simultaneous ImageAttributes stage cards
        float botY = topH + 6f;
        float botH = height - botY - pad;
        (string Label, int PresetMode, Color BarColor)[] presets =
        [
            ("ColorMap Remap", 0, Color.FromArgb(255, 16, 185, 129)),
            ("ColorKey Cutout", 1, Color.FromArgb(255, 236, 72, 153)),
            ("SkipGrays Matrix", 2, Color.FromArgb(255, 99, 102, 241)),
            ("Threshold 52%", 5, Color.FromArgb(255, 245, 158, 11)),
        ];

        float slotW = (width - (pad * 5)) / 4f;
        using var framePen = new Pen(innerBorderColor, 1f);
        for (int i = 0; i < presets.Length; i++)
        {
            var card = new RectangleF(pad + (i * (slotW + pad)), botY, slotW, botH);
            SceneHelpers.DrawCard(g, card, presets[i].Label, presets[i].BarColor, dark);
            var dst = new Rectangle(
                (int)MathF.Round(card.X + 8f),
                (int)MathF.Round(card.Y + 26f),
                (int)MathF.Round(card.Width - 16f),
                (int)MathF.Round(card.Height - 34f));

            DrawCheckerboardBackdrop(g, dst, dark);
            using ImageAttributes presetAttr = BuildFilterAttributes(presets[i].PresetMode, 52f);
            g.DrawImage(studioArt, dst, 0, 0, studioArt.Width, studioArt.Height, GraphicsUnit.Pixel, presetAttr);
            g.DrawRectangle(framePen, dst);
        }

        return $"{modeName} @ {p.EffectIntensity:F0}% + TileFlipXY";
    }

    private static ImageAttributes BuildFilterAttributes(int modeIndex, float intensity)
    {
        var attr = new ImageAttributes();
        float norm = Math.Clamp(intensity / 100f, 0.1f, 0.95f);

        switch (modeIndex)
        {
            case 0:
                {
                    attr.SetRemapTable(
                    [
                        new ColorMap { OldColor = Color.FromArgb(255, 220, 38, 38), NewColor = Color.FromArgb(255, 16, 185, 129) },
                        new ColorMap { OldColor = Color.FromArgb(255, 37, 99, 235), NewColor = Color.FromArgb(255, 245, 158, 11) },
                        new ColorMap { OldColor = Color.FromArgb(255, 245, 158, 11), NewColor = Color.FromArgb(255, 139, 92, 246) },
                        new ColorMap { OldColor = Color.FromArgb(255, 250, 0, 132), NewColor = Color.FromArgb(255, 14, 165, 233) },
                    ]);
                    break;
                }

            case 1:
                {
                    attr.SetColorKey(
                        Color.FromArgb(240, 0, 122),
                        Color.FromArgb(255, 16, 142));
                    break;
                }

            case 2:
                {
                    float boost = 0.7f + norm;
                    var chromaMatrix = new ColorMatrix(
                    [
                        [0.15f, 0.10f, 0.95f * boost, 0f, 0f],
                        [0.85f * boost, 0.25f, 0.10f, 0f, 0f],
                        [0.10f, 0.90f * boost, 0.20f, 0f, 0f],
                        [0f, 0f, 0f, 1f, 0f],
                        [0.03f, 0.02f, 0.04f, 0f, 1f],
                    ]);
                    attr.SetColorMatrix(chromaMatrix, ColorMatrixFlag.SkipGrays);
                    break;
                }

            case 3:
                {
                    var coolChroma = new ColorMatrix(
                    [
                        [0.55f, 0.10f, 0.35f, 0f, 0f],
                        [0.15f, 0.85f, 0.25f, 0f, 0f],
                        [0.35f, 0.20f, 1.05f, 0f, 0f],
                        [0f, 0f, 0f, 1f, 0f],
                        [0f, 0.02f, 0.06f, 0f, 1f],
                    ]);
                    var warmGrays = new ColorMatrix(
                    [
                        [1.18f, 0.95f, 0.58f, 0f, 0f],
                        [0.05f, 0.04f, 0.02f, 0f, 0f],
                        [0.02f, 0.02f, 0.01f, 0f, 0f],
                        [0f, 0f, 0f, 1f, 0f],
                        [0.05f, 0.02f, -0.04f, 0f, 1f],
                    ]);
                    attr.SetColorMatrices(coolChroma, warmGrays, ColorMatrixFlag.AltGrays);
                    break;
                }

            case 4:
                {
                    attr.SetOutputChannel(ColorChannelFlag.ColorChannelC);
                    break;
                }

            default:
                {
                    attr.SetGamma(1.15f);
                    attr.SetThreshold(norm);
                    break;
                }
        }

        return attr;
    }

    private static void DrawCheckerboardBackdrop(Graphics g, Rectangle rect, bool dark)
    {
        using var cellAlt = new SolidBrush(dark ? Color.FromArgb(255, 30, 41, 59) : Color.FromArgb(255, 241, 245, 249));
        using var accent = new LinearGradientBrush(
            rect,
            dark ? Color.FromArgb(255, 17, 24, 39) : Color.FromArgb(255, 224, 231, 255),
            dark ? Color.FromArgb(255, 23, 52, 78) : Color.FromArgb(255, 207, 250, 254),
            LinearGradientMode.ForwardDiagonal);
        g.FillRectangle(accent, rect);

        int cell = 10;
        for (int y = rect.Top; y < rect.Bottom; y += cell)
        {
            int row = (y - rect.Top) / cell;
            for (int x = rect.Left; x < rect.Right; x += cell)
            {
                int col = (x - rect.Left) / cell;
                if (((row + col) & 1) == 0)
                {
                    int w = Math.Min(cell, rect.Right - x);
                    int h = Math.Min(cell, rect.Bottom - y);
                    g.FillRectangle(cellAlt, x, y, w, h);
                }
            }
        }
    }

    private static Bitmap CreateChromaCalibrationArtwork(int width, int height)
    {
        var bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.None;

        int skyH = height - 42;
        using (var skyGrad = new LinearGradientBrush(
                   new Rectangle(0, 0, width, skyH),
                   Color.FromArgb(255, 15, 23, 42),
                   Color.FromArgb(255, 30, 64, 175),
                   LinearGradientMode.Vertical))
        {
            g.FillRectangle(skyGrad, 0, 0, width, skyH);
        }

        // Pure chroma-key portal window (exact RGB 250, 0, 132 without AA fringe so ColorKey & RemapTable match cleanly)
        var portalRect = new Rectangle(14, 12, 92, skyH - 24);
        using (var keyBrush = new SolidBrush(Color.FromArgb(255, 250, 0, 132)))
        using (var framePen = new Pen(Color.White, 2f))
        {
            g.FillRectangle(keyBrush, portalRect);
            g.DrawRectangle(framePen, portalRect);
        }

        // Crisp flat-color emblem blocks inside right half (exact palette colors for SetRemapTable)
        Color[] exactPalette =
        [
            Color.FromArgb(255, 220, 38, 38),
            Color.FromArgb(255, 37, 99, 235),
            Color.FromArgb(255, 245, 158, 11),
            Color.FromArgb(255, 16, 185, 129),
        ];

        int swatchX = 120;
        int swatchW = (width - swatchX - 16) / 2;
        int swatchH = (skyH - 28) / 2;
        for (int i = 0; i < 4; i++)
        {
            int col = i % 2;
            int row = i / 2;
            var r = new Rectangle(
                swatchX + (col * (swatchW + 4)),
                12 + (row * (swatchH + 4)),
                swatchW,
                swatchH);
            using var b = new SolidBrush(exactPalette[i]);
            g.FillRectangle(b, r);
        }

        // Neutral 6-step grayscale calibration bar (R == G == B for SkipGrays / AltGrays verification)
        byte[] grays = [28, 68, 108, 148, 188, 228];
        int grayY = skyH;
        int grayH = 22;
        float gw = width / (float)grays.Length;
        for (int i = 0; i < grays.Length; i++)
        {
            byte v = grays[i];
            using var gb = new SolidBrush(Color.FromArgb(255, v, v, v));
            int x0 = (int)MathF.Round(i * gw);
            int x1 = (int)MathF.Round((i + 1) * gw);
            g.FillRectangle(gb, x0, grayY, Math.Max(1, x1 - x0), grayH);
        }

        // Continuous luminance/color gradient bar along bottom (for Gamma & Threshold)
        var botRect = new Rectangle(0, grayY + grayH, width, height - (grayY + grayH));
        using (var rainbow = new LinearGradientBrush(
                   botRect,
                   Color.FromArgb(255, 14, 165, 233),
                   Color.FromArgb(255, 249, 115, 22),
                   LinearGradientMode.Horizontal))
        {
            g.FillRectangle(rainbow, botRect);
        }

        return bmp;
    }

    private static Bitmap CreateOrnamentalTile(int width, int height, Color accent)
    {
        var tile = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(tile);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        using (var bg = new LinearGradientBrush(
                   new Rectangle(0, 0, width, height),
                   Color.FromArgb(255, 15, 23, 42),
                   Color.FromArgb(255, 30, 41, 59),
                   LinearGradientMode.ForwardDiagonal))
        {
            g.FillRectangle(bg, 0, 0, width, height);
        }

        using (var ringPen = new Pen(Color.FromArgb(210, accent.R, accent.G, accent.B), 2.2f))
        {
            g.DrawEllipse(ringPen, 4, 4, width - 8, height - 8);
        }

        PointF[] diamond =
        [
            new(width * 0.5f, 6f),
            new(width - 6f, height * 0.5f),
            new(width * 0.5f, height - 6f),
            new(6f, height * 0.5f),
        ];
        using (var jewelBrush = new SolidBrush(Color.FromArgb(200, 56, 189, 248)))
        using (var jewelPen = new Pen(Color.FromArgb(240, 250, 204, 21), 1.4f))
        {
            g.FillPolygon(jewelBrush, diamond);
            g.DrawPolygon(jewelPen, diamond);
        }

        using (var coreBrush = new SolidBrush(Color.FromArgb(255, 250, 204, 21)))
        {
            g.FillEllipse(coreBrush, (width * 0.5f) - 4f, (height * 0.5f) - 4f, 8f, 8f);
        }

        return tile;
    }
}
