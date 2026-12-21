using System.Drawing;
using System.Drawing.Text;
using TypographyStudio.Core;

namespace TypographyStudio.Scenes;

public sealed class HintingAndRasterizationScene : ITypographyScene
{
    public TypographySceneDescriptor Descriptor { get; } = new(
        Id: "hinting-rasterization",
        Title: "TextRenderingHint & Subpixel Hinting",
        Category: TypographyCategory.Specimens,
        Summary: "Compares all 6 GDI+ TextRenderingHint rasterization modes (ClearTypeGridFit, AntiAliasGridFit, AntiAlias, SingleBitPerPixelGridFit, SingleBitPerPixel, SystemDefault) on Light & Dark surfaces.",
        Highlights:
        [
            "All 6 TextRenderingHint enum modes",
            "Grid-fit vs unhinted subpixel positioning",
            "Light paper & Dark slate legibility check",
            "Micro 9pt & Display 15pt side-by-side",
        ],
        SampleCode: """
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.DrawString("Crisp grid-fitted UI copy (9.5pt)", font9, Brushes.Black, x, y);

            g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
            g.DrawString("Aliased bitmap-sharp raster text", font9, Brushes.Black, x, y + 26);
            """,
        Parameters:
        [
            new("FontFamilyName", "Font Family", ParameterKind.Choice, Choices: ["Arial", "Segoe UI", "Georgia", "Consolas"]),
            new("FontSize", "Sample Size", ParameterKind.Slider, Min: 8, Max: 18, Step: 0.5, Unit: "pt"),
            new("UseTypographic", "GenericTypographic", ParameterKind.Toggle),
        ]);

    public string Render(Graphics g, int width, int height, TypographyParameters p)
    {
        TypographySceneHelpers.DrawStudioBackdrop(g, width, height, 0);

        float pt = Math.Clamp(p.FontSize <= 14f ? p.FontSize : 10.5f, 8f, 14f);
        float halfW = (width - 40f) * 0.5f;
        var lightBox = TypographySceneHelpers.DrawSpecimenCard(
            g, 14, 14, halfW, height - 28,
            $"Light Paper Surface — {p.FontFamilyName} ({pt:F1}pt)",
            Color.FromArgb(59, 130, 246), dark: false);

        var darkBox = TypographySceneHelpers.DrawSpecimenCard(
            g, 26 + halfW, 14, halfW, height - 28,
            $"Dark Slate Surface — {p.FontFamilyName} ({pt:F1}pt)",
            Color.FromArgb(16, 185, 129), dark: true);

        TextRenderingHint[] hints =
        [
            TextRenderingHint.SystemDefault,
            TextRenderingHint.ClearTypeGridFit,
            TextRenderingHint.AntiAliasGridFit,
            TextRenderingHint.AntiAlias,
            TextRenderingHint.SingleBitPerPixelGridFit,
            TextRenderingHint.SingleBitPerPixel,
        ];

        using var sampleFont = new Font(p.FontFamilyName, pt, FontStyle.Regular);
        using var boldFont = new Font(p.FontFamilyName, pt, FontStyle.Bold);
        using var labelFont = new Font("Arial", 8f, FontStyle.Bold);
        using var sf = p.UseTypographic ? new StringFormat(StringFormat.GenericTypographic) : new StringFormat();

        DrawHintColumn(g, lightBox, hints, sampleFont, boldFont, labelFont, sf, dark: false);
        DrawHintColumn(g, darkBox, hints, sampleFont, boldFont, labelFont, sf, dark: true);

        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        return $"6 TextRenderingHint modes · {p.FontFamilyName} {pt:F1}pt · Typographic={p.UseTypographic}";
    }

    private static void DrawHintColumn(
        Graphics g,
        RectangleF area,
        TextRenderingHint[] hints,
        Font sampleFont,
        Font boldFont,
        Font labelFont,
        StringFormat sf,
        bool dark)
    {
        float rowH = (area.Height - 6f) / hints.Length;
        using var labelBrush = new SolidBrush(dark ? Color.FromArgb(148, 163, 184) : Color.FromArgb(71, 85, 105));
        using var textBrush = new SolidBrush(dark ? Color.FromArgb(241, 245, 249) : Color.FromArgb(15, 23, 42));
        using var sepPen = new Pen(dark ? Color.FromArgb(40, 148, 163, 184) : Color.FromArgb(226, 232, 240), 1f);

        for (int i = 0; i < hints.Length; i++)
        {
            float y = area.Y + i * rowH;
            if (i > 0)
            {
                g.DrawLine(sepPen, area.X, y - 3f, area.Right, y - 3f);
            }

            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.DrawString(hints[i].ToString(), labelFont, labelBrush, area.X, y + 2f);

            g.TextRenderingHint = hints[i];
            g.DrawString("The quick brown fox jumps over 12345 dogs.", sampleFont, textBrush,
                new RectangleF(area.X, y + 17f, area.Width, rowH * 0.40f), sf);
            g.DrawString("Bold Headline: 99.8% Parity · €1,240.50", boldFont, textBrush,
                new RectangleF(area.X, y + 17f + rowH * 0.40f, area.Width, rowH * 0.40f), sf);
        }
    }
}
