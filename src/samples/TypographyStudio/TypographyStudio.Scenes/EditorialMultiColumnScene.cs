using System.Drawing;
using System.Drawing.Drawing2D;
using TypographyStudio.Core;

namespace TypographyStudio.Scenes;

public sealed class EditorialMultiColumnScene : ITypographyScene
{
    private const string ArticleBody =
        "Modern cross-platform .NET applications often carry decades of battle-tested System.Drawing reporting, charting, and document-layout engines. " +
        "When flowing editorial text across multiple columns, applications depend on MeasureString returning exact charactersFitted and linesFilled counts so each column picks up cleanly where the previous column ended. " +
        "Small discrepancies in font metrics, GenericDefault horizontal inset, or word-break boundaries compound rapidly across multi-line paragraphs and can shift pagination across an entire report. " +
        "By matching GDI+ line spacing, LineLimit clipping, and grid-fitted glyph advances, System.Drawing.Skia enables drop-in binary compatibility on Windows, Linux, macOS, and WebAssembly with zero source modifications.";

    public TypographySceneDescriptor Descriptor { get; } = new(
        Id: "editorial-multicolumn",
        Title: "Editorial Multi-Column Flow & Wrapping",
        Category: TypographyCategory.Layout,
        Summary: "Magazine-grade 3-column layout powered by MeasureString(text, font, layoutArea, sf, out charactersFitted, out linesFilled) with live pagination telemetry.",
        Highlights:
        [
            "Continuous prose overflow across 3 columns",
            "Exact charactersFitted & linesFilled pagination",
            "LineLimit & GenericTypographic layout modes",
            "Drop-cap header & editorial pull-quote callout",
        ],
        SampleCode: """
            SizeF measured = g.MeasureString(
                remaining, bodyFont, new SizeF(colW, colH), sf,
                out int charsFitted, out int linesFilled);
            g.DrawString(remaining[..charsFitted], bodyFont, Brushes.Black, colRect, sf);
            remaining = remaining[charsFitted..].TrimStart();
            """,
        Parameters:
        [
            new("FontFamilyName", "Body Typeface", ParameterKind.Choice, Choices: ["Georgia", "Arial", "Times New Roman", "Segoe UI"]),
            new("FontSize", "Body Size", ParameterKind.Slider, Min: 8.5, Max: 13, Step: 0.5, Unit: "pt"),
            new("LineLimit", "StringFormatFlags.LineLimit", ParameterKind.Toggle),
            new("UseTypographic", "GenericTypographic", ParameterKind.Toggle),
            new("ThemeIndex", "Surface Theme", ParameterKind.Choice, Choices: ["Editorial Light", "Midnight Slate"]),
        ]);

    public string Render(Graphics g, int width, int height, TypographyParameters p)
    {
        bool dark = p.ThemeIndex == 1;
        TypographySceneHelpers.DrawStudioBackdrop(g, width, height, p.ThemeIndex);

        var card = TypographySceneHelpers.DrawSpecimenCard(
            g, 14, 14, width - 28, height - 28,
            "The Typographic Quarterly — Automated Multi-Column Overflow",
            Color.FromArgb(245, 158, 11), dark);

        Color ink = dark ? Color.FromArgb(241, 245, 249) : Color.FromArgb(15, 23, 42);
        Color muted = dark ? Color.FromArgb(148, 163, 184) : Color.FromArgb(71, 85, 105);

        using var inkBrush = new SolidBrush(ink);
        using var mutedBrush = new SolidBrush(muted);
        using var accentBrush = new SolidBrush(Color.FromArgb(217, 119, 6));
        using var headlineFont = new Font("Georgia", 18f, FontStyle.Bold);
        using var deckFont = new Font("Arial", 9.5f, FontStyle.Italic);
        using var metaFont = new Font("Arial", 7.8f, FontStyle.Bold);

        g.DrawString("Zero-Rewrite Cross-Platform Typography", headlineFont, inkBrush, card.X, card.Y + 2f);
        g.DrawString("Exact MeasureString pagination flowing dynamically across three constrained editorial columns.",
            deckFont, mutedBrush, card.X, card.Y + 34f);

        using var rulePen = new Pen(dark ? Color.FromArgb(60, 148, 163, 184) : Color.FromArgb(203, 213, 225), 1f);
        float colTop = card.Y + 60f;
        g.DrawLine(rulePen, card.X, colTop - 6f, card.Right, colTop - 6f);

        float colGap = 16f;
        float colW = (card.Width - colGap * 2f) / 3f;
        float colH = card.Bottom - colTop - 28f;

        float bodyPt = Math.Clamp(p.FontSize <= 13f ? p.FontSize : 10f, 8.5f, 13f);
        using var bodyFont = new Font(p.FontFamilyName, bodyPt, FontStyle.Regular);
        using var sf = p.UseTypographic ? new StringFormat(StringFormat.GenericTypographic) : new StringFormat();
        if (p.LineLimit)
        {
            sf.FormatFlags |= StringFormatFlags.LineLimit;
        }
        else
        {
            sf.FormatFlags &= ~StringFormatFlags.LineLimit;
        }

        string remaining = ArticleBody;
        int totalChars = 0;
        int totalLines = 0;

        using var colBorderPen = new Pen(dark ? Color.FromArgb(45, 56, 189, 248) : Color.FromArgb(120, 148, 163, 184), 1f)
        {
            DashStyle = DashStyle.Dot,
        };
        using var measurePen = new Pen(Color.FromArgb(180, 16, 185, 129), 1f);

        for (int col = 0; col < 3; col++)
        {
            float cx = card.X + col * (colW + colGap);
            var colRect = new RectangleF(cx, colTop + 14f, colW, colH - 14f);
            g.DrawRectangle(colBorderPen, colRect.X, colRect.Y, colRect.Width, colRect.Height);

            if (remaining.Length == 0)
            {
                g.DrawString($"COL {col + 1} · (empty)", metaFont, mutedBrush, cx, colTop);
                continue;
            }

            SizeF measured = g.MeasureString(remaining, bodyFont, colRect.Size, sf, out int cf, out int lf);
            cf = Math.Clamp(cf, 0, remaining.Length);
            string slice = remaining[..cf];
            g.DrawString(slice, bodyFont, inkBrush, colRect, sf);
            g.DrawRectangle(measurePen, colRect.X, colRect.Y, measured.Width, measured.Height);

            g.DrawString($"COL {col + 1} · cf={cf}, lf={lf}", metaFont, accentBrush, cx, colTop);
            totalChars += cf;
            totalLines += lf;
            remaining = remaining[cf..].TrimStart();
        }

        string status = $"Flowed {totalChars}/{ArticleBody.Length} chars across {totalLines} lines · Remaining: {remaining.Length}";
        g.DrawString(status, metaFont, mutedBrush, card.X, card.Bottom - 16f);

        return $"{p.FontFamilyName} {bodyPt:F1}pt · cf={totalChars}, lf={totalLines}";
    }
}
