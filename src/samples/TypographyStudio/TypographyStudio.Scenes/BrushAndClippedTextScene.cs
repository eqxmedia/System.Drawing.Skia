using System.Drawing;
using System.Drawing.Drawing2D;
using TypographyStudio.Core;

namespace TypographyStudio.Scenes;

public sealed class BrushAndClippedTextScene : ITypographyScene
{
    public TypographySceneDescriptor Descriptor { get; } = new(
        Id: "brush-clipped-text",
        Title: "Brush-Filled & Clipped Typography",
        Category: TypographyCategory.VectorEffects,
        Summary: "Demonstrates DrawString painted directly with LinearGradientBrush, HatchBrush, and TextureBrush, plus Graphics.SetClip(GraphicsPath) masking vector art inside letterforms.",
        Highlights:
        [
            "DrawString with angled LinearGradientBrush",
            "DrawString with HatchBrush & TextureBrush",
            "Graphics.SetClip(textPath) vector masking",
            "Interactive shader angle control",
        ],
        SampleCode: """
            using var grad = new LinearGradientBrush(rect, Color.Indigo, Color.DeepSkyBlue, angle);
            g.DrawString("GRADIENT TEXT", displayFont, grad, rect, sfCenter);

            using var clipPath = new GraphicsPath();
            clipPath.AddString("CLIPPED", family, (int)FontStyle.Bold, 64f, rect, sfCenter);
            g.SetClip(clipPath);
            // Draw rich geometric artwork masked strictly inside the letters!
            """,
        Parameters:
        [
            new("Angle", "Gradient Angle", ParameterKind.Slider, Min: 0, Max: 360, Step: 5, Unit: "°"),
            new("ThemeIndex", "Surface Theme", ParameterKind.Choice, Choices: ["Editorial Light", "Midnight Slate"]),
        ]);

    public string Render(Graphics g, int width, int height, TypographyParameters p)
    {
        bool dark = p.ThemeIndex == 1;
        TypographySceneHelpers.DrawStudioBackdrop(g, width, height, p.ThemeIndex);

        float halfW = (width - 40f) * 0.5f;
        float topH = (height - 40f) * 0.46f;
        float botH = height - 40f - topH;

        using var sfCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

        // Card 1: LinearGradientBrush DrawString
        var c1 = TypographySceneHelpers.DrawSpecimenCard(
            g, 14, 14, halfW, topH,
            $"DrawString + LinearGradientBrush ({p.Angle:F0}°)",
            Color.FromArgb(99, 102, 241), dark);

        using (var font = new Font("Arial", 30f, FontStyle.Bold))
        using (var grad = new LinearGradientBrush(c1, Color.FromArgb(99, 102, 241), Color.FromArgb(16, 185, 129), p.Angle))
        {
            grad.InterpolationColors = new ColorBlend
            {
                Colors = [Color.FromArgb(99, 102, 241), Color.FromArgb(14, 165, 233), Color.FromArgb(16, 185, 129)],
                Positions = [0f, 0.5f, 1f],
            };
            g.DrawString("GRADIENT", font, grad, c1, sfCenter);
        }

        // Card 2: HatchBrush + TextureBrush DrawString
        var c2 = TypographySceneHelpers.DrawSpecimenCard(
            g, 26 + halfW, 14, halfW, topH,
            "DrawString + HatchBrush & TextureBrush",
            Color.FromArgb(245, 158, 11), dark);

        var upperHalf = new RectangleF(c2.X, c2.Y, c2.Width, c2.Height * 0.5f);
        var lowerHalf = new RectangleF(c2.X, c2.Y + c2.Height * 0.5f, c2.Width, c2.Height * 0.5f);

        using (var font = new Font("Arial", 26f, FontStyle.Bold))
        using (var hatch = new HatchBrush(HatchStyle.DiagonalCross, Color.FromArgb(245, 158, 11), Color.FromArgb(180, 83, 9)))
        {
            g.DrawString("HATCHED", font, hatch, upperHalf, sfCenter);
        }

        using (var tile = CreatePatternTile())
        using (var texBrush = new TextureBrush(tile, WrapMode.Tile))
        using (var font = new Font("Arial", 26f, FontStyle.Bold))
        {
            g.DrawString("TEXTURED", font, texBrush, lowerHalf, sfCenter);
        }

        // Bottom Full-Width Card: Text-Path Clipping Mask revealing Geometric Artwork
        var c3 = TypographySceneHelpers.DrawSpecimenCard(
            g, 14, 26 + topH, width - 28, botH,
            "Graphics.SetClip(GraphicsPath) — Masked Vector Artwork Inside Letters",
            Color.FromArgb(236, 72, 153), dark);

        using var family = new FontFamily("Arial");
        float bigSize = MathF.Min(82f, c3.Height * 0.68f);
        using var textPath = new GraphicsPath();
        textPath.AddString("SYSTEM.DRAWING", family, (int)FontStyle.Bold, bigSize, c3, sfCenter);

        var saved = g.Save();
        g.SetClip(textPath);

        using (var aurora = new LinearGradientBrush(c3, Color.FromArgb(30, 27, 75), Color.FromArgb(14, 165, 233), p.Angle))
        {
            aurora.InterpolationColors = new ColorBlend
            {
                Colors =
                [
                    Color.FromArgb(79, 70, 229),
                    Color.FromArgb(236, 72, 153),
                    Color.FromArgb(245, 158, 11),
                    Color.FromArgb(16, 185, 129),
                ],
                Positions = [0f, 0.35f, 0.68f, 1f],
            };
            g.FillRectangle(aurora, c3);
        }

        using (var stripePen = new Pen(Color.FromArgb(95, 255, 255, 255), 3f))
        {
            for (float sx = c3.X - 120f; sx < c3.Right + 120f; sx += 18f)
            {
                g.DrawLine(stripePen, sx, c3.Bottom, sx + 90f, c3.Top);
            }
        }

        g.Restore(saved);

        using (var rim = new Pen(dark ? Color.FromArgb(210, 226, 232, 240) : Color.FromArgb(200, 30, 41, 59), 1.4f))
        {
            g.DrawPath(rim, textPath);
        }

        return $"Angle={p.Angle:F0}° · LinearGradient + Hatch + Texture + SetClip";
    }

    private static Bitmap CreatePatternTile()
    {
        var bmp = new Bitmap(16, 16);
        using var tg = Graphics.FromImage(bmp);
        tg.Clear(Color.FromArgb(14, 165, 233));
        using var b1 = new SolidBrush(Color.FromArgb(99, 102, 241));
        using var b2 = new SolidBrush(Color.FromArgb(56, 189, 248));
        tg.FillRectangle(b1, 0, 0, 8, 8);
        tg.FillRectangle(b1, 8, 8, 8, 8);
        tg.FillEllipse(b2, 4, 4, 8, 8);
        return bmp;
    }
}
