using System.Drawing;
using System.Drawing.Drawing2D;
using DrawingShowcase.Abstractions;

namespace DrawingShowcase.Scenes;

internal sealed class BlueprintCadScene : IShowcaseScene
{
    public SceneDescriptor Descriptor { get; } = new(
        Id: "enterprise-blueprint",
        Title: "CAD Mechanical Blueprint",
        Subtitle: "Technical engineering drawing with hatching, centerlines, arcs & dimension callouts",
        Category: SceneCategory.Enterprise,
        Description: "Demonstrates precision CAD/GIS vector drawing with DashStyle centerlines, HatchBrush cross-sections, concentric arcs, dimension annotations, and title-block typography.",
        Highlights: ["HatchBrush cross-section fills", "DashDot centerlines", "Precision arcs & bolt-hole circle", "Title block & dimension callouts"],
        Parameters:
        [
            new("AntiAlias", "Anti-Aliasing", ParameterControlKind.Toggle),
            new("PenWidth", "Line Weight", ParameterControlKind.Slider, 1.0, 4.0, 0.5, Suffix: "px"),
            new("RotationAngle", "Bolt Pattern Angle", ParameterControlKind.Slider, 0, 90, 5, Suffix: "°"),
        ],
        SourceCode: """
            // Cross-section fill with HatchBrush + DashDot engineering centerlines
            using var hatch = new HatchBrush(HatchStyle.ForwardDiagonal, Color.FromArgb(140, 147, 197, 253), Color.FromArgb(255, 15, 35, 72));
            g.FillPath(hatch, flangeSectionPath);
            using var centerPen = new Pen(Color.FromArgb(180, 56, 189, 248), 1f) { DashStyle = DashStyle.DashDot };
            g.DrawLine(centerPen, cx - 120, cy, cx + 120, cy);
            """);

