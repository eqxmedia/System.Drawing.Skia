using System.Drawing;
using System.Drawing.Drawing2D;
using DrawingShowcase.Abstractions;

namespace DrawingShowcase.Scenes;

internal sealed class PrimitivesAndPensScene : IShowcaseScene
{
    private static readonly DashStyle[] DashStyles =
    [
        DashStyle.Solid, DashStyle.Dash, DashStyle.Dot, DashStyle.DashDot, DashStyle.DashDotDot,
    ];

    public SceneDescriptor Descriptor { get; } = new(
        Id: "primitives-pens",
        Title: "2D Primitives, Pens & Strokes",
        Subtitle: "Lines, rectangles, ellipses, arcs, pies, polygons, dash styles, caps & joins",
        Category: SceneCategory.Primitives,
        Description: "Tests core System.Drawing.Graphics drawing and filling primitives along with Pen width, DashStyle, StartCap/EndCap, LineJoin, and SmoothingMode.",
        Highlights: ["Draw/Fill Rectangle, Ellipse, Pie, Polygon", "DrawArc & DrawLines", "All Pen DashStyle patterns", "LineCap & LineJoin comparison"],
        Parameters:
        [
            new("AntiAlias", "Anti-Aliasing", ParameterControlKind.Toggle),
            new("PenWidth", "Pen Width", ParameterControlKind.Slider, 1.0, 8.0, 0.5, Suffix: "px"),
            new("DashStyleIndex", "Dash Style", ParameterControlKind.Choice, Choices: ["Solid", "Dash", "Dot", "DashDot", "DashDotDot"]),
        ],
        SourceCode: """
            using var pen = new Pen(Color.RoyalBlue, p.PenWidth) { DashStyle = dash, LineJoin = LineJoin.Round };
            g.DrawArc(pen, arcRect, 45f, 270f);
            g.FillPie(brush, pieRect, 135f, 270f);
            g.DrawPolygon(pen, starPoints);
            """);

