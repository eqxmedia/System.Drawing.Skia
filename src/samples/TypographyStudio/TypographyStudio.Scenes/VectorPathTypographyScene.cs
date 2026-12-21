using System.Drawing;
using System.Drawing.Drawing2D;
using TypographyStudio.Core;

namespace TypographyStudio.Scenes;

public sealed class VectorPathTypographyScene : ITypographyScene
{
    public TypographySceneDescriptor Descriptor { get; } = new(
        Id: "vector-path-typography",
        Title: "GraphicsPath.AddString & Vector Outlines",
        Category: TypographyCategory.VectorEffects,
        Summary: "Converts glyph contours into Bézier GraphicsPath geometry via AddString for outlined display headlines, gradient fills, drop shadows, HatchBrush stencils, and perspective Warp.",
        Highlights:
        [
            "GraphicsPath.AddString with StringFormat alignment",
            "Multi-stop LinearGradientBrush fill + Pen outline",
            "Architectural HatchBrush stencil typography",
            "GraphicsPath.Warp perspective poster text",
        ],
        SampleCode: """
            using var path = new GraphicsPath();
            path.AddString("SKIA TYPE", family, (int)FontStyle.Bold, 56f, rect, sfCenter);
            g.FillPath(gradientBrush, path);
            g.DrawPath(outlinePen, path);
            """,
        Parameters:
        [
            new("FontFamilyName", "Display Face", ParameterKind.Choice, Choices: ["Arial", "Georgia", "Times New Roman", "Impact"]),
            new("StrokeWidth", "Outline Width", ParameterKind.Slider, Min: 1, Max: 5, Step: 0.5, Unit: "px"),
            new("ThemeIndex", "Surface Theme", ParameterKind.Choice, Choices: ["Editorial Light", "Midnight Slate"]),
        ]);

    public string Render(Graphics g, int width, int height, TypographyParameters p)
    {
        bool dark = p.ThemeIndex == 1;
        TypographySceneHelpers.DrawStudioBackdrop(g, width, height, p.ThemeIndex);

        float topH = (height - 40f) * 0.46f;
        float botH = height - 40f - topH;
        float halfW = (width - 40f) * 0.5f;

        using var family = new FontFamily(p.FontFamilyName);
        using var sfCenter = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
        };

        // Top Full-Width Hero: Gradient + Drop Shadow + Rounded Vector Outline
        var hero = TypographySceneHelpers.DrawSpecimenCard(
            g, 14, 14, width - 28, topH,
            $"Outlined Gradient Display Headline — GraphicsPath.AddString ({p.FontFamilyName})",
            Color.FromArgb(99, 102, 241), dark);

        float heroSize = MathF.Min(64f, hero.Height * 0.56f);
        using (var path = new GraphicsPath())
        {
            path.AddString("SKIA TYPOGRAPHY", family, (int)FontStyle.Bold, heroSize, hero, sfCenter);

            // Soft offset shadow
            using (var shadowPath = (GraphicsPath)path.Clone())
            using (var m = new Matrix())
            using (var shadowBrush = new SolidBrush(Color.FromArgb(dark ? 110 : 55, 15, 23, 42)))
            {
                m.Translate(4f, 5f);
                shadowPath.Transform(m);
                g.FillPath(shadowBrush, shadowPath);
            }

            // Multi-stop gradient fill
            using var grad = new LinearGradientBrush(hero, Color.FromArgb(99, 102, 241), Color.FromArgb(14, 165, 233), 25f);
            grad.InterpolationColors = new ColorBlend
            {
                Colors =
                [
                    Color.FromArgb(99, 102, 241),
                    Color.FromArgb(168, 85, 247),
                    Color.FromArgb(236, 72, 153),
                    Color.FromArgb(245, 158, 11),
                ],
                Positions = [0f, 0.35f, 0.7f, 1f],
            };
            using var pen = new Pen(dark ? Color.FromArgb(248, 250, 252) : Color.FromArgb(15, 23, 42), p.StrokeWidth)
            {
                LineJoin = LineJoin.Round,
            };

            g.FillPath(grad, path);
            g.DrawPath(pen, path);
        }

        // Bottom Left: HatchBrush Stencil Typography
        var leftCard = TypographySceneHelpers.DrawSpecimenCard(
            g, 14, 26 + topH, halfW, botH,
            "Blueprint HatchBrush Stencil Outline",
            Color.FromArgb(14, 165, 233), dark);

        float subSize = MathF.Min(54f, leftCard.Height * 0.50f);
        using (var path = new GraphicsPath())
        {
            path.AddString("VECTOR", family, (int)FontStyle.Bold, subSize, leftCard, sfCenter);
            using var hatch = new HatchBrush(
                HatchStyle.ForwardDiagonal,
                Color.FromArgb(14, 165, 233),
                dark ? Color.FromArgb(255, 15, 23, 42) : Color.FromArgb(255, 224, 242, 254));
            using var outline = new Pen(Color.FromArgb(2, 132, 199), p.StrokeWidth) { LineJoin = LineJoin.Round };

            g.FillPath(hatch, path);
            g.DrawPath(outline, path);
        }

        // Bottom Right: Perspective-Warped Typography via GraphicsPath.Warp
        var rightCard = TypographySceneHelpers.DrawSpecimenCard(
            g, 26 + halfW, 26 + topH, halfW, botH,
            "Perspective Warp (GraphicsPath.Warp)",
            Color.FromArgb(236, 72, 153), dark);

        using (var path = new GraphicsPath())
        {
            path.AddString("PARITY", family, (int)FontStyle.Bold, subSize, new RectangleF(0, 0, 260, 80), sfCenter);
            RectangleF bounds = path.GetBounds();
            if (bounds.Width > 1f && bounds.Height > 1f)
            {
                PointF[] dest =
                [
                    new(rightCard.X + 34f, rightCard.Y + 26f),
                    new(rightCard.Right - 34f, rightCard.Y + 12f),
                    new(rightCard.X + 12f, rightCard.Bottom - 16f),
                    new(rightCard.Right - 12f, rightCard.Bottom - 26f),
                ];
                path.Warp(dest, bounds);

                using var fill = new LinearGradientBrush(rightCard, Color.FromArgb(236, 72, 153), Color.FromArgb(245, 158, 11), 45f);
                using var pen = new Pen(dark ? Color.White : Color.FromArgb(30, 41, 59), MathF.Max(1.2f, p.StrokeWidth * 0.8f))
                {
                    LineJoin = LineJoin.Round,
                };
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }
        }

        return $"{p.FontFamilyName} · Stroke={p.StrokeWidth:F1}px · AddString + Warp";
    }
}