    public string? Render(Graphics g, int width, int height, SceneParameters p)
    {
        bool dark = p.DarkTheme;
        Color sheetBg = dark ? Color.FromArgb(255, 12, 30, 66) : Color.FromArgb(255, 246, 250, 255);
        g.Clear(sheetBg);

        // Blueprint engineering grid
        Color gridRgb = dark ? Color.FromArgb(255, 147, 197, 253) : Color.FromArgb(255, 37, 99, 235);
        using (var minorGrid = new Pen(Color.FromArgb(dark ? 35 : 24, gridRgb), 1f))
        using (var majorGrid = new Pen(Color.FromArgb(dark ? 70 : 52, gridRgb), 1f))
        {
            for (int x = 0; x < width; x += 20)
            {
                g.DrawLine(x % 100 == 0 ? majorGrid : minorGrid, x, 0, x, height);
            }

            for (int y = 0; y < height; y += 20)
            {
                g.DrawLine(y % 100 == 0 ? majorGrid : minorGrid, 0, y, width, y);
            }
        }

        // Outer technical border
        using var borderPen = new Pen(dark ? Color.FromArgb(220, 191, 219, 254) : Color.FromArgb(220, 30, 64, 175), 1.5f);
        g.DrawRectangle(borderPen, 12, 12, width - 24, height - 24);
        g.DrawRectangle(borderPen, 16, 16, width - 32, height - 32);

        float cx = width * 0.36f;
        float cy = height * 0.48f;
        float outerR = MathF.Min(width, height) * 0.28f;
        float innerR = outerR * 0.42f;
        float boltR = outerR * 0.72f;

        using var mainPen = new Pen(dark ? Color.FromArgb(255, 224, 242, 254) : Color.FromArgb(255, 15, 35, 72), p.PenWidth);
        using var centerPen = new Pen(dark ? Color.FromArgb(200, 56, 189, 248) : Color.FromArgb(220, 2, 132, 199), 1f) { DashStyle = DashStyle.DashDot };
        using var dimPen = new Pen(dark ? Color.FromArgb(220, 250, 204, 21) : Color.FromArgb(230, 180, 83, 9), 1f);
        using var labelFont = new Font("Arial", 7.5f, FontStyle.Bold);
        using var dimBrush = new SolidBrush(dark ? Color.FromArgb(255, 253, 224, 71) : Color.FromArgb(255, 180, 83, 9));
        using var whiteBrush = new SolidBrush(dark ? Color.FromArgb(255, 224, 242, 254) : Color.FromArgb(255, 15, 35, 72));

        // Centerlines
        g.DrawLine(centerPen, cx - outerR - 24, cy, cx + outerR + 24, cy);
        g.DrawLine(centerPen, cx, cy - outerR - 24, cx, cy + outerR + 24);
        g.DrawEllipse(centerPen, cx - boltR, cy - boltR, boltR * 2, boltR * 2);

        // Hatched flange ring using FillMode.Alternate
        Color hatchFg = dark ? Color.FromArgb(130, 147, 197, 253) : Color.FromArgb(150, 37, 99, 235);
        Color hatchBg = dark ? Color.FromArgb(255, 16, 42, 92) : Color.FromArgb(255, 219, 234, 254);
        using (var ringPath = new GraphicsPath(FillMode.Alternate))
        {
            ringPath.AddEllipse(cx - outerR, cy - outerR, outerR * 2, outerR * 2);
            ringPath.AddEllipse(cx - innerR, cy - innerR, innerR * 2, innerR * 2);
            using var hatch = new HatchBrush(HatchStyle.ForwardDiagonal, hatchFg, hatchBg);
            g.FillPath(hatch, ringPath);
        }

        // Main circles
        g.DrawEllipse(mainPen, cx - outerR, cy - outerR, outerR * 2, outerR * 2);
        g.DrawEllipse(mainPen, cx - innerR, cy - innerR, innerR * 2, innerR * 2);

        // 6 radial bolt holes
        using (var holeBg = new SolidBrush(sheetBg))
        {
            for (int i = 0; i < 6; i++)
            {
                float rad = (p.RotationAngle + i * 60f) * MathF.PI / 180f;
                float hx = cx + MathF.Cos(rad) * boltR;
                float hy = cy + MathF.Sin(rad) * boltR;
                g.FillEllipse(holeBg, hx - 9, hy - 9, 18, 18);
                g.DrawEllipse(mainPen, hx - 9, hy - 9, 18, 18);
                g.DrawLine(centerPen, hx - 13, hy, hx + 13, hy);
                g.DrawLine(centerPen, hx, hy - 13, hx, hy + 13);
            }
        }

        // Dimension callout above flange
        float dimY = cy - outerR - 18;
        g.DrawLine(dimPen, cx - outerR, cy - outerR, cx - outerR, dimY - 4);
        g.DrawLine(dimPen, cx + outerR, cy - outerR, cx + outerR, dimY - 4);
        g.DrawLine(dimPen, cx - outerR, dimY, cx + outerR, dimY);
        g.DrawString("Ø 240.00 mm ±0.05", labelFont, dimBrush, cx - 48, dimY - 14);

        // Side cross-section view on right
        float sx = width * 0.72f;
        float sy = cy - outerR;
        float sh = outerR * 2;
        using (var secHatch = new HatchBrush(HatchStyle.BackwardDiagonal, hatchFg, hatchBg))
        {
            g.FillRectangle(secHatch, sx, sy, 34, outerR - innerR);
            g.FillRectangle(secHatch, sx, cy + innerR, 34, outerR - innerR);
            g.FillRectangle(secHatch, sx + 34, cy - innerR - 18, 42, 18);
            g.FillRectangle(secHatch, sx + 34, cy + innerR, 42, 18);
        }

        g.DrawRectangle(mainPen, sx, sy, 34, sh);
        g.DrawRectangle(mainPen, sx + 34, cy - innerR - 18, 42, (innerR + 18) * 2);
        g.DrawLine(centerPen, sx - 12, cy, sx + 88, cy);
        g.DrawString("SECTION A-A", labelFont, whiteBrush, sx + 4, sy - 16);

        // Engineering Title Block
        var tb = new Rectangle(width - 210, height - 66, 190, 46);
        using (var tbBg = new SolidBrush(dark ? Color.FromArgb(255, 16, 40, 84) : Color.FromArgb(255, 224, 238, 255)))
        {
            g.FillRectangle(tbBg, tb);
        }
        g.DrawRectangle(borderPen, tb);
        g.DrawLine(borderPen, tb.X, tb.Y + 22, tb.Right, tb.Y + 22);
        g.DrawString("FLANGE ASSY · REV 4.2", labelFont, whiteBrush, tb.X + 8, tb.Y + 5);
        g.DrawString("SCALE 1:2   UNITS: MM", labelFont, dimBrush, tb.X + 8, tb.Y + 28);

        return $"6 bolt holes @ {p.RotationAngle:F0}°, pen={p.PenWidth:F1}px";
    }
}
