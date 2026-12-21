using System.Drawing;
using System.Drawing.Drawing2D;
using WeatherDashboard.Core;

namespace WeatherDashboard.Renderer;

internal static class WeatherGaugesRenderer
{
    public static void DrawWindCompassCard(
        Graphics g,
        RectangleF rect,
        WeatherSnapshot snapshot,
        DashboardInteractionState state,
        WeatherThemePalette palette)
    {
        var cur = snapshot.Current;
        string dirLabel = WmoWeatherCatalog.CompassDirection(cur.WindDirectionDeg);
        WeatherDrawingHelpers.DrawGlassCard(g, rect, palette, radius: 16f, headerTitle: "Wind Compass", headerRight: $"{dirLabel} {cur.WindDirectionDeg:F0}°");

        float availH = rect.Height - 66f;
        float r = MathF.Max(26f, MathF.Min(rect.Width * 0.34f, availH * 0.48f));
        float cx = rect.X + rect.Width * 0.5f;
        float cy = rect.Y + 34f + availH * 0.5f;

        // Outer compass dial ring
        using (var ringPen = new Pen(Color.FromArgb(85, 203, 213, 225), 1.5f))
            g.DrawEllipse(ringPen, cx - r, cy - r, r * 2f, r * 2f);

        // 24 radial ticks
        for (int i = 0; i < 24; i++)
        {
            float a = (i * 15f - 90f) * MathF.PI / 180f;
            bool major = i % 6 == 0;
            float rIn = r - (major ? 8f : 4f);
            using var tickPen = new Pen(Color.FromArgb(major ? 200 : 85, 226, 232, 240), major ? 1.8f : 1f);
            g.DrawLine(tickPen, cx + MathF.Cos(a) * rIn, cy + MathF.Sin(a) * rIn, cx + MathF.Cos(a) * r, cy + MathF.Sin(a) * r);
        }

        // Cardinal letters
        using var cardFont = new Font("Arial", 7.5f, FontStyle.Bold);
        using var cardBrush = new SolidBrush(palette.TextMuted);
        using var csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        float labelR = r - 15f;
        g.DrawString("N", cardFont, cardBrush, new RectangleF(cx - 10f, cy - labelR - 7f, 20f, 14f), csf);
        g.DrawString("S", cardFont, cardBrush, new RectangleF(cx - 10f, cy + labelR - 7f, 20f, 14f), csf);
        g.DrawString("E", cardFont, cardBrush, new RectangleF(cx + labelR - 10f, cy - 7f, 20f, 14f), csf);
        g.DrawString("W", cardFont, cardBrush, new RectangleF(cx - labelR - 10f, cy - 7f, 20f, 14f), csf);

        // Animated subtly oscillating wind needle using Graphics transform stack
        float wobble = MathF.Sin(state.AnimationTime * 2.1f) * 2.5f;
        var saved = g.Save();
        g.TranslateTransform(cx, cy);
        g.RotateTransform((float)cur.WindDirectionDeg + wobble);

        using (var shaftPen = new Pen(palette.AccentPrimary, 2.2f))
            g.DrawLine(shaftPen, 0f, r * 0.56f, 0f, -r * 0.62f);

        PointF[] arrowHead =
        [
            new(0f, -r * 0.72f),
            new(-5.5f, -r * 0.44f),
            new(5.5f, -r * 0.44f),
        ];
        using (var arrowBrush = new SolidBrush(palette.AccentPrimary))
            g.FillPolygon(arrowBrush, arrowHead);

        using (var tailBrush = new SolidBrush(palette.TextMuted))
            g.FillEllipse(tailBrush, -3.5f, r * 0.50f, 7f, 7f);

        g.Restore(saved);

        // Center speed readout badge
        using var centerBg = new SolidBrush(Color.FromArgb(220, 14, 24, 46));
        using var centerRing = new Pen(palette.CardBorder, 1f);
        float cr = r * 0.42f;
        g.FillEllipse(centerBg, cx - cr, cy - cr, cr * 2f, cr * 2f);
        g.DrawEllipse(centerRing, cx - cr, cy - cr, cr * 2f, cr * 2f);

        using var speedFont = new Font("Arial", 9f, FontStyle.Bold);
        using var white = new SolidBrush(palette.TextPrimary);
        g.DrawString(state.FormatWind(cur.WindSpeedKmh), speedFont, white, new RectangleF(cx - cr, cy - 9f, cr * 2f, 18f), csf);

        // Footer gusts
        using var footFont = new Font("Arial", 8f, FontStyle.Regular);
        using var sub = new SolidBrush(palette.TextSecondary);
        g.DrawString($"Gusts up to {state.FormatWind(cur.WindGustsKmh)}", footFont, sub, new RectangleF(rect.X + 8f, rect.Bottom - 26f, rect.Width - 16f, 18f), csf);
    }

