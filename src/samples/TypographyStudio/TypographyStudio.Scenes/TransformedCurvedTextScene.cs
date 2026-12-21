using System.Drawing;
using System.Drawing.Drawing2D;
using TypographyStudio.Core;

namespace TypographyStudio.Scenes;

public sealed class TransformedCurvedTextScene : ITypographyScene
{
    public TypographySceneDescriptor Descriptor { get; } = new(
        Id: "transformed-curved-text",
        Title: "Transformed, Rotated & Curved Arc Text",
        Category: TypographyCategory.VectorEffects,
        Summary: "Demonstrates affine text transforms: tangential glyph placement along a circular emblem arc, diagonal watermark tiling, and Matrix.Shear kinetic banners.",
        Highlights:
        [
            "Per-glyph tangential circular seal layout",
            "Matrix.Shear kinetic italic display banner",
            "Radial telemetry dial angle labels",
            "Diagonal rotated security watermark grid",
        ],
        SampleCode: """
            for (int i = 0; i < label.Length; i++)
            {
                g.TranslateTransform(cx, cy);
                g.RotateTransform(angleDeg);
                g.DrawString(label[i].ToString(), font, brush, -charW * 0.5f, -radius, sfTypo);
                g.ResetTransform();
            }
            """,
        Parameters:
        [
            new("Angle", "Seal Rotation Offset", ParameterKind.Slider, Min: -90, Max: 90, Step: 5, Unit: "°"),
            new("ThemeIndex", "Surface Theme", ParameterKind.Choice, Choices: ["Editorial Light", "Midnight Slate"]),
        ]);

    public string Render(Graphics g, int width, int height, TypographyParameters p)
    {
        bool dark = p.ThemeIndex == 1;
        TypographySceneHelpers.DrawStudioBackdrop(g, width, height, p.ThemeIndex);

        float halfW = (width - 40f) * 0.5f;
        var leftCard = TypographySceneHelpers.DrawSpecimenCard(
            g, 14, 14, halfW, height - 28,
            $"Circular Seal & Tangential Arc Typography ({p.Angle:+0;-0;0}°)",
            Color.FromArgb(99, 102, 241), dark);

        var rightTopH = (height - 40f) * 0.48f;
        var rightTop = TypographySceneHelpers.DrawSpecimenCard(
            g, 26 + halfW, 14, halfW, rightTopH,
            "Matrix.Shear Kinetic Typography",
            Color.FromArgb(16, 185, 129), dark);

        var rightBot = TypographySceneHelpers.DrawSpecimenCard(
            g, 26 + halfW, 26 + rightTopH, halfW, height - 40f - rightTopH,
            "Diagonal Rotated Watermark Matrix",
            Color.FromArgb(245, 158, 11), dark);

        DrawCircularSeal(g, leftCard, p.Angle, dark);
        DrawShearedBanner(g, rightTop, dark);
        DrawWatermarkField(g, rightBot, p.Angle, dark);

        return $"SealOffset={p.Angle:F0}° · Tangential Arc + Matrix.Shear + Watermark";
    }

    private static void DrawCircularSeal(Graphics g, RectangleF area, float angleOffset, bool dark)
    {
        float cx = area.X + area.Width * 0.5f;
        float cy = area.Y + area.Height * 0.5f;
        float outerR = MathF.Min(area.Width, area.Height) * 0.43f;
        float innerR = outerR * 0.66f;

        using var ringPen = new Pen(Color.FromArgb(99, 102, 241), 2.2f);
        using var innerPen = new Pen(Color.FromArgb(150, 14, 165, 233), 1.4f) { DashStyle = DashStyle.Dash };
        using var centerFill = new SolidBrush(dark ? Color.FromArgb(40, 99, 102, 241) : Color.FromArgb(238, 242, 255));
        using var ink = new SolidBrush(dark ? Color.FromArgb(241, 245, 249) : Color.FromArgb(15, 23, 42));
        using var accent = new SolidBrush(Color.FromArgb(dark ? 129 : 79, dark ? 140 : 70, dark ? 248 : 229));

        g.FillEllipse(centerFill, cx - innerR, cy - innerR, innerR * 2f, innerR * 2f);
        g.DrawEllipse(ringPen, cx - outerR, cy - outerR, outerR * 2f, outerR * 2f);
        g.DrawEllipse(innerPen, cx - innerR, cy - innerR, innerR * 2f, innerR * 2f);

        // Top & bottom curved arc labels
        using var arcFont = new Font("Arial", Math.Clamp(outerR * 0.125f, 9f, 14f), FontStyle.Bold);
        DrawTextOnArc(g, "SYSTEM.DRAWING.SKIA  ·  CROSS-PLATFORM  ·  ", arcFont, ink, cx, cy, (outerR + innerR) * 0.5f, -90f + angleOffset);

        // Center badge text
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var bigFont = new Font("Georgia", Math.Clamp(innerR * 0.28f, 14f, 24f), FontStyle.Bold);
        using var subFont = new Font("Arial", Math.Clamp(innerR * 0.13f, 8f, 11f), FontStyle.Bold);
        g.DrawString("GDI+", bigFont, accent, new RectangleF(cx - innerR, cy - innerR * 0.45f, innerR * 2f, innerR * 0.55f), sf);
        g.DrawString("PARITY SEAL", subFont, ink, new RectangleF(cx - innerR, cy + innerR * 0.08f, innerR * 2f, innerR * 0.35f), sf);
    }