    public string? Render(Graphics g, int width, int height, SceneParameters p)
    {
        bool dark = p.DarkTheme;
        SceneHelpers.DrawSubtleGrid(g, width, height, dark);
        DashStyle dash = DashStyles[p.DashStyleIndex % DashStyles.Length];
        Color accent = dark ? Color.FromArgb(255, 129, 140, 248) : Color.FromArgb(255, 79, 70, 229);

        int pad = 14;
        int cols = 3;
        int rows = 2;
        float cw = (width - pad * (cols + 1)) / (float)cols;
        float ch = (height - pad * (rows + 1)) / (float)rows;

        using var pen = new Pen(accent, p.PenWidth) { DashStyle = dash };
        using var fill = new SolidBrush(Color.FromArgb(255, 99, 102, 241));
        using var roseFill = new SolidBrush(Color.FromArgb(255, 244, 63, 94));
        using var emeraldFill = new SolidBrush(Color.FromArgb(255, 16, 185, 129));

        // Card 1: Rectangles & Ellipses
        var c1 = new RectangleF(pad, pad, cw, ch);
        SceneHelpers.DrawCard(g, c1, "Rectangles & Ellipses", accent, dark);
        g.FillRectangle(fill, c1.X + 16, c1.Y + 34, cw * 0.36f, ch * 0.42f);
        g.DrawRectangle(pen, c1.X + 16, c1.Y + 34, cw * 0.36f, ch * 0.42f);
        g.FillEllipse(emeraldFill, c1.X + cw * 0.48f, c1.Y + 42, cw * 0.42f, ch * 0.42f);
        g.DrawEllipse(pen, c1.X + cw * 0.48f, c1.Y + 42, cw * 0.42f, ch * 0.42f);

        // Card 2: Arcs & Pies
        var c2 = new RectangleF(pad * 2 + cw, pad, cw, ch);
        SceneHelpers.DrawCard(g, c2, "DrawArc & FillPie", Color.FromArgb(255, 244, 63, 94), dark);
        float d = MathF.Min(cw * 0.40f, ch * 0.56f);
        g.DrawArc(pen, c2.X + 14, c2.Y + 36, d, d, 45f, 270f);
        g.FillPie(roseFill, c2.X + cw * 0.50f, c2.Y + 36, d, d, 135f, 270f);
        using (var darkPen = new Pen(dark ? Color.FromArgb(255, 253, 164, 175) : Color.FromArgb(255, 159, 18, 57), 1.5f))
        {
            g.DrawPie(darkPen, c2.X + cw * 0.50f, c2.Y + 36, d, d, 135f, 270f);
        }

        // Card 3: Polygons & Lines
        var c3 = new RectangleF(pad * 3 + cw * 2, pad, cw, ch);
        SceneHelpers.DrawCard(g, c3, "DrawLines & FillPolygon", Color.FromArgb(255, 16, 185, 129), dark);
        float bx = c3.X + 18, by = c3.Y + 36, bw = cw - 36, bh = ch - 52;
        PointF[] bowtie = [new(bx, by), new(bx + bw, by + bh), new(bx + bw, by), new(bx, by + bh)];
        g.FillPolygon(emeraldFill, bowtie);
        g.DrawPolygon(pen, bowtie);

        // Card 4: All DashStyles
        var c4 = new RectangleF(pad, pad * 2 + ch, cw, ch);
        SceneHelpers.DrawCard(g, c4, "Pen DashStyles", Color.FromArgb(255, 245, 158, 11), dark);
        using (var lblFont = new Font("Arial", 7.5f))
        using (var lblBrush = new SolidBrush(SceneHelpers.TextSecondary(dark)))
        {
            Color dashLineColor = dark ? Color.FromArgb(255, 226, 232, 240) : Color.FromArgb(255, 30, 41, 59);
            for (int i = 0; i < DashStyles.Length; i++)
            {
                float y = c4.Y + 36 + i * ((ch - 48) / DashStyles.Length);
                g.DrawString(DashStyles[i].ToString(), lblFont, lblBrush, c4.X + 10, y - 5);
                using var dp = new Pen(dashLineColor, MathF.Max(1.5f, p.PenWidth * 0.75f)) { DashStyle = DashStyles[i] };
                g.DrawLine(dp, c4.X + 74, y, c4.Right - 14, y);
            }
        }

        // Card 5: LineCaps
        var c5 = new RectangleF(pad * 2 + cw, pad * 2 + ch, cw, ch);
        SceneHelpers.DrawCard(g, c5, "LineCaps (Flat/Round/Square)", Color.FromArgb(255, 14, 165, 233), dark);
        LineCap[] caps = [LineCap.Flat, LineCap.Round, LineCap.Square];
        using (var guidePen = new Pen(Color.FromArgb(140, 239, 68, 68), 1f) { DashStyle = DashStyle.Dot })
        {
            g.DrawLine(guidePen, c5.X + 28, c5.Y + 32, c5.X + 28, c5.Bottom - 12);
            g.DrawLine(guidePen, c5.Right - 28, c5.Y + 32, c5.Right - 28, c5.Bottom - 12);
        }
        for (int i = 0; i < caps.Length; i++)
        {
            float y = c5.Y + 46 + i * ((ch - 64) / 3f);
            using var cp = new Pen(Color.FromArgb(255, 56, 189, 248), MathF.Max(6f, p.PenWidth * 2f))
            {
                StartCap = caps[i],
                EndCap = caps[i],
            };
            g.DrawLine(cp, c5.X + 28, y, c5.Right - 28, y);
        }

        // Card 6: LineJoins
        var c6 = new RectangleF(pad * 3 + cw * 2, pad * 2 + ch, cw, ch);
        SceneHelpers.DrawCard(g, c6, "LineJoins (Miter/Bevel/Round)", Color.FromArgb(255, 168, 85, 247), dark);
        LineJoin[] joins = [LineJoin.Miter, LineJoin.Bevel, LineJoin.Round];
        for (int i = 0; i < joins.Length; i++)
        {
            float ox = c6.X + 18 + i * ((cw - 36) / 3f);
            float oy = c6.Bottom - 18;
            using var jp = new Pen(Color.FromArgb(255, 168, 85, 247), MathF.Max(5f, p.PenWidth * 1.8f)) { LineJoin = joins[i] };
            g.DrawLines(jp, [new PointF(ox, oy), new PointF(ox + 18, c6.Y + 44), new PointF(ox + 36, oy)]);
        }

        return $"Dash={dash}, Width={p.PenWidth:F1}px";
    }
}
