using System.Drawing;
using System.Drawing.Drawing2D;

namespace WeatherDashboard.Renderer;

internal static class WeatherDrawingHelpers
{
    public static GraphicsPath CreateRoundedRectPath(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        float r = MathF.Min(radius, MathF.Min(rect.Width, rect.Height) * 0.5f);
        if (r <= 0.5f)
        {
            path.AddRectangle(rect);
            return path;
        }

        float d = r * 2f;
        path.AddArc(rect.X, rect.Y, d, d, 180f, 90f);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270f, 90f);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0f, 90f);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90f, 90f);
        path.CloseFigure();
        return path;
    }

    public static void DrawGlassCard(
        Graphics g,
        RectangleF rect,
        WeatherThemePalette palette,
        float radius = 14f,
        string? headerTitle = null,
        string? headerRight = null)
    {
        if (rect.Width < 2f || rect.Height < 2f)
        {
            return;
        }

        // Subtle drop shadow
        var shadowRect = new RectangleF(rect.X + 1f, rect.Y + 3f, rect.Width, rect.Height);
        using (var shadowPath = CreateRoundedRectPath(shadowRect, radius))
        using (var shadowBrush = new SolidBrush(Color.FromArgb(52, 0, 0, 0)))
        {
            g.FillPath(shadowBrush, shadowPath);
        }

        using var path = CreateRoundedRectPath(rect, radius);
        using (var fillBrush = new LinearGradientBrush(rect, palette.CardTop, palette.CardBottom, LinearGradientMode.Vertical))
        {
            g.FillPath(fillBrush, path);
        }

        // Subtle top specular highlight line
        using (var highlightPen = new Pen(palette.CardHighlight, 1f))
        {
            g.DrawLine(highlightPen, rect.X + radius, rect.Y + 1f, rect.Right - radius, rect.Y + 1f);
        }

        using (var borderPen = new Pen(palette.CardBorder, 1f))
        {
            g.DrawPath(borderPen, path);
        }

        if (!string.IsNullOrEmpty(headerTitle))
        {
            using var hdrFont = new Font("Arial", 8.5f, FontStyle.Bold);
            using var hdrBrush = new SolidBrush(palette.TextMuted);
            g.DrawString(headerTitle.ToUpperInvariant(), hdrFont, hdrBrush, rect.X + 14f, rect.Y + 11f);
        }

        if (!string.IsNullOrEmpty(headerRight))
        {
            using var rightFont = new Font("Arial", 8f, FontStyle.Regular);
            using var rightBrush = new SolidBrush(palette.TextMuted);
            using var sf = new StringFormat { Alignment = StringAlignment.Far };
            g.DrawString(headerRight, rightFont, rightBrush, new RectangleF(rect.X + 14f, rect.Y + 11f, rect.Width - 28f, 18f), sf);
        }
    }

    public static void DrawPill(
        Graphics g,
        RectangleF rect,
        string text,
        Font font,
        Color bgColor,
        Color textColor,
        Color? borderColor = null,
        float radius = 10f)
    {
        using var path = CreateRoundedRectPath(rect, radius);
        using (var bg = new SolidBrush(bgColor))
        {
            g.FillPath(bg, path);
        }

        if (borderColor.HasValue)
        {
            using var pen = new Pen(borderColor.Value, 1f);
            g.DrawPath(pen, path);
        }

        using var brush = new SolidBrush(textColor);
        using var sf = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap,
            Trimming = StringTrimming.EllipsisCharacter,
        };
        g.DrawString(text, font, brush, rect, sf);
    }

    public static Color Interpolate(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb(
            (int)MathF.Round(a.A + (b.A - a.A) * t),
            (int)MathF.Round(a.R + (b.R - a.R) * t),
            (int)MathF.Round(a.G + (b.G - a.G) * t),
            (int)MathF.Round(a.B + (b.B - a.B) * t));
    }
}
