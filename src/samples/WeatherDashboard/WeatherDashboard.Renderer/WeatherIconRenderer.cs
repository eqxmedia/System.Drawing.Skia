using System.Drawing;
using System.Drawing.Drawing2D;
using WeatherDashboard.Core;

namespace WeatherDashboard.Renderer;

internal static class WeatherIconRenderer
{
    public static void DrawWeatherIcon(
        Graphics g,
        RectangleF bounds,
        int wmoCode,
        bool isDay,
        float animTime,
        bool detailed = true)
    {
        var info = WmoWeatherCatalog.Describe(wmoCode, isDay);
        float cx = bounds.X + bounds.Width * 0.5f;
        float cy = bounds.Y + bounds.Height * 0.5f;
        float s = MathF.Min(bounds.Width, bounds.Height);

        switch (info.ConditionKind)
        {
            case WeatherConditionKind.Clear:
                if (isDay)
                {
                    DrawSun(g, cx, cy, s * 0.30f, animTime, detailed);
                }
                else
                {
                    DrawMoonAndStars(g, cx, cy, s * 0.30f, animTime, detailed);
                }
                break;

            case WeatherConditionKind.PartlyCloudy:
                if (isDay)
                {
                    DrawSun(g, cx - s * 0.14f, cy - s * 0.14f, s * 0.21f, animTime, detailed);
                }
                else
                {
                    DrawMoonAndStars(g, cx - s * 0.14f, cy - s * 0.14f, s * 0.20f, animTime, detailed);
                }
                DrawCloud(g, cx + s * 0.05f, cy + s * 0.12f, s * 0.62f, Color.FromArgb(245, 241, 245, 249), Color.FromArgb(245, 196, 214, 236));
                break;

            case WeatherConditionKind.Overcast:
                DrawCloud(g, cx - s * 0.08f, cy - s * 0.06f, s * 0.52f, Color.FromArgb(210, 180, 198, 222), Color.FromArgb(215, 134, 154, 182));
                DrawCloud(g, cx + s * 0.06f, cy + s * 0.09f, s * 0.64f, Color.FromArgb(245, 226, 232, 240), Color.FromArgb(245, 168, 184, 206));
                break;

            case WeatherConditionKind.Fog:
                DrawCloud(g, cx, cy - s * 0.08f, s * 0.58f, Color.FromArgb(230, 226, 232, 240), Color.FromArgb(230, 168, 182, 202));
                DrawFogLines(g, cx, cy + s * 0.22f, s * 0.62f, animTime);
                break;

            case WeatherConditionKind.Drizzle:
            case WeatherConditionKind.Rain:
            case WeatherConditionKind.Showers:
                if (info.ConditionKind == WeatherConditionKind.Showers && isDay)
                {
                    DrawSun(g, cx - s * 0.16f, cy - s * 0.18f, s * 0.17f, animTime, detailed: false);
                }
                DrawCloud(g, cx, cy - s * 0.10f, s * 0.62f, Color.FromArgb(245, 208, 220, 236), Color.FromArgb(245, 136, 158, 186));
                DrawRainDrops(g, cx, cy + s * 0.18f, s * 0.50f, s * 0.24f, animTime, heavy: info.ConditionKind == WeatherConditionKind.Rain);
                break;

            case WeatherConditionKind.Snow:
                DrawCloud(g, cx, cy - s * 0.10f, s * 0.62f, Color.FromArgb(245, 226, 238, 250), Color.FromArgb(245, 165, 192, 222));
                DrawSnowflakes(g, cx, cy + s * 0.20f, s * 0.50f, s * 0.24f, animTime);
                break;

            case WeatherConditionKind.Thunderstorm:
                DrawCloud(g, cx, cy - s * 0.12f, s * 0.64f, Color.FromArgb(245, 148, 163, 184), Color.FromArgb(245, 71, 85, 105));
                DrawRainDrops(g, cx, cy + s * 0.18f, s * 0.52f, s * 0.22f, animTime, heavy: true);
                DrawLightningBolt(g, cx, cy + s * 0.16f, s * 0.30f, animTime);
                break;
        }
    }