    public static void DrawSolarPathCard(
        Graphics g,
        RectangleF rect,
        WeatherSnapshot snapshot,
        DashboardInteractionState state,
        WeatherThemePalette palette)
    {
        var today = snapshot.Daily.Count > 0 ? snapshot.Daily[Math.Clamp(state.SelectedDayIndex, 0, snapshot.Daily.Count - 1)] : null;
        string daylightStr = today is not null
            ? $"{(int)(today.Sunset - today.Sunrise).TotalHours}h {(today.Sunset - today.Sunrise).Minutes:D2}m"
            : "12h 00m";

        WeatherDrawingHelpers.DrawGlassCard(g, rect, palette, radius: 16f, headerTitle: "Solar Path", headerRight: daylightStr);

        float left = rect.X + 18f;
        float right = rect.Right - 18f;
        float horizonY = rect.Y + rect.Height * 0.68f;
        float arcH = rect.Height * 0.36f;
        float width = right - left;

        // Horizon line
        using (var horizonPen = new Pen(Color.FromArgb(95, 203, 213, 225), 1f) { DashStyle = DashStyle.Dash })
            g.DrawLine(horizonPen, left, horizonY, right, horizonY);

        // Compute solar progress (0 at sunrise, 1 at sunset)
        float progress = 0.5f;
        if (today is not null)
        {
            double totalMins = Math.Max(1.0, (today.Sunset - today.Sunrise).TotalMinutes);
            double elapsed = (snapshot.Current.LocalTime.TimeOfDay - today.Sunrise.TimeOfDay).TotalMinutes;
            progress = (float)Math.Clamp(elapsed / totalMins, 0.0, 1.0);
        }

        // Build full solar sine arc points
        const int steps = 40;
        var arcPts = new PointF[steps + 1];
        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps;
            float x = left + t * width;
            float y = horizonY - MathF.Sin(t * MathF.PI) * arcH;
            arcPts[i] = new PointF(x, y);
        }

        // Fill daylight area beneath elapsed portion
        int elapsedCount = Math.Clamp((int)MathF.Round(progress * steps), 1, steps);
        var elapsedPts = new PointF[elapsedCount + 3];
        elapsedPts[0] = new PointF(left, horizonY);
        for (int i = 0; i <= elapsedCount; i++)
        {
            elapsedPts[i + 1] = arcPts[i];
        }
        elapsedPts[elapsedCount + 2] = new PointF(arcPts[elapsedCount].X, horizonY);

        var fillBounds = new RectangleF(left, horizonY - arcH, width, arcH + 2f);
        using (var dayFill = new LinearGradientBrush(fillBounds, Color.FromArgb(95, 251, 191, 36), Color.FromArgb(8, 251, 146, 60), LinearGradientMode.Vertical))
        {
            g.FillPolygon(dayFill, elapsedPts);
        }

        // Unelapsed dashed path & elapsed bright golden path
        using (var remPen = new Pen(Color.FromArgb(85, 148, 163, 184), 2f) { DashStyle = DashStyle.Dot })
            g.DrawLines(remPen, arcPts);

        using (var elapsedPen = new Pen(Color.FromArgb(245, 251, 191, 36), 2.5f))
        {
            var drawn = new PointF[elapsedCount + 1];
            Array.Copy(arcPts, drawn, elapsedCount + 1);
            g.DrawLines(elapsedPen, drawn);
        }

