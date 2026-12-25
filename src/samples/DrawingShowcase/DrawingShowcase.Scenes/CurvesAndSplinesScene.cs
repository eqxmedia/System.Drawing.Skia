using System.Drawing;
using System.Drawing.Drawing2D;
using DrawingShowcase.Abstractions;

namespace DrawingShowcase.Scenes;

internal sealed class CurvesAndSplinesScene : IShowcaseScene
{
    public SceneDescriptor Descriptor { get; } = new(
        Id: "curves-splines",
        Title: "Cardinal Splines & Bézier Curves",
        Subtitle: "GDI+ DrawCurve, DrawClosedCurve, FillClosedCurve & DrawBezier with live tension",
        Category: SceneCategory.Primitives,
        Description: "Validates exact GDI+ cardinal spline tangent computation (s = tension / 3) for open curves, closed curves, filled curves, and cubic Béziers across varying tensions.",
        Highlights: ["Exact GDI+ cardinal spline math", "Interactive Tension slider (0.0 → 2.0)", "FillClosedCurve Alternate vs Winding", "Cubic Bézier control hull overlay"],
        Parameters:
        [
            new("AntiAlias", "Anti-Aliasing", ParameterControlKind.Toggle),
            new("Tension", "Spline Tension", ParameterControlKind.Slider, 0.0, 2.0, 0.05),
            new("PenWidth", "Stroke Width", ParameterControlKind.Slider, 1.0, 6.0, 0.5, Suffix: "px"),
            new("FillModeWinding", "Winding FillMode", ParameterControlKind.Toggle),
        ],
        SourceCode: """
            // Exact GDI+ cardinal spline conversion (tangent scale = tension / 3)
            g.DrawCurve(curvePen, openPoints, p.Tension);
            g.DrawClosedCurve(closedPen, squarePoints, p.Tension, fillMode);
            g.FillClosedCurve(fillBrush, starPoints, fillMode, p.Tension);
            g.DrawBezier(bezierPen, p0, c1, c2, p3);
            """);

    public string? Render(Graphics g, int width, int height, SceneParameters p)
    {
        bool dark = p.DarkTheme;
        SceneHelpers.DrawSubtleGrid(g, width, height, dark);
        int pad = 14;
        float cw = (width - pad * 3) / 2f;
        float ch = (height - pad * 3) / 2f;
        FillMode fm = p.FillModeWinding ? FillMode.Winding : FillMode.Alternate;

        using var hullPen = new Pen(Color.FromArgb(130, 148, 163, 184), 1f) { DashStyle = DashStyle.Dash };
        using var ptBrush = new SolidBrush(SceneHelpers.TextPrimary(dark));
        Color indigoCurve = dark ? Color.FromArgb(255, 129, 140, 248) : Color.FromArgb(255, 79, 70, 229);

        // 1. DrawClosedCurve
        var c1 = new RectangleF(pad, pad, cw, ch);
        SceneHelpers.DrawCard(g, c1, $"DrawClosedCurve (t={p.Tension:F2})", indigoCurve, dark);
        var sq = new RectangleF(c1.X + cw * 0.24f, c1.Y + 46, cw * 0.52f, ch - 76);
        PointF[] sqPts = [new(sq.Left, sq.Top), new(sq.Right, sq.Top), new(sq.Right, sq.Bottom), new(sq.Left, sq.Bottom)];
        g.DrawPolygon(hullPen, sqPts);
        using (var pen = new Pen(indigoCurve, p.PenWidth))
        {
            g.DrawClosedCurve(pen, sqPts, p.Tension, fm);
        }

        DrawControlDots(g, ptBrush, sqPts);

        // 2. DrawCurve (open)
        var c2 = new RectangleF(pad * 2 + cw, pad, cw, ch);
        SceneHelpers.DrawCard(g, c2, $"DrawCurve Open (t={p.Tension:F2})", Color.FromArgb(255, 16, 185, 129), dark);
        PointF[] wavePts =
        [
            new(c2.X + 24, c2.Bottom - 36),
            new(c2.X + cw * 0.28f, c2.Y + 48),
            new(c2.X + cw * 0.52f, c2.Bottom - 32),
            new(c2.X + cw * 0.76f, c2.Y + 46),
            new(c2.Right - 24, c2.Y + ch * 0.55f),
        ];
        g.DrawLines(hullPen, wavePts);
        using (var pen = new Pen(Color.FromArgb(255, 52, 211, 153), p.PenWidth))
        {
            g.DrawCurve(pen, wavePts, p.Tension);
        }

        DrawControlDots(g, ptBrush, wavePts);

        // 3. FillClosedCurve (self-intersecting star)
        var c3 = new RectangleF(pad, pad * 2 + ch, cw, ch);
        SceneHelpers.DrawCard(g, c3, $"FillClosedCurve ({fm})", Color.FromArgb(255, 244, 63, 94), dark);
        float cx = c3.X + cw * 0.5f, cy = c3.Y + ch * 0.56f;
        float sr = MathF.Min(cw, ch) * 0.30f;
        var starPts = new PointF[5];
        for (int i = 0; i < 5; i++)
        {
            float a = (-90f + i * 144f) * MathF.PI / 180f;
            starPts[i] = new PointF(cx + MathF.Cos(a) * sr, cy + MathF.Sin(a) * sr);
        }

        using (var brush = new SolidBrush(Color.FromArgb(215, 244, 63, 94)))
        {
            g.FillClosedCurve(brush, starPts, fm, p.Tension);
        }

        using (var pen = new Pen(dark ? Color.FromArgb(255, 253, 164, 175) : Color.FromArgb(255, 159, 18, 57), 1.5f))
        {
            g.DrawClosedCurve(pen, starPts, p.Tension, fm);
        }

        // 4. Cubic Bezier
        var c4 = new RectangleF(pad * 2 + cw, pad * 2 + ch, cw, ch);
        SceneHelpers.DrawCard(g, c4, "DrawBezier + Control Hull", Color.FromArgb(255, 245, 158, 11), dark);
        PointF b0 = new(c4.X + 26, c4.Bottom - 28);
        PointF b1 = new(c4.X + 26 + p.Tension * 45f, c4.Y + 42);
        PointF b2 = new(c4.Right - 26 - p.Tension * 45f, c4.Bottom - 28);
        PointF b3 = new(c4.Right - 26, c4.Y + 42);
        g.DrawLine(hullPen, b0, b1);
        g.DrawLine(hullPen, b2, b3);
        using (var pen = new Pen(Color.FromArgb(255, 245, 158, 11), p.PenWidth))
            g.DrawBezier(pen, b0, b1, b2, b3);
        DrawControlDots(g, ptBrush, [b0, b1, b2, b3]);

        return $"Tension={p.Tension:F2}, FillMode={fm}";
    }

    private static void DrawControlDots(Graphics g, Brush brush, PointF[] pts)
    {
        foreach (var pt in pts)
        {
            g.FillEllipse(brush, pt.X - 3f, pt.Y - 3f, 6f, 6f);
        }
    }
}