    private static void DrawSun(Graphics g, float cx, float cy, float radius, float animTime, bool detailed)
    {
        if (detailed)
        {
            float glowR = radius * 1.95f;
            var glowRect = new RectangleF(cx - glowR, cy - glowR, glowR * 2f, glowR * 2f);
            using var glowPath = new GraphicsPath();
            glowPath.AddEllipse(glowRect);
            using var glowBrush = new PathGradientBrush(glowPath)
            {
                CenterColor = Color.FromArgb(135, 253, 224, 71),
                SurroundColors = [Color.FromArgb(0, 251, 146, 60)],
                FocusScales = new PointF(0.25f, 0.25f),
            };
            g.FillEllipse(glowBrush, glowRect);
        }

        // Animated rotating sun rays
        int rayCount = detailed ? 12 : 8;
        float angleOffset = animTime * 0.22f;
        using var rayPen = new Pen(Color.FromArgb(225, 253, 224, 71), MathF.Max(1.5f, radius * 0.11f))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
        };
        for (int i = 0; i < rayCount; i++)
        {
            float a = angleOffset + (i * MathF.PI * 2f / rayCount);
            float pulse = detailed ? 1f + 0.08f * MathF.Sin(animTime * 2.2f + i) : 1f;
            float r1 = radius * 1.18f;
            float r2 = radius * 1.48f * pulse;
            g.DrawLine(
                rayPen,
                cx + MathF.Cos(a) * r1,
                cy + MathF.Sin(a) * r1,
                cx + MathF.Cos(a) * r2,
                cy + MathF.Sin(a) * r2);
        }