        // Glowing sun orb at current position
        float sunX = left + progress * width;
        float sunY = horizonY - MathF.Sin(progress * MathF.PI) * arcH;
        var glowRect = new RectangleF(sunX - 14f, sunY - 14f, 28f, 28f);
        using (var gp = new GraphicsPath())
        {
            gp.AddEllipse(glowRect);
            using var gb = new PathGradientBrush(gp)
            {
                CenterColor = Color.FromArgb(180, 254, 240, 138),
                SurroundColors = [Color.FromArgb(0, 249, 115, 22)],
            };
            g.FillEllipse(gb, glowRect);
        }

        using (var orbBrush = new SolidBrush(Color.FromArgb(255, 254, 240, 138)))
            g.FillEllipse(orbBrush, sunX - 5.5f, sunY - 5.5f, 11f, 11f);

        // Sunrise & Sunset footer labels
        using var lblFont = new Font("Arial", 7.5f, FontStyle.Bold);
        using var valFont = new Font("Arial", 9.5f, FontStyle.Bold);
        using var muted = new SolidBrush(palette.TextMuted);
        using var primary = new SolidBrush(palette.TextPrimary);
        using var rightSf = new StringFormat { Alignment = StringAlignment.Far };

        string riseText = today is not null ? today.Sunrise.ToString("HH:mm") : "06:45";
        string setText = today is not null ? today.Sunset.ToString("HH:mm") : "19:15";

        g.DrawString("SUNRISE", lblFont, muted, left, rect.Bottom - 39f);
        g.DrawString(riseText, valFont, primary, left, rect.Bottom - 26f);

