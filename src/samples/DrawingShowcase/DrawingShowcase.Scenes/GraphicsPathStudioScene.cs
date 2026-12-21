using System.Drawing;
using System.Drawing.Drawing2D;
using DrawingShowcase.Abstractions;

namespace DrawingShowcase.Scenes;

internal sealed class GraphicsPathStudioScene : IShowcaseScene
{
    public SceneDescriptor Descriptor { get; } = new(
        Id: "paths-studio",
        Title: "GraphicsPath, Warp & Flatten",
        Subtitle: "FillMode.Alternate vs Winding, path flattening, perspective warp & iterator",
        Category: SceneCategory.PathsAndRegions,
        Description: "Exercises GraphicsPath construction, FillMode rules on self-intersecting stars, Flatten() polygon approximation, Bilinear/Perspective Warp(), and GraphicsPathIterator.",
        Highlights: ["Alternate vs Winding pentagram", "GraphicsPath.Flatten() tolerance", "Perspective & Bilinear Warp()", "GetBounds() & GraphicsPathIterator"],
        Parameters:
        [
            new("AntiAlias", "Anti-Aliasing", ParameterControlKind.Toggle),
            new("FillModeWinding", "Winding FillMode", ParameterControlKind.Toggle),
            new("EffectIntensity", "Warp Perspective", ParameterControlKind.Slider, 0, 100, 5, Suffix: "%"),
        ],
        SourceCode: """
            using var path = new GraphicsPath(fillMode);
            path.AddPolygon(starPoints);
            g.FillPath(brush, path);

            // Perspective warp into a trapezoid
            path.Warp(destQuad, srcBounds, null, WarpMode.Perspective);
            g.DrawPath(pen, path);
            """);

