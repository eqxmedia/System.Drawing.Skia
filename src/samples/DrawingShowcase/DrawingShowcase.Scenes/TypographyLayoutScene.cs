using System.Drawing;
using System.Drawing.Text;
using DrawingShowcase.Abstractions;

namespace DrawingShowcase.Scenes;

internal sealed class TypographyLayoutScene : IShowcaseScene
{
    private static readonly StringTrimming[] Trimmings =
    [
        StringTrimming.None,
        StringTrimming.Character,
        StringTrimming.Word,
        StringTrimming.EllipsisCharacter,
        StringTrimming.EllipsisWord,
        StringTrimming.EllipsisPath,
    ];

    private static readonly HotkeyPrefix[] Hotkeys =
    [
        HotkeyPrefix.None,
        HotkeyPrefix.Show,
        HotkeyPrefix.Hide,
    ];

    public SceneDescriptor Descriptor { get; } = new(
        Id: "typography-layout",
        Title: "Typography, Trimming & Hotkeys",
        Subtitle: "DrawString, MeasureString, Alignment matrix, Trimming, LineLimit & HotkeyPrefix",
        Category: SceneCategory.Typography,
        Description: "Tests multi-line wrapping, 9-point Alignment × LineAlignment positioning, StringTrimming ellipsis modes, HotkeyPrefix (&) underlines, FontStyle variants, and MeasureString bounding boxes.",
        Highlights: ["9-point Alignment × LineAlignment", "All 6 StringTrimming modes", "HotkeyPrefix Show / Hide / None", "Exact MeasureString bounding box (cf/lf)"],
        Parameters:
        [
            new("TrimmingIndex", "StringTrimming", ParameterControlKind.Choice, Choices: ["None", "Character", "Word", "EllipsisChar", "EllipsisWord", "EllipsisPath"]),
            new("HotkeyModeIndex", "HotkeyPrefix", ParameterControlKind.Choice, Choices: ["None", "Show", "Hide"]),
        ],
        SourceCode: """
            using var sf = new StringFormat(StringFormatFlags.LineLimit)
            {
                Trimming = trimming,
                HotkeyPrefix = hotkeyPrefix,
            };
            SizeF measured = g.MeasureString(sample, font, box.Size, sf, out int cf, out int lf);
            g.DrawString(sample, font, textBrush, box, sf);
            g.DrawRectangle(greenPen, box.X, box.Y, measured.Width, measured.Height);
            """);

