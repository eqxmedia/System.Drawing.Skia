using System.Drawing;
using System.Drawing.Drawing2D;
using DrawingShowcase.Abstractions;

namespace DrawingShowcase.Scenes;

internal sealed class RegionsAndClippingScene : IShowcaseScene
{
    public SceneDescriptor Descriptor { get; } = new(
        Id: "regions-clipping",
        Title: "Region Boolean Ops & Clipping",
        Subtitle: "Union, Intersect, Xor, Exclude, Complement + Graphics.SetClip & Save/Restore",
        Category: SceneCategory.PathsAndRegions,
        Description: "Visualizes all 5 System.Drawing.Region boolean operations on overlapping shapes plus hierarchical Graphics.SetClip and Save/Restore clipping stacks.",
        Highlights: ["Region.Union / Intersect / Xor", "Region.Exclude & Complement", "FillRegion rendering", "Graphics.SetClip(GraphicsPath) + Save/Restore"],
        Parameters:
        [
            new("AntiAlias", "Anti-Aliasing", ParameterControlKind.Toggle),
            new("PaletteIndex", "Highlight Color", ParameterControlKind.Choice, Choices: ["Indigo", "Emerald", "Amber", "Rose"]),
        ],
        SourceCode: """
            using var region = new Region(rectA);
            region.Xor(rectB); // or Union / Intersect / Exclude / Complement
            g.FillRegion(accentBrush, region);

            var state = g.Save();
            g.SetClip(circlePath);
            g.FillRectangle(stripeBrush, bounds);
            g.Restore(state);
            """);

    public string? Render(Graphics g, int width, int height, SceneParameters p)
    {
        bool dark = p.DarkTheme;
        SceneHelpers.DrawSubtleGrid(g, width, height, dark);
        Color accent = SceneHelpers.GetAccent(p.PaletteIndex, dark);
        int pad = 12;
        int cols = 3, rows = 2;
        float cw = (width - pad * (cols + 1)) / (float)cols;
        float ch = (height - pad * (rows + 1)) / (float)rows;

        string[] opNames = ["Region.Union", "Region.Intersect", "Region.Xor", "Region.Exclude", "Region.Complement", "SetClip(GraphicsPath)"];
        using var fillBrush = new SolidBrush(Color.FromArgb(220, accent));
        using var outlinePen = new Pen(dark ? Color.FromArgb(180, 148, 163, 184) : Color.FromArgb(160, 71, 85, 105), 1.2f) { DashStyle = DashStyle.Dash };

        for (int i = 0; i < 6; i++)
        {
            int col = i % cols;
            int row = i / cols;
            var card = new RectangleF(pad + col * (cw + pad), pad + row * (ch + pad), cw, ch);
            SceneHelpers.DrawCard(g, card, opNames[i], accent, dark);

            int sx = (int)(card.X + cw * 0.16f);
            int sy = (int)(card.Y + 38);
            int size = (int)MathF.Min(cw * 0.48f, ch * 0.52f);
            int off = (int)(size * 0.42f);
            var rectA = new Rectangle(sx, sy, size, size);
            var rectB = new Rectangle(sx + off, sy + (int)(off * 0.65f), size, size);

            if (i < 5)
            {
                using var region = new Region(rectA);
                switch (i)
                {
                    case 0: region.Union(rectB); break;
                    case 1: region.Intersect(rectB); break;
                    case 2: region.Xor(rectB); break;
                    case 3: region.Exclude(rectB); break;
                    case 4: region.Complement(rectB); break;
                }

                g.FillRegion(fillBrush, region);
                g.DrawRectangle(outlinePen, rectA);
                g.DrawRectangle(outlinePen, rectB);
            }
            else
            {
                // SetClip(GraphicsPath) + Save/Restore
                var state = g.Save();
                using (var clipPath = new GraphicsPath())
                {
                    float cx = card.X + cw * 0.5f;
                    float cy = card.Y + ch * 0.58f;
                    float r = MathF.Min(cw, ch) * 0.32f;
                    clipPath.AddEllipse(cx - r, cy - r, r * 2, r * 2);
                    g.SetClip(clipPath);

                    using var hb = new HatchBrush(HatchStyle.DiagonalCross, accent, SceneHelpers.SurfaceElevated(dark));
                    g.FillRectangle(hb, card.X + 8, card.Y + 28, cw - 16, ch - 36);
                }
                g.Restore(state);

                using var ringPen = new Pen(accent, 2f);
                float rcx = card.X + cw * 0.5f, rcy = card.Y + ch * 0.58f, rr = MathF.Min(cw, ch) * 0.32f;
                g.DrawEllipse(ringPen, rcx - rr, rcy - rr, rr * 2, rr * 2);
            }
        }

        return "5 Region ops + Path clipping";
    }
}
