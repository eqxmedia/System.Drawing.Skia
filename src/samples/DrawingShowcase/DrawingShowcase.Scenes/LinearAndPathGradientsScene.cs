using System.Drawing;
using System.Drawing.Drawing2D;
using DrawingShowcase.Abstractions;

namespace DrawingShowcase.Scenes;

internal sealed class LinearAndPathGradientsScene : IShowcaseScene
{
    public SceneDescriptor Descriptor { get; } = new(
        Id: "brushes-gradients",
        Title: "Linear & Path Gradient Brushes",
        Subtitle: "Multi-stop ColorBlend, custom angles, Blend curves & PathGradientBrush glow",
        Category: SceneCategory.Brushes,
        Description: "Tests LinearGradientBrush with arbitrary angles, multi-stop ColorBlend arrays, gamma/wrap modes, and PathGradientBrush radial & polygonal interpolation.",
        Highlights: ["Multi-stop ColorBlend spectrum", "Dynamic LinearGradientBrush angle", "Radial PathGradientBrush glow", "Polygon PathGradientBrush SurroundColors"],
        Parameters:
        [
            new("AntiAlias", "Anti-Aliasing", ParameterControlKind.Toggle),
            new("RotationAngle", "Gradient Angle", ParameterControlKind.Slider, 0, 360, 5, Suffix: "°"),
            new("ScaleFactor", "Focus Scale", ParameterControlKind.Slider, 0.1, 1.0, 0.05),
        ],
        SourceCode: """
            using var lgb = new LinearGradientBrush(rect, Color.Blue, Color.Magenta, p.RotationAngle);
            lgb.InterpolationColors = new ColorBlend
            {
                Colors = [Color.Indigo, Color.DeepSkyBlue, Color.MediumSpringGreen, Color.Gold, Color.Crimson],
                Positions = [0f, 0.25f, 0.5f, 0.75f, 1f],
            };
            g.FillRectangle(lgb, rect);
            """);

    public string? Render(Graphics g, int width, int height, SceneParameters p)
    {
        bool dark = p.DarkTheme;
        SceneHelpers.DrawSubtleGrid(g, width, height, dark);
        int pad = 14;
        float cw = (width - pad * 3) / 2f;
        float ch = (height - pad * 3) / 2f;

        // 1. Two-color rotated LinearGradientBrush
        var c1 = new RectangleF(pad, pad, cw, ch);
        SceneHelpers.DrawCard(g, c1, $"LinearGradient ({p.RotationAngle:F0}°)", Color.FromArgb(255, 99, 102, 241), dark);
        var r1 = new RectangleF(c1.X + 16, c1.Y + 34, cw - 32, ch - 48);
        using (var lgb = new LinearGradientBrush(r1, Color.FromArgb(255, 37, 99, 235), Color.FromArgb(255, 236, 72, 153), p.RotationAngle))
        {
            g.FillRectangle(lgb, r1);
        }

        // 2. Multi-stop ColorBlend spectrum
        var c2 = new RectangleF(pad * 2 + cw, pad, cw, ch);
        SceneHelpers.DrawCard(g, c2, "Multi-Stop ColorBlend", Color.FromArgb(255, 16, 185, 129), dark);
        var r2 = new RectangleF(c2.X + 16, c2.Y + 34, cw - 32, ch - 48);
        using (var spectrum = new LinearGradientBrush(r2, Color.Indigo, Color.Crimson, p.RotationAngle))
        {
            spectrum.InterpolationColors = new ColorBlend
            {
                Colors = [Color.FromArgb(255, 49, 46, 129), Color.FromArgb(255, 14, 165, 233), Color.FromArgb(255, 16, 185, 129), Color.FromArgb(255, 250, 204, 21), Color.FromArgb(255, 225, 29, 72)],
                Positions = [0f, 0.25f, 0.5f, 0.75f, 1f],
            };
            g.FillRectangle(spectrum, r2);
        }

        // 3. Radial PathGradientBrush on Ellipse
        var c3 = new RectangleF(pad, pad * 2 + ch, cw, ch);
        SceneHelpers.DrawCard(g, c3, "PathGradientBrush (Radial)", Color.FromArgb(255, 245, 158, 11), dark);
        float rad = MathF.Min(cw - 40, ch - 54) * 0.5f;
        var ell = new RectangleF(c3.X + cw * 0.5f - rad, c3.Y + ch * 0.56f - rad, rad * 2, rad * 2);
        using (var gp = new GraphicsPath())
        {
            gp.AddEllipse(ell);
            using var pgb = new PathGradientBrush(gp)
            {
                CenterColor = Color.FromArgb(255, 254, 240, 138),
                SurroundColors = [Color.FromArgb(255, 180, 20, 60)],
                FocusScales = new PointF(Math.Clamp(p.ScaleFactor * 0.5f, 0f, 0.9f), Math.Clamp(p.ScaleFactor * 0.5f, 0f, 0.9f)),
            };
            g.FillEllipse(pgb, ell);
        }

        // 4. Polygonal PathGradientBrush
        var c4 = new RectangleF(pad * 2 + cw, pad * 2 + ch, cw, ch);
        SceneHelpers.DrawCard(g, c4, "PathGradientBrush (Hexagon)", Color.FromArgb(255, 236, 72, 153), dark);
        float hx = c4.X + cw * 0.5f, hy = c4.Y + ch * 0.56f;
        float hr = MathF.Min(cw - 40, ch - 54) * 0.5f;
        var hexPts = new PointF[6];
        for (int i = 0; i < 6; i++)
        {
            float a = (p.RotationAngle + i * 60f) * MathF.PI / 180f;
            hexPts[i] = new PointF(hx + MathF.Cos(a) * hr, hy + MathF.Sin(a) * hr);
        }
        using (var pgb = new PathGradientBrush(hexPts)
        {
            CenterColor = Color.White,
            SurroundColors = [Color.RoyalBlue, Color.DeepSkyBlue, Color.MediumSpringGreen, Color.Gold, Color.OrangeRed, Color.MediumOrchid],
        })
        {
            g.FillPolygon(pgb, hexPts);
        }

        return $"Angle={p.RotationAngle:F0}°";
    }
}
