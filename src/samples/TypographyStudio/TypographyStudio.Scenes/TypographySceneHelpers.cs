using System.Drawing;
using System.Drawing.Drawing2D;
using TypographyStudio.Core;

namespace TypographyStudio.Scenes;

internal static class TypographySceneHelpers
{
    public static void DrawStudioBackdrop(Graphics g, int width, int height, int themeIndex)
    {
        bool dark = themeIndex == 1;
        g.Clear(dark ? Color.FromArgb(15, 23, 42) : Color.FromArgb(248, 250, 252));

        using var gridPen = new Pen(dark ? Color.FromArgb(20, 148, 163, 184) : Color.FromArgb(22, 100, 116, 139), 1f);
        for (int x = 24; x < width; x += 24)
            g.DrawLine(gridPen, x, 0, x, height);
        for (int y = 24; y < height; y += 24)
            g.DrawLine(gridPen, 0, y, width, y);
    }

    public static RectangleF DrawSpecimenCard(
        Graphics g,
        float x,
        float y,
        float w,
        float h,
        string title,
        Color accent,
        bool dark = false)
    {
        var rect = new RectangleF(x, y, w, h);
        using var bg = new SolidBrush(dark ? Color.FromArgb(255, 22, 32, 52) : Color.White);
        using var border = new Pen(dark ? Color.FromArgb(255, 51, 65, 85) : Color.FromArgb(255, 226, 232, 240), 1f);
        using var accentBrush = new SolidBrush(accent);
        using var titleFont = new Font("Arial", 8.5f, FontStyle.Bold);
        using var titleBrush = new SolidBrush(dark ? Color.FromArgb(255, 226, 232, 240) : Color.FromArgb(255, 30, 41, 59));

        g.FillRectangle(bg, rect);
        g.DrawRectangle(border, x, y, w, h);
        g.FillRectangle(accentBrush, x, y, w, 3f);
        g.DrawString(title, titleFont, titleBrush, x + 10f, y + 8f);

        return new RectangleF(x + 10f, y + 27f, w - 20f, h - 35f);
    }

    public static GraphicsPath CreateRoundedRect(RectangleF r, float radius)
    {
        float d = MathF.Min(radius * 2f, MathF.Min(r.Width, r.Height));
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180f, 90f);
        path.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
        path.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
        path.CloseFigure();
        return path;
    }
}