        g.DrawString("SUNSET", lblFont, muted, new RectangleF(left, rect.Bottom - 39f, width, 14f), rightSf);
        g.DrawString(setText, valFont, primary, new RectangleF(left, rect.Bottom - 26f, width, 16f), rightSf);
    }

    public static void DrawBarometerCard(
        Graphics g,
        RectangleF rect,
        WeatherSnapshot snapshot,
        WeatherThemePalette palette)
    {
        double hpa = snapshot.Current.PressureHpa;
        WeatherDrawingHelpers.DrawGlassCard(g, rect, palette, radius: 16f, headerTitle: "Barometer", headerRight: "MSL");

        float availH = rect.Height - 66f;
        float r = MathF.Max(26f, MathF.Min(rect.Width * 0.36f, availH * 0.54f));
        float cx = rect.X + rect.Width * 0.5f;
        float cy = rect.Y + 42f + availH * 0.54f;

        // Pressure arc from 970 hPa to 1050 hPa across 240 degrees (150° to 390°)
        var arcRect = new RectangleF(cx - r, cy - r, r * 2f, r * 2f);
        using (var bgArcPen = new Pen(Color.FromArgb(65, 255, 255, 255), 7f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawArc(bgArcPen, arcRect, 150f, 240f);

        float norm = (float)Math.Clamp((hpa - 970.0) / 80.0, 0.0, 1.0);
        using (var valArcPen = new Pen(palette.AccentSecondary, 7f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawArc(valArcPen, arcRect, 150f, MathF.Max(4f, norm * 240f));

        // Gauge needle dot
        float needleDeg = 150f + norm * 240f;
        float rad = needleDeg * MathF.PI / 180f;
        float dx = cx + MathF.Cos(rad) * r;
        float dy = cy + MathF.Sin(rad) * r;
        using (var dot = new SolidBrush(Color.White))
        using (var ring = new Pen(palette.AccentSecondary, 2f))
        {
            g.FillEllipse(dot, dx - 4.5f, dy - 4.5f, 9f, 9f);
            g.DrawEllipse(ring, dx - 4.5f, dy - 4.5f, 9f, 9f);
        }

        using var bigValFont = new Font("Arial", 14f, FontStyle.Bold);
        using var unitFont = new Font("Arial", 7.8f, FontStyle.Bold);
        using var trendFont = new Font("Arial", 8f, FontStyle.Regular);
        using var primary = new SolidBrush(palette.TextPrimary);
        using var muted = new SolidBrush(palette.TextMuted);
        using var sub = new SolidBrush(palette.TextSecondary);
        using var csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

        g.DrawString($"{hpa:F0}", bigValFont, primary, new RectangleF(cx - r, cy - 16f, r * 2f, 24f), csf);
        g.DrawString("hPa", unitFont, muted, new RectangleF(cx - r, cy + 5f, r * 2f, 14f), csf);
        g.DrawString(WmoWeatherCatalog.PressureTrend(hpa), trendFont, sub, new RectangleF(rect.X + 8f, rect.Bottom - 26f, rect.Width - 16f, 18f), csf);
    }

    public static void DrawUvAndHumidityCard(
        Graphics g,
        RectangleF rect,
        WeatherSnapshot snapshot,
        WeatherThemePalette palette)
    {
        double uv = snapshot.Current.UvIndex;
        int hum = snapshot.Current.HumidityPercent;
        WeatherDrawingHelpers.DrawGlassCard(g, rect, palette, radius: 16f, headerTitle: "UV & Humidity");

        float left = rect.X + 14f;
        float w = rect.Width - 28f;

        using var valFont = new Font("Arial", 15f, FontStyle.Bold);
        using var lblFont = new Font("Arial", 8f, FontStyle.Bold);
        using var subFont = new Font("Arial", 7.8f, FontStyle.Regular);
        using var primary = new SolidBrush(palette.TextPrimary);
        using var muted = new SolidBrush(palette.TextMuted);
        using var rightSf = new StringFormat { Alignment = StringAlignment.Far };

        // Top half: UV Index spectrum bar
        float uvY = rect.Y + 38f;
        g.DrawString($"{uv:F1}", valFont, primary, left, uvY);
        g.DrawString($"UV · {WmoWeatherCatalog.UvCategory(uv)}", lblFont, muted, new RectangleF(left, uvY + 6f, w, 16f), rightSf);

        var uvBar = new RectangleF(left, uvY + 30f, w, 8f);
        using (var uvPath = WeatherDrawingHelpers.CreateRoundedRectPath(uvBar, 4f))
        using (var uvBrush = new LinearGradientBrush(uvBar, Color.LimeGreen, Color.MediumOrchid, LinearGradientMode.Horizontal))
        {
            uvBrush.InterpolationColors = new ColorBlend
            {
                Colors =
                [
                    Color.FromArgb(255, 34, 197, 94),
                    Color.FromArgb(255, 250, 204, 21),
                    Color.FromArgb(255, 249, 115, 22),
                    Color.FromArgb(255, 239, 68, 68),
                    Color.FromArgb(255, 168, 85, 247),
                ],
                Positions = [0f, 0.25f, 0.50f, 0.75f, 1f],
            };
            g.FillPath(uvBrush, uvPath);
        }

        float uvDotX = uvBar.X + (float)Math.Clamp(uv / 11.0, 0.0, 1.0) * uvBar.Width;
        using (var dot = new SolidBrush(Color.White))
        using (var dotRing = new Pen(Color.FromArgb(220, 15, 23, 42), 2f))
        {
            g.FillEllipse(dot, uvDotX - 5f, uvBar.Y - 1f, 10f, 10f);
            g.DrawEllipse(dotRing, uvDotX - 5f, uvBar.Y - 1f, 10f, 10f);
        }

        // Bottom half: Humidity bar
        float humY = rect.Y + rect.Height * 0.54f;
        g.DrawString($"{hum}%", valFont, primary, left, humY);
        string comfort = hum < 35 ? "Dry Air" : (hum <= 65 ? "Comfortable" : "Humid");
        g.DrawString($"Humidity · {comfort}", lblFont, muted, new RectangleF(left, humY + 6f, w, 16f), rightSf);

        var humTrack = new RectangleF(left, humY + 30f, w, 8f);
        using (var trackPath = WeatherDrawingHelpers.CreateRoundedRectPath(humTrack, 4f))
        using (var trackBrush = new SolidBrush(Color.FromArgb(75, 15, 23, 42)))
        {
            g.FillPath(trackBrush, trackPath);
        }

        var humFill = new RectangleF(left, humY + 30f, MathF.Max(8f, w * (hum / 100f)), 8f);
        using (var fillPath = WeatherDrawingHelpers.CreateRoundedRectPath(humFill, 4f))
        using (var fillBrush = new LinearGradientBrush(humTrack, palette.CoolColor, palette.AccentSecondary, LinearGradientMode.Horizontal))
        {
            g.FillPath(fillBrush, fillPath);
        }

        g.DrawString("Relative air moisture", subFont, muted, left, rect.Bottom - 22f);
    }

    public static void DrawAirQualityAndVisibilityCard(
        Graphics g,
        RectangleF rect,
        WeatherSnapshot snapshot,
        DashboardInteractionState state,
        WeatherThemePalette palette)
    {
        var aqi = snapshot.AirQuality;
        int euAqi = aqi?.EuropeanAqi ?? 22;
        string cat = WmoWeatherCatalog.AqiCategory(euAqi);
        Color aqiColor = euAqi switch
        {
            <= 20 => Color.FromArgb(255, 52, 211, 153),
            <= 40 => Color.FromArgb(255, 163, 230, 53),
            <= 60 => Color.FromArgb(255, 250, 204, 21),
            <= 80 => Color.FromArgb(255, 251, 146, 60),
            _ => Color.FromArgb(255, 248, 113, 113),
        };

        WeatherDrawingHelpers.DrawGlassCard(g, rect, palette, radius: 16f, headerTitle: "Air Quality & Vis");

        float left = rect.X + 14f;
        float w = rect.Width - 28f;

        using var bigFont = new Font("Arial", 16f, FontStyle.Bold);
        using var pillFont = new Font("Arial", 7.8f, FontStyle.Bold);
        using var subFont = new Font("Arial", 8f, FontStyle.Regular);
        using var valFont = new Font("Arial", 8.5f, FontStyle.Bold);
        using var primary = new SolidBrush(palette.TextPrimary);
        using var muted = new SolidBrush(palette.TextMuted);
        using var rightSf = new StringFormat { Alignment = StringAlignment.Far };

        float y = rect.Y + 38f;
        g.DrawString($"AQI {euAqi}", bigFont, primary, left, y);
        var badgeRect = new RectangleF(rect.Right - 78f, y + 3f, 64f, 20f);
        WeatherDrawingHelpers.DrawPill(g, badgeRect, cat, pillFont, Color.FromArgb(55, aqiColor), aqiColor, aqiColor, radius: 10f);

        // PM2.5 and PM10 mini bars
        float pmY = y + 34f;
        double pm25 = aqi?.Pm25 ?? 6.2;
        double pm10 = aqi?.Pm10 ?? 12.4;

        DrawMiniMetricRow(g, left, pmY, w, "PM2.5", $"{pm25:F1} µg/m³", (float)Math.Clamp(pm25 / 50.0, 0.05, 1.0), aqiColor, subFont, valFont, palette);
        DrawMiniMetricRow(g, left, pmY + 30f, w, "PM10", $"{pm10:F1} µg/m³", (float)Math.Clamp(pm10 / 80.0, 0.05, 1.0), palette.AccentSecondary, subFont, valFont, palette);

        // Visibility footer
        using var sepPen = new Pen(Color.FromArgb(40, 255, 255, 255), 1f);
        float footY = rect.Bottom - 36f;
        g.DrawLine(sepPen, left, footY, left + w, footY);
        g.DrawString("Visibility", subFont, muted, left, footY + 9f);
        g.DrawString(state.FormatVisibility(snapshot.Current.VisibilityKm), valFont, primary, new RectangleF(left, footY + 8f, w, 16f), rightSf);
    }

    private static void DrawMiniMetricRow(
        Graphics g,
        float x,
        float y,
        float w,
        string label,
        string value,
        float frac,
        Color color,
        Font lblFont,
        Font valFont,
        WeatherThemePalette palette)
    {
        using var muted = new SolidBrush(palette.TextMuted);
        using var primary = new SolidBrush(palette.TextPrimary);
        using var rightSf = new StringFormat { Alignment = StringAlignment.Far };
        g.DrawString(label, lblFont, muted, x, y);
        g.DrawString(value, valFont, primary, new RectangleF(x, y, w, 15f), rightSf);

        var track = new RectangleF(x, y + 16f, w, 5f);
        using (var tp = WeatherDrawingHelpers.CreateRoundedRectPath(track, 2.5f))
        using (var tb = new SolidBrush(Color.FromArgb(75, 15, 23, 42)))
            g.FillPath(tb, tp);

        var fill = new RectangleF(x, y + 16f, MathF.Max(6f, w * frac), 5f);
        using (var fp = WeatherDrawingHelpers.CreateRoundedRectPath(fill, 2.5f))
        using (var fb = new SolidBrush(color))
            g.FillPath(fb, fp);
    }
}