    public string? Render(Graphics g, int width, int height, SceneParameters p)
    {
        bool dark = p.DarkTheme;
        SceneHelpers.DrawSubtleGrid(g, width, height, dark);
        var trimming = Trimmings[p.TrimmingIndex % Trimmings.Length];
        var hotkey = Hotkeys[p.HotkeyModeIndex % Hotkeys.Length];

        int pad = 12;
        float cw = (width - pad * 3) / 2f;
        float ch = (height - pad * 3) / 2f;

        using var bodyFont = new Font("Arial", 8.5f);
        using var smallFont = new Font("Arial", 7.5f);
        using var darkBrush = new SolidBrush(SceneHelpers.TextPrimary(dark));
        using var accentBrush = new SolidBrush(dark ? Color.FromArgb(255, 129, 140, 248) : Color.FromArgb(255, 79, 70, 229));
        using var boxPen = new Pen(SceneHelpers.InnerBorder(dark), 1f);

        // 1. 3x3 Alignment x LineAlignment matrix
        var c1 = new RectangleF(pad, pad, cw, ch);
        SceneHelpers.DrawCard(g, c1, "Alignment × LineAlignment", Color.FromArgb(255, 99, 102, 241), dark);
        var inner1 = new RectangleF(c1.X + 12, c1.Y + 32, cw - 24, ch - 44);
        g.DrawRectangle(boxPen, inner1.X, inner1.Y, inner1.Width, inner1.Height);
        StringAlignment[] aligns = [StringAlignment.Near, StringAlignment.Center, StringAlignment.Far];
        string[] labels = ["TL", "TC", "TR", "ML", "MC", "MR", "BL", "BC", "BR"];
        for (int r = 0; r < 3; r++)
        for (int c = 0; c < 3; c++)
        {
            using var sf = new StringFormat { Alignment = aligns[c], LineAlignment = aligns[r] };
            g.DrawString(labels[r * 3 + c], smallFont, (r == 1 && c == 1) ? accentBrush : darkBrush, inner1, sf);
        }

        // 2. Multi-line MeasureString + HotkeyPrefix
        var c2 = new RectangleF(pad * 2 + cw, pad, cw, ch);
        SceneHelpers.DrawCard(g, c2, $"MeasureString + Hotkey ({hotkey})", Color.FromArgb(255, 16, 185, 129), dark);
        var inner2 = new RectangleF(c2.X + 12, c2.Y + 32, cw - 24, ch - 60);
        g.DrawRectangle(boxPen, inner2.X, inner2.Y, inner2.Width, inner2.Height);
        string hotkeySample = "&File &Open\r\nSave && &Exit\r\nCross-platform &SkiaSharp text layout engine";
        int cf, lf;
        using (var sf = new StringFormat(StringFormatFlags.LineLimit) { HotkeyPrefix = hotkey })
        {
            SizeF m = g.MeasureString(hotkeySample, bodyFont, inner2.Size, sf, out cf, out lf);
            g.DrawString(hotkeySample, bodyFont, darkBrush, inner2, sf);
            using var greenPen = new Pen(Color.FromArgb(255, 16, 185, 129), 1f);
            g.DrawRectangle(greenPen, inner2.X, inner2.Y, m.Width, m.Height);
            g.DrawString($"cf={cf}, lf={lf}, size={m.Width:F1}×{m.Height:F1}", smallFont, accentBrush, inner2.X, inner2.Bottom + 4);
        }

        // 3. Trimming & Ellipsis showcase
        var c3 = new RectangleF(pad, pad * 2 + ch, cw, ch);
        SceneHelpers.DrawCard(g, c3, $"StringTrimming.{trimming}", Color.FromArgb(255, 245, 158, 11), dark);
        string longPath = @"C:\Projects\System.Drawing.Skia\Samples\DrawingShowcase\Report.pdf";
        string longPara = "System.Drawing.Skia implements full GDI+ text wrapping, clipping, and ellipsis trimming.";

        var rowA = new RectangleF(c3.X + 12, c3.Y + 36, cw - 24, 20);
        g.DrawRectangle(boxPen, rowA.X, rowA.Y, rowA.Width, rowA.Height);
        using (var sf = new StringFormat(StringFormatFlags.NoWrap) { Trimming = trimming })
            g.DrawString(longPath, smallFont, darkBrush, rowA, sf);

        var rowB = new RectangleF(c3.X + 12, c3.Y + 66, cw - 24, ch - 82);
        g.DrawRectangle(boxPen, rowB.X, rowB.Y, rowB.Width, rowB.Height);
        using (var sf = new StringFormat(StringFormatFlags.LineLimit) { Trimming = trimming })
            g.DrawString(longPara + " " + longPara, bodyFont, darkBrush, rowB, sf);

        // 4. FontStyle variants
        var c4 = new RectangleF(pad * 2 + cw, pad * 2 + ch, cw, ch);
        SceneHelpers.DrawCard(g, c4, "FontStyle Variants", Color.FromArgb(255, 236, 72, 153), dark);
        (string Name, FontStyle Style)[] styles =
        [
            ("Regular 9.5pt Arial", FontStyle.Regular),
            ("Bold 9.5pt Arial", FontStyle.Bold),
            ("Italic 9.5pt Arial", FontStyle.Italic),
            ("Underline 9.5pt Arial", FontStyle.Underline),
            ("Strikeout 9.5pt Arial", FontStyle.Strikeout),
        ];
        for (int i = 0; i < styles.Length; i++)
        {
            using var sfFont = new Font("Arial", 9.5f, styles[i].Style);
            g.DrawString(styles[i].Name, sfFont, darkBrush, c4.X + 14, c4.Y + 34 + i * 24);
        }

        return $"Trimming={trimming}, Hotkey={hotkey}, cf={cf}, lf={lf}";
    }
}
