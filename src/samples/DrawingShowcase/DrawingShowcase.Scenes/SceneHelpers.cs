using System.Drawing;
using System.Drawing.Drawing2D;

namespace DrawingShowcase.Scenes;

internal static class SceneHelpers
{
    public static Color CanvasBg(bool dark)
        => dark ? Color.FromArgb(255, 11, 17, 32) : Color.FromArgb(255, 248, 250, 252);

    public static Color CardBg(bool dark)
        => dark ? Color.FromArgb(255, 21, 31, 50) : Color.White;

    public static Color CardBorder(bool dark)
        => dark ? Color.FromArgb(255, 38, 52, 73) : Color.FromArgb(255, 214, 222, 234);

    public static Color SurfaceElevated(bool dark)
        => dark ? Color.FromArgb(255, 30, 41, 59) : Color.FromArgb(255, 241, 245, 249);

    public static Color InnerBorder(bool dark)
        => dark ? Color.FromArgb(255, 51, 65, 85) : Color.FromArgb(255, 203, 213, 225);

    public static Color TextPrimary(bool dark)
        => dark ? Color.FromArgb(255, 241, 245, 249) : Color.FromArgb(255, 15, 23, 42);

    public static Color TextSecondary(bool dark)
        => dark ? Color.FromArgb(255, 148, 163, 184) : Color.FromArgb(255, 71, 85, 105);

    public static void DrawSubtleGrid(Graphics g, int width, int height, bool dark = false, int step = 20)
    {
        Color gridColor = dark
            ? Color.FromArgb(255, 19, 29, 48)
            : Color.FromArgb(255, 232, 238, 246);
        using var pen = new Pen(gridColor, 1f);
        for (int x = step; x < width; x += step)
        {
            g.DrawLine(pen, x, 0, x, height);
        }

        for (int y = step; y < height; y += step)
        {
            g.DrawLine(pen, 0, y, width, y);
        }
    }

    public static void DrawCard(Graphics g, RectangleF rect, string title, Color? accent = null, bool dark = false)
    {
        using var bg = new SolidBrush(CardBg(dark));
        using var border = new Pen(CardBorder(dark), 1f);
        g.FillRectangle(bg, rect);
        g.DrawRectangle(border, rect.X, rect.Y, rect.Width, rect.Height);

        if (accent.HasValue)
        {
            using var bar = new SolidBrush(accent.Value);
            g.FillRectangle(bar, rect.X, rect.Y, rect.Width, 3f);
        }

        if (!string.IsNullOrEmpty(title))
        {
            using var font = new Font("Arial", 8.5f, FontStyle.Bold);
            using var textBrush = new SolidBrush(dark ? Color.FromArgb(255, 226, 232, 240) : Color.FromArgb(255, 30, 41, 59));
            g.DrawString(title, font, textBrush, rect.X + 8f, rect.Y + 7f);
        }
    }

    public static Bitmap CreateSampleArtwork(int width, int height)
    {
        var bmp = new Bitmap(width, height);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        // Sky gradient
        using (var sky = new LinearGradientBrush(
                   new Rectangle(0, 0, width, height),
                   Color.FromArgb(255, 29, 78, 216),
                   Color.FromArgb(255, 249, 115, 22),
                   LinearGradientMode.Vertical))
        {
            g.FillRectangle(sky, 0, 0, width, height);
        }

        // Glowing sun
        using (var sun = new SolidBrush(Color.FromArgb(240, 254, 240, 138)))
        {
            g.FillEllipse(sun, width * 0.62f, height * 0.14f, width * 0.22f, width * 0.22f);
        }

        // Layered mountains
        using (var mtn1 = new SolidBrush(Color.FromArgb(255, 51, 65, 85)))
        {
            g.FillPolygon(mtn1,
            [
                new PointF(0, height * 0.72f),
                new PointF(width * 0.28f, height * 0.34f),
                new PointF(width * 0.56f, height * 0.68f),
                new PointF(width * 0.78f, height * 0.40f),
                new PointF(width, height * 0.66f),
                new PointF(width, height),
                new PointF(0, height),
            ]);
        }

        using (var mtn2 = new SolidBrush(Color.FromArgb(255, 15, 23, 42)))
        {
            g.FillPolygon(mtn2,
            [
                new PointF(0, height * 0.80f),
                new PointF(width * 0.18f, height * 0.54f),
                new PointF(width * 0.45f, height * 0.78f),
                new PointF(width * 0.70f, height * 0.56f),
                new PointF(width, height * 0.76f),
                new PointF(width, height),
                new PointF(0, height),
            ]);
        }

        // Crisp color calibration bars along the bottom
        Color[] swatch = [Color.Crimson, Color.Gold, Color.MediumSeaGreen, Color.DeepSkyBlue, Color.MediumOrchid, Color.White];
        float sw = width / (float)swatch.Length;
        for (int i = 0; i < swatch.Length; i++)
        {
            using var sb = new SolidBrush(swatch[i]);
            g.FillRectangle(sb, i * sw, height - 16, sw + 1, 16);
        }

        return bmp;
    }

    public static Color GetAccent(int paletteIndex, bool dark = false) => (paletteIndex % 4) switch
    {
        1 => dark ? Color.FromArgb(255, 52, 211, 153) : Color.FromArgb(255, 16, 185, 129),
        2 => dark ? Color.FromArgb(255, 251, 191, 36) : Color.FromArgb(255, 245, 158, 11),
        3 => dark ? Color.FromArgb(255, 244, 114, 182) : Color.FromArgb(255, 236, 72, 153),
        _ => dark ? Color.FromArgb(255, 129, 140, 248) : Color.FromArgb(255, 79, 70, 229),
    };
}
