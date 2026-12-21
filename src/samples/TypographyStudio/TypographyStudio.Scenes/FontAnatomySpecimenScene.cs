using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using TypographyStudio.Core;

namespace TypographyStudio.Scenes;

public sealed class FontAnatomySpecimenScene : ITypographyScene
{
    public TypographySceneDescriptor Descriptor { get; } = new(
        Id: "font-anatomy",
        Title: "Type Specimen & Font Anatomy",
        Category: TypographyCategory.Specimens,
        Summary: "Visualizes FontFamily design metrics (GetEmHeight, GetCellAscent, GetCellDescent, GetLineSpacing), multi-family type waterfalls, and every FontStyle combination.",
        Highlights:
        [
            "FontFamily CellAscent / CellDescent / LineSpacing",
            "Live baseline & em-box anatomy guides",
            "Arial · Georgia · Times New Roman · Consolas",
            "Bold, Italic, Underline & Strikeout styles",
        ],
        SampleCode: """
            using var family = new FontFamily("Georgia");
            using var font = new Font(family, 34f, FontStyle.Regular);
            float em = family.GetEmHeight(FontStyle.Regular);
            float ascentPx = font.Size * (96f / 72f) * family.GetCellAscent(FontStyle.Regular) / em;
            float descentPx = font.Size * (96f / 72f) * family.GetCellDescent(FontStyle.Regular) / em;
            g.DrawString("Sphinx of black quartz, judge my vow.", font, Brushes.Black, x, y);
            """,
        Parameters:
        [
            new("FontFamilyName", "Specimen Family", ParameterKind.Choice, Choices: ["Arial", "Georgia", "Times New Roman", "Consolas", "Segoe UI"]),
            new("FontSize", "Hero Point Size", ParameterKind.Slider, Min: 20, Max: 44, Step: 1, Unit: "pt"),
            new("ShowMetricsOverlay", "Show Metric Guides", ParameterKind.Toggle),
            new("ThemeIndex", "Surface Theme", ParameterKind.Choice, Choices: ["Editorial Light", "Midnight Slate"]),
        ]);