        // Gradient sun disc
        var discRect = new RectangleF(cx - radius, cy - radius, radius * 2f, radius * 2f);
        using var discBrush = new LinearGradientBrush(
            discRect,
            Color.FromArgb(255, 254, 240, 138),
            Color.FromArgb(255, 249, 115, 22),
            LinearGradientMode.ForwardDiagonal);
        g.FillEllipse(discBrush, discRect);
    }

    private static void DrawMoonAndStars(Graphics g, float cx, float cy, float radius, float animTime, bool detailed)
    {
        if (detailed)
        {
            float glowR = radius * 1.85f;
            var glowRect = new RectangleF(cx - glowR, cy - glowR, glowR * 2f, glowR * 2f);
            using var glowPath = new GraphicsPath();
            glowPath.AddEllipse(glowRect);
            using var glowBrush = new PathGradientBrush(glowPath)
            {
                CenterColor = Color.FromArgb(95, 191, 219, 254),
                SurroundColors = [Color.FromArgb(0, 99, 102, 241)],
                FocusScales = new PointF(0.2f, 0.2f),
            };
            g.FillEllipse(glowBrush, glowRect);
        }

        // Crescent moon via Region/Path geometry
        var moonRect = new RectangleF(cx - radius, cy - radius, radius * 2f, radius * 2f);
        using (var moonPath = new GraphicsPath())
        {
            moonPath.AddArc(moonRect, 35f, 255f);
            float cutX = cx + radius * 0.42f;
            float cutY = cy - radius * 0.25f;
            float cutR = radius * 0.85f;
            moonPath.AddArc(cutX - cutR, cutY - cutR, cutR * 2f, cutR * 2f, 240f, -155f);
            moonPath.CloseFigure();

            using var moonBrush = new LinearGradientBrush(
                moonRect,
                Color.FromArgb(255, 241, 245, 249),
                Color.FromArgb(255, 148, 180, 232),
                LinearGradientMode.ForwardDiagonal);
            g.FillPath(moonBrush, moonPath);
        }

        // Twinkling stars
        float[] sx = [0.75f, 1.05f, -0.95f];
        float[] sy = [-0.82f, -0.20f, -0.65f];
        for (int i = 0; i < sx.Length; i++)
        {
            float alpha = 140f + 100f * MathF.Sin(animTime * 2.5f + i * 2.1f);
            float starX = cx + radius * sx[i];
            float starY = cy + radius * sy[i];
            float sr = MathF.Max(1.5f, radius * (i == 0 ? 0.16f : 0.11f));
            using var starBrush = new SolidBrush(Color.FromArgb((int)Math.Clamp(alpha, 80, 255), 254, 249, 195));
            g.FillEllipse(starBrush, starX - sr, starY - sr, sr * 2f, sr * 2f);
        }
    }

    private static void DrawCloud(Graphics g, float cx, float cy, float width, Color topColor, Color bottomColor)
    {
        float h = width * 0.52f;
        var rect = new RectangleF(cx - width * 0.5f, cy - h * 0.5f, width, h);
        using var path = new GraphicsPath();

        // Build plump multi-lobe cloud silhouette
        float rLeft = h * 0.44f;
        float rMid = h * 0.56f;
        float rRight = h * 0.38f;
        float baseY = rect.Bottom;

        path.AddEllipse(rect.X, baseY - rLeft * 2f, rLeft * 2f, rLeft * 2f);
        path.AddEllipse(cx - rMid * 0.85f, rect.Y - h * 0.12f, rMid * 2f, rMid * 2f);
        path.AddEllipse(rect.Right - rRight * 2f, baseY - rRight * 2f, rRight * 2f, rRight * 2f);
        path.AddRectangle(new RectangleF(rect.X + rLeft * 0.7f, baseY - rLeft * 1.15f, width - rLeft * 0.7f - rRight * 0.7f, rLeft * 1.15f));
        path.FillMode = FillMode.Winding;

        var gradRect = new RectangleF(rect.X, rect.Y - h * 0.2f, rect.Width, rect.Height + h * 0.3f);
        using var brush = new LinearGradientBrush(gradRect, topColor, bottomColor, LinearGradientMode.Vertical);
        g.FillPath(brush, path);
    }

    private static void DrawRainDrops(Graphics g, float cx, float cy, float width, float height, float animTime, bool heavy)
    {
        int count = heavy ? 5 : 3;
        using var pen = new Pen(Color.FromArgb(220, 96, 165, 250), MathF.Max(1.5f, width * 0.055f))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
        };

        for (int i = 0; i < count; i++)
        {
            float frac = count == 1 ? 0.5f : i / (float)(count - 1);
            float phase = (animTime * 1.8f + i * 0.37f) % 1f;
            float x = cx - width * 0.42f + frac * width * 0.84f;
            float y = cy - height * 0.25f + phase * height * 0.65f;
            float len = height * 0.42f;
            g.DrawLine(pen, x, y, x - len * 0.28f, y + len);
        }
    }

    private static void DrawSnowflakes(Graphics g, float cx, float cy, float width, float height, float animTime)
    {
        int count = 5;
        for (int i = 0; i < count; i++)
        {
            float frac = i / (float)(count - 1);
            float phase = (animTime * 0.75f + i * 0.29f) % 1f;
            float x = cx - width * 0.42f + frac * width * 0.84f + MathF.Sin(animTime * 2f + i) * 2.5f;
            float y = cy - height * 0.2f + phase * height * 0.85f;
            float r = MathF.Max(1.6f, width * 0.055f);
            using var brush = new SolidBrush(Color.FromArgb((int)(230 * (1f - phase * 0.4f)), 240, 249, 255));
            g.FillEllipse(brush, x - r, y - r, r * 2f, r * 2f);
        }
    }

    private static void DrawFogLines(Graphics g, float cx, float cy, float width, float animTime)
    {
        using var pen = new Pen(Color.FromArgb(185, 203, 213, 225), MathF.Max(1.8f, width * 0.05f))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
        };
        for (int i = 0; i < 3; i++)
        {
            float drift = MathF.Sin(animTime * 1.2f + i * 1.4f) * width * 0.06f;
            float w = width * (0.86f - i * 0.14f);
            float y = cy + i * MathF.Max(4f, width * 0.12f);
            g.DrawLine(pen, cx - w * 0.5f + drift, y, cx + w * 0.5f + drift, y);
        }
    }

    private static void DrawLightningBolt(Graphics g, float cx, float cy, float size, float animTime)
    {
        float flash = 0.65f + 0.35f * MathF.Abs(MathF.Sin(animTime * 3.8f));
        PointF[] bolt =
        [
            new(cx + size * 0.10f, cy - size * 0.45f),
            new(cx - size * 0.28f, cy + size * 0.08f),
            new(cx + size * 0.02f, cy + size * 0.08f),
            new(cx - size * 0.18f, cy + size * 0.65f),
            new(cx + size * 0.32f, cy - size * 0.04f),
            new(cx + size * 0.02f, cy - size * 0.04f),
        ];

        using var brush = new SolidBrush(Color.FromArgb((int)(255 * flash), 250, 204, 21));
        g.FillPolygon(brush, bolt);
    }
}