    public string? Render(Graphics g, int width, int height, SceneParameters p)
    {
        SceneHelpers.DrawSubtleGrid(g, width, height);
        int pad = 14;
        float cw = (width - pad * 3) / 2f;
        float ch = (height - pad * 3) / 2f;
        FillMode fm = p.FillModeWinding ? FillMode.Winding : FillMode.Alternate;

        // 1. Alternate vs Winding star
        var c1 = new RectangleF(pad, pad, cw, ch);
        SceneHelpers.DrawCard(g, c1, $"Pentagram ({fm})", Color.FromArgb(255, 79, 70, 229));
        using (var starPath = CreateStarPath(c1.X + cw * 0.5f, c1.Y + ch * 0.56f, MathF.Min(cw, ch) * 0.34f, fm))
        {
            using var b = new SolidBrush(Color.FromArgb(210, 79, 70, 229));
            using var pen = new Pen(Color.FromArgb(255, 49, 46, 129), 2f);
            g.FillPath(b, starPath);
            g.DrawPath(pen, starPath);
            var bounds = starPath.GetBounds();
            using var bp = new Pen(Color.FromArgb(140, 239, 68, 68), 1f) { DashStyle = DashStyle.Dot };
            g.DrawRectangle(bp, bounds.X, bounds.Y, bounds.Width, bounds.Height);
        }

        // 2. Multi-figure GraphicsPath + Iterator
        var c2 = new RectangleF(pad * 2 + cw, pad, cw, ch);
        SceneHelpers.DrawCard(g, c2, "Compound Path + Iterator", Color.FromArgb(255, 16, 185, 129));
        int subpaths;
        using (var compound = new GraphicsPath(fm))
        {
            float cx = c2.X + cw * 0.5f, cy = c2.Y + ch * 0.56f;
            float rOuter = MathF.Min(cw, ch) * 0.34f;
            compound.AddEllipse(cx - rOuter, cy - rOuter, rOuter * 2, rOuter * 2);
            compound.AddEllipse(cx - rOuter * 0.55f, cy - rOuter * 0.55f, rOuter * 1.1f, rOuter * 1.1f);
            compound.AddRectangle(new RectangleF(cx - rOuter * 0.9f, cy - 12, rOuter * 1.8f, 24));
            using var b = new SolidBrush(Color.FromArgb(200, 16, 185, 129));
            using var pen = new Pen(Color.FromArgb(255, 6, 95, 70), 1.5f);
            g.FillPath(b, compound);
            g.DrawPath(pen, compound);

            using var iter = new GraphicsPathIterator(compound);
            subpaths = iter.SubpathCount;
            using var f = new Font("Arial", 7.5f);
            using var tb = new SolidBrush(Color.FromArgb(255, 71, 85, 105));
            g.DrawString($"Subpaths: {subpaths}, Points: {compound.PointCount}", f, tb, c2.X + 10, c2.Bottom - 18);
        }

        // 3. Flatten() comparison
        var c3 = new RectangleF(pad, pad * 2 + ch, cw, ch);
        SceneHelpers.DrawCard(g, c3, "GraphicsPath.Flatten()", Color.FromArgb(255, 245, 158, 11));
        using (var flatPath = new GraphicsPath())
        {
            float cx = c3.X + cw * 0.5f, cy = c3.Y + ch * 0.56f;
            float rx = cw * 0.36f, ry = ch * 0.28f;
            flatPath.AddEllipse(cx - rx, cy - ry, rx * 2, ry * 2);
            float flatness = 0.5f + (p.EffectIntensity / 100f) * 8f;
            flatPath.Flatten(null, flatness);
            using var pen = new Pen(Color.FromArgb(255, 217, 119, 6), 2f);
            g.DrawPath(pen, flatPath);
            using var dot = new SolidBrush(Color.FromArgb(255, 15, 23, 42));
            foreach (var pt in flatPath.PathPoints)
                g.FillRectangle(dot, pt.X - 2, pt.Y - 2, 4, 4);
            using var f = new Font("Arial", 7.5f);
            using var tb = new SolidBrush(Color.FromArgb(255, 71, 85, 105));
            g.DrawString($"Flatness={flatness:F1}, Vertices={flatPath.PointCount}", f, tb, c3.X + 10, c3.Bottom - 18);
        }

        // 4. Perspective Warp()
        var c4 = new RectangleF(pad * 2 + cw, pad * 2 + ch, cw, ch);
        SceneHelpers.DrawCard(g, c4, "Perspective Warp()", Color.FromArgb(255, 236, 72, 153));
        using (var gridPath = new GraphicsPath())
        {
            var src = new RectangleF(0, 0, 100, 100);
            for (int i = 0; i <= 4; i++)
            {
                gridPath.AddLine(i * 25, 0, i * 25, 100);
                gridPath.StartFigure();
                gridPath.AddLine(0, i * 25, 100, i * 25);
                gridPath.StartFigure();
            }
            gridPath.AddEllipse(20, 20, 60, 60);

            float inset = (p.EffectIntensity / 100f) * (cw * 0.24f);
            PointF[] dest =
            [
                new(c4.X + 22 + inset, c4.Y + 38),
                new(c4.Right - 22 - inset, c4.Y + 38),
                new(c4.X + 18, c4.Bottom - 20),
                new(c4.Right - 18, c4.Bottom - 20),
            ];
            gridPath.Warp(dest, src, null, WarpMode.Perspective);
            using var pen = new Pen(Color.FromArgb(255, 219, 39, 119), 1.8f);
            g.DrawPath(pen, gridPath);
        }

        return $"FillMode={fm}, Subpaths={subpaths}";
    }

    private static GraphicsPath CreateStarPath(float cx, float cy, float r, FillMode fillMode)
    {
        var pts = new PointF[5];
        for (int i = 0; i < 5; i++)
        {
            float a = (-90f + i * 144f) * MathF.PI / 180f;
            pts[i] = new PointF(cx + MathF.Cos(a) * r, cy + MathF.Sin(a) * r);
        }
        var gp = new GraphicsPath(fillMode);
        gp.AddPolygon(pts);
        return gp;
    }
}