    public string Render(Graphics g, int width, int height, TypographyParameters p)
    {
        bool dark = p.ThemeIndex == 1;
        TypographySceneHelpers.DrawStudioBackdrop(g, width, height, p.ThemeIndex);

        Color textMain = dark ? Color.FromArgb(241, 245, 249) : Color.FromArgb(15, 23, 42);
        Color textMuted = dark ? Color.FromArgb(148, 163, 184) : Color.FromArgb(71, 85, 105);

        float heroPt = Math.Clamp(p.FontSize, 20f, 44f);
        // Top hero anatomy card
        var hero = TypographySceneHelpers.DrawSpecimenCard(
            g, 14, 14, width - 28, height * 0.44f - 18,
            $"Typographic Anatomy — {p.FontFamilyName} ({heroPt:F0}pt)",
            Color.FromArgb(99, 102, 241), dark);

        using var heroFamily = new FontFamily(p.FontFamilyName);
        using var heroFont = new Font(heroFamily, heroPt, FontStyle.Regular);
        using var sfTypo = new StringFormat(StringFormat.GenericTypographic);

        int em = Math.Max(1, heroFamily.GetEmHeight(FontStyle.Regular));
        int cellAscent = heroFamily.GetCellAscent(FontStyle.Regular);
        int cellDescent = heroFamily.GetCellDescent(FontStyle.Regular);
        int lineSpacing = heroFamily.GetLineSpacing(FontStyle.Regular);

        float pxSize = heroPt * (96f / 72f);
        float ascentPx = pxSize * cellAscent / em;
        float descentPx = pxSize * cellDescent / em;
        float linePx = pxSize * lineSpacing / em;

        float textX = hero.X + 12f;
        float textTop = hero.Y + 18f;
        float baselineY = textTop + ascentPx;

        if (p.ShowMetricsOverlay)
        {
            using var ascBand = new SolidBrush(Color.FromArgb(dark ? 28 : 22, 99, 102, 241));
            using var descBand = new SolidBrush(Color.FromArgb(dark ? 32 : 24, 244, 63, 94));
            g.FillRectangle(ascBand, hero.X + 4, textTop, hero.Width - 8, ascentPx);
            g.FillRectangle(descBand, hero.X + 4, baselineY, hero.Width - 8, descentPx);

            using var topPen = new Pen(Color.FromArgb(180, 99, 102, 241), 1f) { DashStyle = DashStyle.Dash };
            using var basePen = new Pen(Color.FromArgb(220, 16, 185, 129), 1.2f);
            using var descPen = new Pen(Color.FromArgb(180, 244, 63, 94), 1f) { DashStyle = DashStyle.Dash };
            using var leadPen = new Pen(Color.FromArgb(150, 245, 158, 11), 1f) { DashStyle = DashStyle.Dot };

            g.DrawLine(topPen, hero.X + 4, textTop, hero.Right - 4, textTop);
            g.DrawLine(basePen, hero.X + 4, baselineY, hero.Right - 4, baselineY);
            g.DrawLine(descPen, hero.X + 4, baselineY + descentPx, hero.Right - 4, baselineY + descentPx);
            g.DrawLine(leadPen, hero.X + 4, textTop + linePx, hero.Right - 4, textTop + linePx);
        }

        using (var heroBrush = new SolidBrush(textMain))
        {
            g.DrawString("Typography & Hamburgefonstiv 0123", heroFont, heroBrush, textX, textTop, sfTypo);
        }

        using var legendFont = new Font("Arial", 8.5f, FontStyle.Regular);
        using var mutedBrush = new SolidBrush(textMuted);
        string metricSummary = $"EmHeight: {em}  |  CellAscent: {cellAscent} ({ascentPx:F1}px)  |  CellDescent: {cellDescent} ({descentPx:F1}px)  |  LineSpacing: {lineSpacing} ({linePx:F1}px)";
        g.DrawString(metricSummary, legendFont, mutedBrush, hero.X + 4, hero.Bottom - 20f);

        // Bottom Left: Multi-Family Typeface Waterfall
        float botY = hero.Bottom + 22f;
        float botH = height - botY - 14f;
        float halfW = (width - 40f) * 0.5f;

        var leftCard = TypographySceneHelpers.DrawSpecimenCard(
            g, 14, botY, halfW, botH,
            "Cross-Family Waterfall (Regular 11pt)",
            Color.FromArgb(14, 165, 233), dark);

        (string Name, string Sample)[] families =
        [
            ("Arial", "Clean grotesque sans for enterprise UI"),
            ("Georgia", "High-contrast transitional editorial serif"),
            ("Times New Roman", "Classic book & legal print serif"),
            ("Segoe UI", "Humanist screen typography for Windows"),
            ("Consolas", "0O 1lI => Tabular monospace code face"),
            ("Courier New", "Fixed-pitch mechanical typewriter"),
        ];

        using var tagFont = new Font("Arial", 7.5f, FontStyle.Bold);
        using var tagBrush = new SolidBrush(Color.FromArgb(14, 165, 233));
        using var sampleBrush = new SolidBrush(textMain);

        float rowH = MathF.Min(36f, (leftCard.Height - 4f) / families.Length);
        for (int i = 0; i < families.Length; i++)
        {
            float ry = leftCard.Y + i * rowH;
            g.DrawString(families[i].Name.ToUpperInvariant(), tagFont, tagBrush, leftCard.X, ry);
            using var ff = new Font(families[i].Name, 10.5f, FontStyle.Regular);
            g.DrawString(families[i].Sample, ff, sampleBrush, new RectangleF(leftCard.X, ry + 11f, leftCard.Width, rowH - 11f));
        }

        // Bottom Right: FontStyle Matrix & Point Size Scale
        var rightCard = TypographySceneHelpers.DrawSpecimenCard(
            g, 26 + halfW, botY, halfW, botH,
            $"FontStyle Variants & Optical Scale ({p.FontFamilyName})",
            Color.FromArgb(16, 185, 129), dark);

        (string Label, FontStyle Style)[] styles =
        [
            ("Regular", FontStyle.Regular),
            ("Bold", FontStyle.Bold),
            ("Italic", FontStyle.Italic),
            ("Bold + Italic", FontStyle.Bold | FontStyle.Italic),
            ("Underline", FontStyle.Underline),
            ("Strikeout", FontStyle.Strikeout),
            ("Bold + Underline + Strikeout", FontStyle.Bold | FontStyle.Underline | FontStyle.Strikeout),
        ];

        float sRowH = MathF.Min(31f, (rightCard.Height - 4f) / styles.Length);
        for (int i = 0; i < styles.Length; i++)
        {
            float ry = rightCard.Y + i * sRowH;
            using var sf = new Font(p.FontFamilyName, 10f, styles[i].Style);
            g.DrawString($"{styles[i].Label}: Pack my box with five jugs.", sf, sampleBrush, new RectangleF(rightCard.X, ry + 3f, rightCard.Width, sRowH));
        }

        return $"{p.FontFamilyName} {heroPt:F0}pt · Asc={cellAscent}, Desc={cellDescent}, LS={lineSpacing}";
    }
}
