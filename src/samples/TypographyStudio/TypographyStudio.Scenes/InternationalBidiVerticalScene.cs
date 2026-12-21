using System.Drawing;
using TypographyStudio.Core;

namespace TypographyStudio.Scenes;

public sealed class InternationalBidiVerticalScene : ITypographyScene
{
    public TypographySceneDescriptor Descriptor { get; } = new(
        Id: "international-bidi-vertical",
        Title: "International, BiDi RTL & Vertical Scripts",
        Category: TypographyCategory.GlobalScripts,
        Summary: "Verifies European diacritics, Unicode BiDi visual reordering (DirectionRightToLeft with mixed Latin, numbers, and brackets), and DirectionVertical column layout.",
        Highlights:
        [
            "StringFormatFlags.DirectionRightToLeft (UAX #9)",
            "Mixed LTR/RTL bracket mirroring & numerals",
            "DirectionVertical LTR & RTL column flow",
            "Multilingual European & Greek diacritics",
        ],
        SampleCode: """
            using var rtl = new StringFormat(StringFormatFlags.DirectionRightToLeft);
            g.DrawString("Order (2026) — Price: 450 EUR", font, Brushes.Black, rect, rtl);

            using var vert = new StringFormat(StringFormatFlags.DirectionVertical);
            g.DrawString("VERTICAL SIGNAGE 01", font, Brushes.Black, colRect, vert);
            """,
        Parameters:
        [
            new("RightToLeft", "DirectionRightToLeft", ParameterKind.Toggle),
            new("VerticalFlow", "Vertical RTL Columns", ParameterKind.Toggle),
            new("ThemeIndex", "Surface Theme", ParameterKind.Choice, Choices: ["Editorial Light", "Midnight Slate"]),
        ]);

    public string Render(Graphics g, int width, int height, TypographyParameters p)
    {
        bool dark = p.ThemeIndex == 1;
        TypographySceneHelpers.DrawStudioBackdrop(g, width, height, p.ThemeIndex);

        Color ink = dark ? Color.FromArgb(241, 245, 249) : Color.FromArgb(15, 23, 42);
        Color muted = dark ? Color.FromArgb(148, 163, 184) : Color.FromArgb(71, 85, 105);
        using var inkBrush = new SolidBrush(ink);
        using var mutedBrush = new SolidBrush(muted);
        using var boxPen = new Pen(dark ? Color.FromArgb(65, 148, 163, 184) : Color.FromArgb(203, 213, 225), 1f);

        float leftW = (width - 40f) * 0.62f;
        float rightW = width - 40f - leftW;
        float topH = (height - 40f) * 0.50f;
        float botH = height - 40f - topH;

        // Top Left: European Multilingual Diacritics
        var c1 = TypographySceneHelpers.DrawSpecimenCard(
            g, 14, 14, leftW, topH,
            "Multilingual Diacritics & Extended Latin / Greek",
            Color.FromArgb(14, 165, 233), dark);

        (string Lang, string Phrase)[] phrases =
        [
            ("NL", "Nederlands: Pa's wijze lynx bezag vroom het fikse aquaduct — €1.250,00"),
            ("DE", "Deutsch: Zwölf Boxkämpfer jagen Viktor quer über den großen Sylter Deich"),
            ("FR", "Français: Voix ambiguë d'un cœur qui, au zéphyr, préfère les jattes de kiwis"),
            ("ES", "Español: El veloz murciélago hindú comía feliz cardillo y kiwi — ¿¡2026!?"),
            ("PL", "Polski: Pchnąć w tę łódź jeża lub ośm skrzyń fig · żółć"),
            ("EL", "Ελληνικά: Ταχίστη αλώπηξ βαφής ψημένη γη, δρασκελίζει υπέρ νωθρού κυνός"),
        ];

        using var tagFont = new Font("Arial", 8f, FontStyle.Bold);
        using var textFont = new Font("Arial", 9.5f, FontStyle.Regular);
        using var accent = new SolidBrush(Color.FromArgb(14, 165, 233));

        float rowH = (c1.Height - 4f) / phrases.Length;
        for (int i = 0; i < phrases.Length; i++)
        {
            float y = c1.Y + i * rowH;
            g.DrawString(phrases[i].Lang, tagFont, accent, c1.X, y + 3f);
            g.DrawString(phrases[i].Phrase, textFont, inkBrush, new RectangleF(c1.X + 28f, y + 2f, c1.Width - 28f, rowH));
        }

        // Bottom Left: BiDi DirectionRightToLeft Layout
        var c2 = TypographySceneHelpers.DrawSpecimenCard(
            g, 14, 26 + topH, leftW, botH,
            $"BiDi Reordering (DirectionRightToLeft = {p.RightToLeft})",
            Color.FromArgb(168, 85, 247), dark);

        var rtlBox = new RectangleF(c2.X + 6, c2.Y + 6, c2.Width - 12, c2.Height - 12);
        g.DrawRectangle(boxPen, rtlBox.X, rtlBox.Y, rtlBox.Width, rtlBox.Height);

        using var rtlSf = new StringFormat(p.RightToLeft ? StringFormatFlags.DirectionRightToLeft : 0);
        using var rtlFont = new Font("Arial", 10.5f, FontStyle.Regular);

        string bidiSample =
            "Invoice #4092 (2026-Q4): Cross-Platform SkiaSharp Engine.\n" +
            "Mixed numerals [123 + 456 = 579] & brackets (a < b).\n" +
            "Alignment flips Near/Far automatically under RTL.\n" +
            "Hello 1234 — System.Drawing.Common Parity Test!";

        g.DrawString(bidiSample, rtlFont, inkBrush, rtlBox, rtlSf);

        // Right Full Height: DirectionVertical Columns
        var c3 = TypographySceneHelpers.DrawSpecimenCard(
            g, 26 + leftW, 14, rightW, height - 28,
            $"DirectionVertical (RTL Cols = {p.VerticalFlow})",
            Color.FromArgb(16, 185, 129), dark);

        var vertBox = new RectangleF(c3.X + 8, c3.Y + 8, c3.Width - 16, c3.Height - 16);
        g.DrawRectangle(boxPen, vertBox.X, vertBox.Y, vertBox.Width, vertBox.Height);

        StringFormatFlags vFlags = StringFormatFlags.DirectionVertical;
        if (p.VerticalFlow) vFlags |= StringFormatFlags.DirectionRightToLeft;

        using var vertSf = new StringFormat(vFlags) { Alignment = StringAlignment.Near };
        using var vertFont = new Font("Arial", 11.5f, FontStyle.Bold);

        string vertSample =
            "COLUMN 01: VERTICAL TYPOGRAPHY\n" +
            "COLUMN 02: SYSTEM.DRAWING.SKIA\n" +
            "COLUMN 03: ROTATED 90° FLOW\n" +
            "COLUMN 04: MULTILINE SIGNAGE\n" +
            "COLUMN 05: CROSS-PLATFORM .NET";

        g.DrawString(vertSample, vertFont, inkBrush, vertBox, vertSf);

        return $"RTL={p.RightToLeft}, VerticalRTL={p.VerticalFlow}, 6 languages";
    }
}