    private static void DrawTextOnArc(Graphics g, string text, Font font, Brush brush, float cx, float cy, float radius, float startAngleDeg)
    {
        using var sfTypo = new StringFormat(StringFormat.GenericTypographic)
        {
            FormatFlags = StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoClip,
        };

        float[] widths = new float[text.Length];
        float totalW = 0f;
        for (int i = 0; i < text.Length; i++)
        {
            widths[i] = MathF.Max(3f, g.MeasureString(text.AsSpan(i, 1), font, SizeF.Empty, sfTypo).Width);
            totalW += widths[i];
        }

        float totalAngle = 360f;
        float curAngle = startAngleDeg;
        float charHeight = font.GetHeight();

        for (int i = 0; i < text.Length; i++)
        {
            float halfStep = (widths[i] / totalW) * totalAngle * 0.5f;
            curAngle += halfStep;

            var state = g.Save();
            g.TranslateTransform(cx, cy);
            g.RotateTransform(curAngle + 90f);
            g.DrawString(text.AsSpan(i, 1), font, brush, -widths[i] * 0.5f, -radius - charHeight * 0.5f, sfTypo);
            g.Restore(state);

            curAngle += halfStep;
        }
    }

    private static void DrawShearedBanner(Graphics g, RectangleF area, bool dark)
    {
        var saved = g.Save();
        g.SetClip(area);

        float cx = area.X + area.Width * 0.5f;
        float cy = area.Y + area.Height * 0.5f;

        using var m = new Matrix();
        m.Translate(cx, cy);
        m.Shear(-0.28f, -0.06f);
        g.MultiplyTransform(m);

        var pill = new RectangleF(-area.Width * 0.38f, -34f, area.Width * 0.76f, 68f);
        using var grad = new LinearGradientBrush(pill, Color.FromArgb(16, 185, 129), Color.FromArgb(14, 165, 233), 15f);
        using var border = new Pen(dark ? Color.White : Color.FromArgb(15, 23, 42), 1.8f);
        g.FillRectangle(grad, pill);
        g.DrawRectangle(border, pill.X, pill.Y, pill.Width, pill.Height);

        using var font = new Font("Arial", 20f, FontStyle.Bold);
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString("KINETIC SHEAR", font, Brushes.White, pill, sf);

        g.Restore(saved);
    }

    private static void DrawWatermarkField(Graphics g, RectangleF area, float angleOffset, bool dark)
    {
        var saved = g.Save();
        g.SetClip(area);

        float cx = area.X + area.Width * 0.5f;
        float cy = area.Y + area.Height * 0.5f;
        g.TranslateTransform(cx, cy);
        g.RotateTransform(-24f + angleOffset * 0.25f);

        using var wmFont = new Font("Arial", 10.5f, FontStyle.Bold);
        using var wmBrush = new SolidBrush(dark ? Color.FromArgb(65, 251, 191, 36) : Color.FromArgb(80, 217, 119, 6));

        for (int row = -3; row <= 3; row++)
        {
            for (int col = -2; col <= 2; col++)
            {
                g.DrawString("CONFIDENTIAL · SKIA SHIM", wmFont, wmBrush, col * 195f - 80f, row * 34f);
            }
        }

        g.Restore(saved);
    }
}
