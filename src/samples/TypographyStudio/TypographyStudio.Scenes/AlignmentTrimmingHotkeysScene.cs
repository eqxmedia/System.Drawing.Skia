using System.Drawing;
using System.Drawing.Text;
using TypographyStudio.Core;

namespace TypographyStudio.Scenes;

public sealed class AlignmentTrimmingHotkeysScene : ITypographyScene
{
    public TypographySceneDescriptor Descriptor { get; } = new(
        Id: "alignment-trimming-hotkeys",
        Title: "Alignment, Trimming & Hotkeys",
        Category: TypographyCategory.Controls,
        Summary: "Exhaustively tests 9-point Alignment × LineAlignment positioning, all 6 StringTrimming modes (including EllipsisPath), and HotkeyPrefix (&) mnemonic underlines.",
        Highlights:
        [
            "3×3 Alignment × LineAlignment matrix",
            "All 6 StringTrimming modes compared simultaneously",
            "EllipsisPath smart directory truncation",
            "HotkeyPrefix.Show / Hide / None & escaped &&",
        ],
        SampleCode: """
            using var sf = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.EllipsisPath,
                HotkeyPrefix = HotkeyPrefix.Show,
            };
            g.DrawString("&Save && E&xport Document", font, Brushes.Black, rect, sf);
            """,
        Parameters:
        [
            new("HotkeyIndex", "HotkeyPrefix", ParameterKind.Choice, Choices: ["None", "Show", "Hide"]),
            new("LineLimit", "LineLimit", ParameterKind.Toggle),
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
        using var accentBrush = new SolidBrush(Color.FromArgb(99, 102, 241));
        using var boxPen = new Pen(dark ? Color.FromArgb(65, 148, 163, 184) : Color.FromArgb(203, 213, 225), 1f);

        float halfW = (width - 40f) * 0.5f;
        float topH = (height - 40f) * 0.48f;
        float botH = height - 40f - topH;

        // Card 1: 9-point alignment grid
        var c1 = TypographySceneHelpers.DrawSpecimenCard(
            g, 14, 14, halfW, topH,
            "9-Point Alignment × LineAlignment",
            Color.FromArgb(99, 102, 241), dark);

        var alignBox = new RectangleF(c1.X + 4, c1.Y + 4, c1.Width - 8, c1.Height - 8);
        g.DrawRectangle(boxPen, alignBox.X, alignBox.Y, alignBox.Width, alignBox.Height);
        using var crossPen = new Pen(dark ? Color.FromArgb(35, 148, 163, 184) : Color.FromArgb(226, 232, 240), 1f);
        g.DrawLine(crossPen, alignBox.X + alignBox.Width * 0.5f, alignBox.Y, alignBox.X + alignBox.Width * 0.5f, alignBox.Bottom);
        g.DrawLine(crossPen, alignBox.X, alignBox.Y + alignBox.Height * 0.5f, alignBox.Right, alignBox.Y + alignBox.Height * 0.5f);

        using var smallFont = new Font("Arial", 9f, FontStyle.Regular);
        using var boldFont = new Font("Arial", 9f, FontStyle.Bold);
        StringAlignment[] aligns = [StringAlignment.Near, StringAlignment.Center, StringAlignment.Far];
        string[] hNames = ["Near", "Center", "Far"];
        string[] vNames = ["Top", "Mid", "Bot"];

        for (int r = 0; r < 3; r++)
        {
            for (int c = 0; c < 3; c++)
            {
                using var sf = new StringFormat { Alignment = aligns[c], LineAlignment = aligns[r] };
                bool center = r == 1 && c == 1;
                g.DrawString($"{vNames[r]}-{hNames[c]}", center ? boldFont : smallFont, center ? accentBrush : inkBrush, alignBox, sf);
            }
        }

        // Card 2: HotkeyPrefix Showcase
        var c2 = TypographySceneHelpers.DrawSpecimenCard(
            g, 26 + halfW, 14, halfW, topH,
            $"HotkeyPrefix ({(HotkeyPrefix)p.HotkeyIndex}) & Escaped Ampersands",
            Color.FromArgb(16, 185, 129), dark);

        var hk = (HotkeyPrefix)Math.Clamp(p.HotkeyIndex, 0, 2);
        string[] menuItems =
        [
            "&File  |  &New Project  |  &Open Workspace",
            "&Save && E&xport to Cross-Platform SkiaSharp",
            "Print &Preview  |  Page &Setup  |  &Quit",
            "R&&D Engineering & Benchmarks (&100% Parity)",
        ];

        using var hkSf = new StringFormat { HotkeyPrefix = hk };
        using var menuFont = new Font("Arial", 10f, FontStyle.Regular);
        float mRowH = (c2.Height - 10f) / menuItems.Length;
        for (int i = 0; i < menuItems.Length; i++)
        {
            var r = new RectangleF(c2.X + 4, c2.Y + 4 + i * mRowH, c2.Width - 8, mRowH - 6);
            g.DrawRectangle(boxPen, r.X, r.Y, r.Width, r.Height);
            hkSf.LineAlignment = StringAlignment.Center;
            g.DrawString(menuItems[i], menuFont, inkBrush, r, hkSf);
        }

        // Bottom full-width card: All 6 StringTrimming modes side-by-side
        var c3 = TypographySceneHelpers.DrawSpecimenCard(
            g, 14, 26 + topH, width - 28, botH,
            "All 6 StringTrimming Modes (Constrained Single-Line Boxes)",
            Color.FromArgb(245, 158, 11), dark);

        StringTrimming[] modes =
        [
            StringTrimming.None,
            StringTrimming.Character,
            StringTrimming.Word,
            StringTrimming.EllipsisCharacter,
            StringTrimming.EllipsisWord,
            StringTrimming.EllipsisPath,
        ];

        using var tagFont = new Font("Arial", 8f, FontStyle.Bold);
        using var trimFont = new Font("Arial", 9.5f, FontStyle.Regular);
        float tColW = (c3.Width - 16f) * 0.5f;
        float tRowH = (c3.Height - 8f) / 3f;

        for (int i = 0; i < modes.Length; i++)
        {
            int col = i / 3;
            int row = i % 3;
            float tx = c3.X + col * (tColW + 16f);
            float ty = c3.Y + row * tRowH;

            g.DrawString(modes[i].ToString(), tagFont, accentBrush, tx, ty);
            var box = new RectangleF(tx, ty + 14f, tColW * 0.86f, 24f);
            g.DrawRectangle(boxPen, box.X, box.Y, box.Width, box.Height);

            string sample = modes[i] == StringTrimming.EllipsisPath
                ? @"C:\Enterprise\CrossPlatform\System.Drawing.Skia\TypographyStudio\SpecimenReport.pdf"
                : "System.Drawing.Skia delivers pixel-accurate text trimming across every desktop platform.";

            using var tsf = new StringFormat
            {
                Trimming = modes[i],
                FormatFlags = StringFormatFlags.NoWrap | (p.LineLimit ? StringFormatFlags.LineLimit : 0),
                LineAlignment = StringAlignment.Center,
            };
            g.DrawString(sample, trimFont, inkBrush, box, tsf);
        }

        return $"Hotkey={hk}, LineLimit={p.LineLimit}, 6 Trimming modes";
    }
}
