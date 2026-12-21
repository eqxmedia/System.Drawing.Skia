using System.Drawing;
using TypographyStudio.Core;

namespace TypographyStudio.Scenes;

public sealed class CharacterRangesHighlightScene : ITypographyScene
{
    private const string CodeSnippet =
        "public static void Render(Graphics g, Font font)\n" +
        "{\n" +
        "    g.DrawString(\"SkiaSharp Parity\", font, brush, rect);\n" +
        "    var regions = g.MeasureCharacterRanges(text, font, rect, sf);\n" +
        "}";

    private const string WrappedParagraph =
        "System.Drawing.Common exposes MeasureCharacterRanges so editors, PDF viewers, and search bars can compute exact glyph-accurate highlight bounds for arbitrary character spans across wrapped lines.";

    public TypographySceneDescriptor Descriptor { get; } = new(
        Id: "character-ranges",
        Title: "MeasureCharacterRanges & Rich Highlights",
        Category: TypographyCategory.Controls,
        Summary: "Demonstrates StringFormat.SetMeasurableCharacterRanges and Graphics.MeasureCharacterRanges for pixel-accurate search hits, multi-line text selections, and inline syntax highlighting.",
        Highlights:
        [
            "Multi-line wrapped MeasureCharacterRanges",
            "Search hit & selection highlight bands",
            "Inline syntax token highlight chips",
            "Exact Region.GetBounds(Graphics) bounds",
        ],
        SampleCode: """
            CharacterRange[] ranges = [new(22, 22), new(70, 11), new(126, 15)];
            sf.SetMeasurableCharacterRanges(ranges);
            Region[] regions = g.MeasureCharacterRanges(paragraph, font, layoutRect, sf);
            foreach (Region r in regions)
                g.FillRegion(highlightBrush, r);
            g.DrawString(paragraph, font, Brushes.Black, layoutRect, sf);
            """,
        Parameters:
        [
            new("FontSize", "Paragraph Size", ParameterKind.Slider, Min: 9, Max: 13, Step: 0.5, Unit: "pt"),
            new("UseTypographic", "GenericTypographic", ParameterKind.Toggle),
            new("ThemeIndex", "Surface Theme", ParameterKind.Choice, Choices: ["Editorial Light", "Midnight Slate"]),
        ]);

    public string Render(Graphics g, int width, int height, TypographyParameters p)
    {
        bool dark = p.ThemeIndex == 1;
        TypographySceneHelpers.DrawStudioBackdrop(g, width, height, p.ThemeIndex);

        Color ink = dark ? Color.FromArgb(241, 245, 249) : Color.FromArgb(15, 23, 42);
        using var inkBrush = new SolidBrush(ink);
        using var boxPen = new Pen(dark ? Color.FromArgb(65, 148, 163, 184) : Color.FromArgb(203, 213, 225), 1f);

        float topH = (height - 40f) * 0.52f;
        float botH = height - 40f - topH;

        // Top Card: Wrapped Paragraph Search & Selection Highlights
        var topCard = TypographySceneHelpers.DrawSpecimenCard(
            g, 14, 14, width - 28, topH,
            "Wrapped Multi-Line MeasureCharacterRanges — Search Hits & Selection",
            Color.FromArgb(14, 165, 233), dark);

        float pt = Math.Clamp(p.FontSize, 9f, 13f);
        using var bodyFont = new Font("Arial", pt, FontStyle.Regular);
        var layoutRect = new RectangleF(topCard.X + 8, topCard.Y + 8, topCard.Width - 16, topCard.Height - 16);
        g.DrawRectangle(boxPen, layoutRect.X, layoutRect.Y, layoutRect.Width, layoutRect.Height);

        CharacterRange[] paraRanges =
        [
            FindRange(WrappedParagraph, "System.Drawing.Common"),
            FindRange(WrappedParagraph, "MeasureCharacterRanges"),
            FindRange(WrappedParagraph, "glyph-accurate highlight bounds"),
            FindRange(WrappedParagraph, "wrapped lines"),
        ];

        Color[] hiColors =
        [
            Color.FromArgb(dark ? 110 : 95, 56, 189, 248),
            Color.FromArgb(dark ? 110 : 115, 250, 204, 21),
            Color.FromArgb(dark ? 105 : 90, 52, 211, 153),
            Color.FromArgb(dark ? 110 : 95, 244, 114, 182),
        ];

        using var sf = p.UseTypographic ? new StringFormat(StringFormat.GenericTypographic) : new StringFormat();
        sf.SetMeasurableCharacterRanges(paraRanges);

        Region[] paraRegions = g.MeasureCharacterRanges(WrappedParagraph, bodyFont, layoutRect, sf);
        for (int i = 0; i < paraRegions.Length; i++)
        {
            using var hb = new SolidBrush(hiColors[i % hiColors.Length]);
            using var hp = new Pen(Color.FromArgb(200, hiColors[i % hiColors.Length].R, hiColors[i % hiColors.Length].G, hiColors[i % hiColors.Length].B), 1f);
            RectangleF bounds = paraRegions[i].GetBounds(g);
            if (bounds.Width > 0 && bounds.Height > 0)
            {
                g.FillRegion(hb, paraRegions[i]);
                g.DrawRectangle(hp, bounds.X, bounds.Y, bounds.Width, bounds.Height);
            }
            paraRegions[i].Dispose();
        }

        g.DrawString(WrappedParagraph, bodyFont, inkBrush, layoutRect, sf);

        // Bottom Card: Code Editor Inline Keyword Highlights
        var botCard = TypographySceneHelpers.DrawSpecimenCard(
            g, 14, 26 + topH, width - 28, botH,
            "Code Editor Syntax & Token Bounds (Consolas 10.5pt)",
            Color.FromArgb(168, 85, 247), dark);

        var codeRect = new RectangleF(botCard.X + 8, botCard.Y + 6, botCard.Width - 16, botCard.Height - 12);
        using var codeFont = new Font("Consolas", 10.5f, FontStyle.Regular);
        using var codeSf = p.UseTypographic ? new StringFormat(StringFormat.GenericTypographic) : new StringFormat();

        CharacterRange[] codeRanges =
        [
            FindRange(CodeSnippet, "public static void"),
            FindRange(CodeSnippet, "\"SkiaSharp Parity\""),
            FindRange(CodeSnippet, "MeasureCharacterRanges"),
        ];
        Color[] codeColors =
        [
            Color.FromArgb(dark ? 95 : 70, 129, 140, 248),
            Color.FromArgb(dark ? 95 : 85, 52, 211, 153),
            Color.FromArgb(dark ? 100 : 95, 251, 191, 36),
        ];

        codeSf.SetMeasurableCharacterRanges(codeRanges);
        Region[] codeRegions = g.MeasureCharacterRanges(CodeSnippet, codeFont, codeRect, codeSf);
        for (int i = 0; i < codeRegions.Length; i++)
        {
            using var hb = new SolidBrush(codeColors[i]);
            g.FillRegion(hb, codeRegions[i]);
            codeRegions[i].Dispose();
        }

        g.DrawString(CodeSnippet, codeFont, inkBrush, codeRect, codeSf);

        return $"7 CharacterRanges measured · {pt:F1}pt · Typographic={p.UseTypographic}";
    }

    private static CharacterRange FindRange(string source, string token)
    {
        int idx = source.IndexOf(token, StringComparison.Ordinal);
        return idx >= 0 ? new CharacterRange(idx, token.Length) : new CharacterRange(0, 0);
    }
}
