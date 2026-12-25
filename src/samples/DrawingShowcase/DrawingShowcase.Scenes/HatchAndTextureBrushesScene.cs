using System.Drawing;
using System.Drawing.Drawing2D;
using DrawingShowcase.Abstractions;

namespace DrawingShowcase.Scenes;

internal sealed class HatchAndTextureBrushesScene : IShowcaseScene
{
    private static readonly HatchStyle[] FeaturedHatches =
    [
        HatchStyle.Horizontal, HatchStyle.Vertical, HatchStyle.ForwardDiagonal, HatchStyle.BackwardDiagonal,
        HatchStyle.Cross, HatchStyle.DiagonalCross, HatchStyle.Percent25, HatchStyle.Percent50,
        HatchStyle.SmallCheckerBoard, HatchStyle.LargeCheckerBoard, HatchStyle.ZigZag, HatchStyle.Weave,
    ];

    public SceneDescriptor Descriptor { get; } = new(
        Id: "brushes-hatch-texture",
        Title: "Hatch & Texture Brushes",
        Subtitle: "12 procedural HatchBrush patterns plus TextureBrush WrapMode tiling",
        Category: SceneCategory.Brushes,
        Description: "Compares procedural HatchBrush pattern generation and TextureBrush tiling (Tile, TileFlipX, TileFlipY, TileFlipXY) between GDI+ and Skia.",
        Highlights: ["12 classic HatchStyle patterns", "Foreground & background color pairing", "TextureBrush Tile & Flip modes", "Crisp bitmap pattern shaders"],
        Parameters:
        [
            new("PaletteIndex", "Hatch Palette", ParameterControlKind.Choice, Choices: ["Indigo", "Emerald", "Amber", "Rose"]),
        ],
        SourceCode: """
            using var hatch = new HatchBrush(HatchStyle.DiagonalCross, accent, Color.White);
            g.FillRectangle(hatch, tileRect);

            using var texture = new TextureBrush(checkerBitmap, WrapMode.TileFlipXY);
            g.FillRectangle(texture, previewRect);
            """);

    public string? Render(Graphics g, int width, int height, SceneParameters p)
    {
        bool dark = p.DarkTheme;
        SceneHelpers.DrawSubtleGrid(g, width, height, dark);
        Color accent = SceneHelpers.GetAccent(p.PaletteIndex, dark);
        int pad = 12;

        // Top 65%: 4x3 HatchStyle gallery
        int cols = 4;
        int rows = 3;
        float topH = height * 0.64f;
        float tw = (width - pad * (cols + 1)) / (float)cols;
        float th = (topH - pad * (rows + 1)) / rows;

        using var lblFont = new Font("Arial", 7f);
        using var lblBrush = new SolidBrush(SceneHelpers.TextSecondary(dark));
        using var borderPen = new Pen(SceneHelpers.InnerBorder(dark), 1f);
        Color hatchBack = SceneHelpers.CardBg(dark);

        for (int i = 0; i < FeaturedHatches.Length; i++)
        {
            int col = i % cols;
            int row = i / cols;
            var r = new RectangleF(pad + col * (tw + pad), pad + row * (th + pad), tw, th - 14);
            using (var hb = new HatchBrush(FeaturedHatches[i], accent, hatchBack))
            {
                g.FillRectangle(hb, r);
            }

            g.DrawRectangle(borderPen, r.X, r.Y, r.Width, r.Height);
            g.DrawString(FeaturedHatches[i].ToString(), lblFont, lblBrush, r.X, r.Bottom + 2);
        }

        // Bottom 35%: TextureBrush across 3 WrapModes
        float botY = topH + 6;
        float botH = height - botY - pad;
        using var tileBmp = CreateTextureTile(accent, dark);
        WrapMode[] modes = [WrapMode.Tile, WrapMode.TileFlipX, WrapMode.TileFlipXY];
        float bw = (width - pad * 4) / 3f;

        for (int i = 0; i < modes.Length; i++)
        {
            var card = new RectangleF(pad + i * (bw + pad), botY, bw, botH);
            SceneHelpers.DrawCard(g, card, $"TextureBrush ({modes[i]})", accent, dark);
            var fillRect = new RectangleF(card.X + 10, card.Y + 28, card.Width - 20, card.Height - 36);
            using var tb = new TextureBrush(tileBmp, modes[i]);
            g.FillRectangle(tb, fillRect);
            g.DrawRectangle(borderPen, fillRect.X, fillRect.Y, fillRect.Width, fillRect.Height);
        }

        return $"12 HatchStyles + 3 TextureBrush WrapModes";
    }

    private static Bitmap CreateTextureTile(Color accent, bool dark)
    {
        var bmp = new Bitmap(24, 24);
        using var g = Graphics.FromImage(bmp);
        g.Clear(SceneHelpers.SurfaceElevated(dark));
        using var b1 = new SolidBrush(accent);
        using var b2 = new SolidBrush(Color.FromArgb(140, accent));
        g.FillPolygon(b1, [new Point(0, 0), new Point(24, 0), new Point(0, 24)]);
        g.FillEllipse(b2, 10, 10, 12, 12);
        return bmp;
    }
}
