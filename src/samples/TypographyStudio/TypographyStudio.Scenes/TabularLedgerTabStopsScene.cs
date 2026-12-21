using System.Drawing;
using TypographyStudio.Core;

namespace TypographyStudio.Scenes;

public sealed class TabularLedgerTabStopsScene : ITypographyScene
{
    public TypographySceneDescriptor Descriptor { get; } = new(
        Id: "tabular-tabstops",
        Title: "Tabular Ledgers & Custom Tab Stops",
        Category: TypographyCategory.Layout,
        Summary: "Showcases StringFormat.SetTabStops(firstTabOffset, tabStops) to align multi-column financial reports, invoices, and telemetry tables inside single DrawString calls.",
        Highlights:
        [
            "StringFormat.SetTabStops multi-column layout",
            "Repeating & custom firstTabOffset stops",
            "Enterprise financial ledger & API report",
            "Zero manual X-offset arithmetic per column",
        ],
        SampleCode: """
            using var sf = new StringFormat();
            sf.SetTabStops(0f, [175f, 105f, 105f, 95f]);
            string rows = "Engine\tParity\tFrame Time\tSpeedup\tStatus\n" +
                          "TextLayout\t98.4%\t1.12 ms\t3.2x\tPASS";
            g.DrawString(rows, font, Brushes.Black, tableRect, sf);
            """,
        Parameters:
        [
            new("FontFamilyName", "Table Typeface", ParameterKind.Choice, Choices: ["Arial", "Segoe UI", "Consolas"]),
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

        float topH = (height - 40f) * 0.56f;
        float botH = height - 40f - topH;

        // Top Card: Enterprise Financial Quarterly Ledger with Custom Tab Stops
        var topCard = TypographySceneHelpers.DrawSpecimenCard(
            g, 14, 14, width - 28, topH,
            "Quarterly Infrastructure & Telemetry Ledger (StringFormat.SetTabStops)",
            Color.FromArgb(16, 185, 129), dark);

        float w = topCard.Width - 16f;
        float c1 = MathF.Round(w * 0.34f);
        float c2 = MathF.Round(w * 0.17f);
        float c3 = MathF.Round(w * 0.17f);
        float c4 = MathF.Round(w * 0.16f);

        using var sf = new StringFormat();
        sf.SetTabStops(0f, [c1, c2, c3, c4]);

        // Vertical column guide lines matching exact tab stops
        using var guidePen = new Pen(dark ? Color.FromArgb(35, 148, 163, 184) : Color.FromArgb(226, 232, 240), 1f);
        float gx = topCard.X + 8f;
        float[] stops = [c1, c1 + c2, c1 + c2 + c3, c1 + c2 + c3 + c4];
        foreach (float stop in stops)
        {
            g.DrawLine(guidePen, gx + stop, topCard.Y + 4f, gx + stop, topCard.Bottom - 6f);
        }

        using var hdrBg = new SolidBrush(dark ? Color.FromArgb(40, 16, 185, 129) : Color.FromArgb(236, 253, 245));
        g.FillRectangle(hdrBg, gx, topCard.Y + 4f, w, 24f);

        using var hdrFont = new Font(p.FontFamilyName, 9.5f, FontStyle.Bold);
        using var rowFont = new Font(p.FontFamilyName, 9.5f, FontStyle.Regular);
        using var accentBrush = new SolidBrush(Color.FromArgb(dark ? 52 : 5, dark ? 211 : 150, dark ? 153 : 105));

        string header = "WORKLOAD MODULE\tGDI+ (ms)\tSKIA (ms)\tPARITY\tSTATUS";
        g.DrawString(header, hdrFont, accentBrush, new RectangleF(gx, topCard.Y + 8f, w, 22f), sf);

        string ledgerBody =
            "Financial Analytics Charts\t4.14 ms\t1.73 ms\t96.4%\tVERIFIED\n" +
            "CAD Mechanical Blueprint\t4.01 ms\t1.86 ms\t98.1%\tVERIFIED\n" +
            "Hatch & Texture Brushes\t5.13 ms\t1.04 ms\t96.7%\tVERIFIED\n" +
            "Typography & Trimming\t3.46 ms\t0.99 ms\t95.9%\tVERIFIED\n" +
            "Linear & Path Gradients\t4.65 ms\t1.49 ms\t96.2%\tVERIFIED\n" +
            "PDF Report Pagination\t3.92 ms\t1.18 ms\t97.3%\tVERIFIED\n" +
            "Vector Path Outlines\t2.88 ms\t0.94 ms\t97.8%\tVERIFIED";

        g.DrawString(ledgerBody, rowFont, inkBrush, new RectangleF(gx, topCard.Y + 34f, w, topCard.Height - 38f), sf);

        // Bottom Card: Non-Zero firstTabOffset Demonstration
        var botCard = TypographySceneHelpers.DrawSpecimenCard(
            g, 14, 26 + topH, width - 28, botH,
            "Custom FirstTabOffset = 36px + Repeating 120px Stops (Key-Value Spec Sheet)",
            Color.FromArgb(99, 102, 241), dark);

        using var sf2 = new StringFormat();
        sf2.SetTabStops(36f, [130f, 150f, 130f]);

        string specSheet =
            "Target\t.NET 10.0\tRuntime\tWindows / Linux / macOS\n" +
            "Backend\tSkiaSharp 3.x\tAPI Surface\tSystem.Drawing.Common\n" +
            "Interop\tZero-Copy SKCanvas\tCompatibility\tBinary Drop-In Shim\n" +
            "Font Engine\tGrid-Fit + Typographic\tText Layout\tBiDi · Vertical · Tabs";

        g.DrawString(specSheet, rowFont, inkBrush, new RectangleF(botCard.X + 8, botCard.Y + 8, botCard.Width - 16, botCard.Height - 14), sf2);

        return $"{p.FontFamilyName} · SetTabStops([{(int)c1}, {(int)c2}, {(int)c3}, {(int)c4}])";
    }
}
