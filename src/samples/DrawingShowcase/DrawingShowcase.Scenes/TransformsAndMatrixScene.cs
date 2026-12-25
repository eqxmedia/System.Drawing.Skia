using System.Drawing;
using System.Drawing.Drawing2D;
using DrawingShowcase.Abstractions;

namespace DrawingShowcase.Scenes;

internal sealed class TransformsAndMatrixScene : IShowcaseScene
{
    public SceneDescriptor Descriptor { get; } = new(
        Id: "transforms-matrix",
        Title: "Affine Transforms & Matrix",
        Subtitle: "Translate, Rotate, Scale, Shear & nested coordinate stacks",
        Category: SceneCategory.Transforms,
        Description: "Tests Graphics transform stack (TranslateTransform, RotateTransform, ScaleTransform, Matrix.Shear, MultiplyTransform, ResetTransform) with live geometric symmetry.",
        Highlights: ["Geometric rose via RotateTransform", "Matrix.Shear & ScaleTransform", "MatrixOrder.Prepend vs Append", "Save / Restore transform stack"],
        Parameters:
        [
            new("AntiAlias", "Anti-Aliasing", ParameterControlKind.Toggle),
            new("RotationAngle", "Rotation Offset", ParameterControlKind.Slider, 0, 360, 5, Suffix: "°"),
            new("ScaleFactor", "Scale Factor", ParameterControlKind.Slider, 0.5, 1.5, 0.05, Suffix: "×"),
        ],
        SourceCode: """
            var state = g.Save();
            g.TranslateTransform(cx, cy);
            g.ScaleTransform(p.ScaleFactor, p.ScaleFactor);
            for (int i = 0; i < 18; i++)
            {
                g.RotateTransform(20f);
                g.DrawEllipse(pen, -16, -85, 32, 85);
            }
            g.Restore(state);
            """);

    public string? Render(Graphics g, int width, int height, SceneParameters p)
    {
        bool dark = p.DarkTheme;
        SceneHelpers.DrawSubtleGrid(g, width, height, dark);
        int pad = 14;
        float cw = (width - pad * 3) / 2f;
        float ch = height - pad * 2;

        // Left: Rotating geometric rose
        var leftCard = new RectangleF(pad, pad, cw, ch);
        SceneHelpers.DrawCard(g, leftCard, $"Rotational Symmetry ({p.RotationAngle:F0}°, {p.ScaleFactor:F2}×)", Color.FromArgb(255, 99, 102, 241), dark);

        var st = g.Save();
        g.SetClip(new RectangleF(leftCard.X + 4, leftCard.Y + 28, leftCard.Width - 8, leftCard.Height - 32));
        float cx = leftCard.X + cw * 0.5f;
        float cy = leftCard.Y + ch * 0.54f;
        g.TranslateTransform(cx, cy);
        g.RotateTransform(p.RotationAngle);
        g.ScaleTransform(p.ScaleFactor, p.ScaleFactor);

        float petalH = MathF.Min(cw, ch) * 0.34f;
        Color[] colors =
        [
            Color.FromArgb(180, 79, 70, 229),
            Color.FromArgb(180, 14, 165, 233),
            Color.FromArgb(180, 16, 185, 129),
            Color.FromArgb(180, 245, 158, 11),
            Color.FromArgb(180, 236, 72, 153),
        ];

        for (int i = 0; i < 18; i++)
        {
            using var pen = new Pen(colors[i % colors.Length], 1.8f);
            using var fill = new SolidBrush(Color.FromArgb(30, colors[i % colors.Length]));
            g.FillEllipse(fill, -16, -petalH, 32, petalH);
            g.DrawEllipse(pen, -16, -petalH, 32, petalH);
            g.RotateTransform(20f);
        }
        g.Restore(st);

        // Right: Matrix.Shear & Coordinate Grid Demo
        var rightCard = new RectangleF(pad * 2 + cw, pad, cw, ch);
        SceneHelpers.DrawCard(g, rightCard, "Matrix.Shear & TransformPoints", Color.FromArgb(255, 16, 185, 129), dark);

        float rcx = rightCard.X + cw * 0.5f;
        float rcy = rightCard.Y + ch * 0.54f;
        float shearX = (p.RotationAngle - 180f) / 360f * 0.8f;

        using (var axisPen = new Pen(Color.FromArgb(120, 148, 163, 184), 1f) { DashStyle = DashStyle.Dash })
        {
            g.DrawLine(axisPen, rightCard.X + 16, rcy, rightCard.Right - 16, rcy);
            g.DrawLine(axisPen, rcx, rightCard.Y + 34, rcx, rightCard.Bottom - 16);
        }

        // Original reference square
        var baseRect = new RectangleF(-44, -44, 88, 88);
        using (var origPen = new Pen(Color.FromArgb(130, 100, 116, 139), 1.5f) { DashStyle = DashStyle.Dot })
        {
            var st0 = g.Save();
            g.TranslateTransform(rcx, rcy);
            g.DrawRectangle(origPen, baseRect.X, baseRect.Y, baseRect.Width, baseRect.Height);
            g.Restore(st0);
        }

        // Sheared & scaled box via Matrix
        using (var matrix = new Matrix())
        {
            matrix.Translate(rcx, rcy);
            matrix.Scale(p.ScaleFactor, p.ScaleFactor);
            matrix.Shear(shearX, 0.15f);
            var st1 = g.Save();
            g.MultiplyTransform(matrix);
            using var fill = new LinearGradientBrush(baseRect, Color.FromArgb(180, 16, 185, 129), Color.FromArgb(180, 14, 165, 233), 45f);
            using var pen = new Pen(dark ? Color.FromArgb(255, 110, 231, 183) : Color.FromArgb(255, 6, 95, 70), 2f);
            g.FillRectangle(fill, baseRect);
            g.DrawRectangle(pen, baseRect.X, baseRect.Y, baseRect.Width, baseRect.Height);
            using var f = new Font("Arial", 10f, FontStyle.Bold);
            using var wb = new SolidBrush(Color.White);
            using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("MATRIX", f, wb, baseRect, fmt);
            g.Restore(st1);
        }

        return $"Rotate={p.RotationAngle:F0}°, Scale={p.ScaleFactor:F2}×, ShearX={shearX:F2}";
    }
}
