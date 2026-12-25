using System.Drawing;
using DrawingShowcase.Abstractions;

namespace DrawingShowcase.Scenes;

internal sealed class BidiAndVerticalTextScene : IShowcaseScene
{
    public SceneDescriptor Descriptor { get; } = new(
        Id: "typography-bidi-vertical",
        Title: "RTL Bidi & Vertical Text",
        Subtitle: "DirectionRightToLeft (UAX #9), DirectionVertical & GenericTypographic",
        Category: SceneCategory.Typography,
        Description: "Tests StringFormatFlags.DirectionRightToLeft (right alignment + Unicode Bidi run reordering), DirectionVertical (90° top-to-bottom columns), and GenericDefault vs GenericTypographic metrics.",
        Highlights: ["UAX #9 Bidi reordering (RTL)", "DirectionVertical column layout", "GenericDefault vs GenericTypographic", "NoWrap + Far alignment trimming"],
        Parameters:
        [
            new("PaletteIndex", "Text Color", ParameterControlKind.Choice, Choices: ["Indigo", "Emerald", "Amber", "Rose"]),
        ],
        SourceCode: """
            using var sfRtl = new StringFormat(StringFormatFlags.DirectionRightToLeft);
            g.DrawString("Hello\r\n1234 1&2345& 1&&23456 123 12", font, brush, rtlBox, sfRtl);

            using var sfVert = new StringFormat(StringFormatFlags.DirectionVertical);
            g.DrawString("Vertical\r\nColumn 1\r\nColumn 2", font, brush, vertBox, sfVert);
            """);

    public string? Render(Graphics g, int width, int height, SceneParameters p)
    {
        bool dark = p.DarkTheme;
        SceneHelpers.DrawSubtleGrid(g, width, height, dark);
        Color accent = SceneHelpers.GetAccent(p.PaletteIndex, dark);
        int pad = 14;
        float cw = (width - pad * 3) / 2f;
        float ch = (height - pad * 3) / 2f;

        using var textFont = new Font("Arial", 8.5f);
        using var smallFont = new Font("Arial", 7.5f);
        using var brush = new SolidBrush(accent);
        using var darkBrush = new SolidBrush(SceneHelpers.TextPrimary(dark));
        using var boxPen = new Pen(SceneHelpers.InnerBorder(dark), 1f);

        string bidiSample = "Hello\r\n1234 1&2345& 1&&23456 123 12 123&45\r\nVersion 10.0 (Skia)";

        // 1. DirectionRightToLeft
        var c1 = new RectangleF(pad, pad, cw, ch);
        SceneHelpers.DrawCard(g, c1, "DirectionRightToLeft (Bidi)", accent, dark);
        var b1 = new RectangleF(c1.X + 14, c1.Y + 34, cw - 28, ch - 48);
        g.DrawRectangle(boxPen, b1.X, b1.Y, b1.Width, b1.Height);
        using (var sfRtl = new StringFormat(StringFormatFlags.DirectionRightToLeft))
        {
            g.DrawString(bidiSample, textFont, brush, b1, sfRtl);
        }

        // 2. DirectionVertical
        var c2 = new RectangleF(pad * 2 + cw, pad, cw, ch);
        SceneHelpers.DrawCard(g, c2, "DirectionVertical (90° Columns)", Color.FromArgb(255, 16, 185, 129), dark);
        var b2 = new RectangleF(c2.X + 14, c2.Y + 34, cw - 28, ch - 48);
        g.DrawRectangle(boxPen, b2.X, b2.Y, b2.Width, b2.Height);
        using (var sfVert = new StringFormat(StringFormatFlags.DirectionVertical))
        {
            g.DrawString(bidiSample, textFont, darkBrush, b2, sfVert);
        }

        // 3. NoWrap + Far alignment trimming
        var c3 = new RectangleF(pad, pad * 2 + ch, cw, ch);
        SceneHelpers.DrawCard(g, c3, "NoWrap + Alignment.Far", Color.FromArgb(255, 245, 158, 11), dark);
        var b3 = new RectangleF(c3.X + 14, c3.Y + 38, cw - 28, ch - 54);
        g.DrawRectangle(boxPen, b3.X, b3.Y, b3.Width, b3.Height);
        using (var sfNoWrapFar = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Far })
        {
            g.DrawString("Short\r\n1234 1&2345& 1&&23456 1234567890 ABCDEFGHIJ", textFont, darkBrush, b3, sfNoWrapFar);
        }

        // 4. GenericDefault vs GenericTypographic
        var c4 = new RectangleF(pad * 2 + cw, pad * 2 + ch, cw, ch);
        SceneHelpers.DrawCard(g, c4, "GenericDefault vs Typographic", Color.FromArgb(255, 236, 72, 153), dark);
        string probe = "Typography 12345";
        using var largeFont = new Font("Arial", 12f);
        SizeF sDef = g.MeasureString(probe, largeFont, PointF.Empty, StringFormat.GenericDefault);
        SizeF sTypo = g.MeasureString(probe, largeFont, PointF.Empty, StringFormat.GenericTypographic);

        float rx = c4.X + 16;
        using var greenPen = new Pen(Color.FromArgb(255, 16, 185, 129), 1f);
        using var pinkPen = new Pen(Color.FromArgb(255, 236, 72, 153), 1f);

        g.DrawString(probe, largeFont, darkBrush, rx, c4.Y + 42, StringFormat.GenericDefault);
        g.DrawRectangle(greenPen, rx, c4.Y + 42, sDef.Width, sDef.Height);
        g.DrawString($"GenericDefault: {sDef.Width:F1} × {sDef.Height:F1}", smallFont, darkBrush, rx, c4.Y + 66);

        g.DrawString(probe, largeFont, brush, rx, c4.Y + 92, StringFormat.GenericTypographic);
        g.DrawRectangle(pinkPen, rx, c4.Y + 92, sTypo.Width, sTypo.Height);
        g.DrawString($"GenericTypographic: {sTypo.Width:F1} × {sTypo.Height:F1}", smallFont, darkBrush, rx, c4.Y + 116);

        return $"Default={sDef.Width:F1}px vs Typographic={sTypo.Width:F1}px";
    }
}
