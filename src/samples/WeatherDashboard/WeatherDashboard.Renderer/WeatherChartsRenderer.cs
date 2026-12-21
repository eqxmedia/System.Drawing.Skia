using System.Drawing;
using System.Drawing.Drawing2D;
using WeatherDashboard.Core;

namespace WeatherDashboard.Renderer;

internal static class WeatherChartsRenderer
{
    public static RectangleF DrawHourlyChartCard(
        Graphics g,
        RectangleF rect,
        WeatherSnapshot snapshot,
        DashboardInteractionState state,
        WeatherThemePalette palette)
    {
        WeatherDrawingHelpers.DrawGlassCard(
            g,
            rect,
            palette,
            radius: 16f,
            headerTitle: "24-Hour Temperature & Precipitation Forecast",
            headerRight: "Hover curve for hourly telemetry");

        var hourly = snapshot.Hourly;
        var plot = new RectangleF(rect.X + 46f, rect.Y + 38f, rect.Width - 64f, rect.Height - 72f);
        if (hourly.Count < 2 || plot.Width < 60f || plot.Height < 40f)
        {
            return plot;
        }

        double minT = double.MaxValue;
        double maxT = double.MinValue;
        for (int i = 0; i < hourly.Count; i++)
        {
            if (hourly[i].TemperatureC < minT) minT = hourly[i].TemperatureC;
            if (hourly[i].TemperatureC > maxT) maxT = hourly[i].TemperatureC;
        }

        double padRange = Math.Max(2.0, (maxT - minT) * 0.22);
        minT -= padRange;
        maxT += padRange;

        using var axisFont = new Font("Arial", 7.8f, FontStyle.Regular);
        using var axisBrush = new SolidBrush(palette.TextMuted);
        using var gridPen = new Pen(Color.FromArgb(45, 255, 255, 255), 1f) { DashStyle = DashStyle.Dot };
        using var rightSf = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };

        // Horizontal gridlines & Y-axis temperature ticks
        const int yTicks = 4;
        for (int i = 0; i <= yTicks; i++)
        {
            float frac = i / (float)yTicks;
            float y = plot.Top + frac * plot.Height;
            g.DrawLine(gridPen, plot.Left, y, plot.Right, y);
            double tVal = maxT - frac * (maxT - minT);
            g.DrawString(state.FormatTemp(tVal, includeUnit: false), axisFont, axisBrush, new RectangleF(rect.X + 4f, y - 8f, 38f, 16f), rightSf);
        }

        // Precipitation probability bars along the bottom 38% of plot
        float stepX = plot.Width / (hourly.Count - 1);
        float barW = MathF.Max(4f, MathF.Min(12f, stepX * 0.45f));
        for (int i = 0; i < hourly.Count; i++)
        {
            int pop = hourly[i].PrecipitationProbability;
            if (pop <= 0)
            {
                continue;
            }

            float x = plot.Left + i * stepX;
            float bh = (pop / 100f) * plot.Height * 0.36f;
            var barRect = new RectangleF(x - barW * 0.5f, plot.Bottom - bh, barW, bh);
            using var barBrush = new LinearGradientBrush(
                barRect,
                Color.FromArgb(135, palette.RainColor),
                Color.FromArgb(25, palette.RainColor),
                LinearGradientMode.Vertical);
            g.FillRectangle(barBrush, barRect);
        }

        // Compute temperature spline points
        var pts = new PointF[hourly.Count];
        for (int i = 0; i < hourly.Count; i++)
        {
            float x = plot.Left + i * stepX;
            float norm = (float)((hourly[i].TemperatureC - minT) / Math.Max(0.1, maxT - minT));
            float y = plot.Bottom - norm * plot.Height;
            pts[i] = new PointF(x, y);
        }

        // Gradient area fill under the temperature curve
        using (var areaPath = new GraphicsPath())
        {
            areaPath.AddLine(pts[0].X, plot.Bottom, pts[0].X, pts[0].Y);
            areaPath.AddCurve(pts, 0.45f);
            areaPath.AddLine(pts[^1].X, pts[^1].Y, pts[^1].X, plot.Bottom);
            areaPath.CloseFigure();

            using var areaBrush = new LinearGradientBrush(
                plot,
                Color.FromArgb(110, palette.WarmColor),
                Color.FromArgb(8, palette.CoolColor),
                LinearGradientMode.Vertical);
            g.FillPath(areaBrush, areaPath);
        }

        // Temperature spline stroke with warm-to-cool gradient
        using (var lineBrush = new LinearGradientBrush(plot, palette.WarmColor, palette.CoolColor, LinearGradientMode.Vertical))
        using (var curvePen = new Pen(lineBrush, 2.6f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawCurve(curvePen, pts, 0.45f);
        }

        // X-axis time labels & small weather icons every 3 hours
        using var centerSf = new StringFormat { Alignment = StringAlignment.Center };
        using var popFont = new Font("Arial", 7f, FontStyle.Bold);
        using var popBrush = new SolidBrush(palette.RainColor);
        for (int i = 0; i < hourly.Count; i += 3)
        {
            float x = pts[i].X;
            string lbl = i == 0 ? "Now" : hourly[i].Time.ToString("HH:00");
            g.DrawString(lbl, axisFont, axisBrush, new RectangleF(x - 22f, plot.Bottom + 6f, 44f, 15f), centerSf);

            if (hourly[i].PrecipitationProbability >= 20)
            {
                g.DrawString($"{hourly[i].PrecipitationProbability}%", popFont, popBrush, new RectangleF(x - 18f, plot.Bottom + 19f, 36f, 12f), centerSf);
            }

            // Small point marker
            using var dotFill = new SolidBrush(Color.FromArgb(255, 15, 23, 42));
            using var dotPen = new Pen(palette.AccentPrimary, 1.8f);
            g.FillEllipse(dotFill, pts[i].X - 3f, pts[i].Y - 3f, 6f, 6f);
            g.DrawEllipse(dotPen, pts[i].X - 3f, pts[i].Y - 3f, 6f, 6f);
        }

        // Interactive hover crosshair + glass tooltip
        int hoverIdx = state.HoveredHourIndex;
        if (hoverIdx >= 0 && hoverIdx < hourly.Count)
        {
            var pt = pts[hoverIdx];
            var h = hourly[hoverIdx];

            using (var guidePen = new Pen(Color.FromArgb(145, 255, 255, 255), 1f) { DashStyle = DashStyle.Dash })
                g.DrawLine(guidePen, pt.X, plot.Top, pt.X, plot.Bottom);

            using (var glow = new SolidBrush(Color.FromArgb(90, palette.WarmColor)))
                g.FillEllipse(glow, pt.X - 9f, pt.Y - 9f, 18f, 18f);
            using (var core = new SolidBrush(Color.White))
            using (var ring = new Pen(palette.WarmColor, 2.2f))
            {
                g.FillEllipse(core, pt.X - 4.5f, pt.Y - 4.5f, 9f, 9f);
                g.DrawEllipse(ring, pt.X - 4.5f, pt.Y - 4.5f, 9f, 9f);
            }

            // Floating tooltip box
            float tipW = 172f;
            float tipH = 74f;
            float tipX = pt.X + 12f;
            if (tipX + tipW > plot.Right)
            {
                tipX = pt.X - tipW - 12f;
            }
            float tipY = Math.Clamp(pt.Y - tipH * 0.5f, plot.Top + 2f, plot.Bottom - tipH - 2f);
            var tipRect = new RectangleF(tipX, tipY, tipW, tipH);

            using var tipPath = WeatherDrawingHelpers.CreateRoundedRectPath(tipRect, 10f);
            using var tipBg = new SolidBrush(Color.FromArgb(232, 12, 20, 38));
            using var tipBorder = new Pen(palette.AccentPrimary, 1.2f);
            g.FillPath(tipBg, tipPath);
            g.DrawPath(tipBorder, tipPath);

            var info = WmoWeatherCatalog.Describe(h.WeatherCode, h.IsDay);
            using var tipTitle = new Font("Arial", 8.5f, FontStyle.Bold);
            using var tipBody = new Font("Arial", 7.8f, FontStyle.Regular);
            using var white = new SolidBrush(Color.White);
            using var sub = new SolidBrush(palette.TextSecondary);

            g.DrawString($"{h.Time:ddd HH:00}  ·  {state.FormatTempDecimal(h.TemperatureC)}", tipTitle, white, tipRect.X + 10f, tipRect.Y + 8f);
            g.DrawString($"{info.ShortTitle} · Feels {state.FormatTemp(h.ApparentTemperatureC)}", tipBody, sub, tipRect.X + 10f, tipRect.Y + 26f);
            g.DrawString($"Rain {h.PrecipitationProbability}% · Wind {state.FormatWind(h.WindSpeedKmh)}", tipBody, popBrush, tipRect.X + 10f, tipRect.Y + 42f);
            g.DrawString($"Humidity {h.HumidityPercent}% · UV {h.UvIndex:F1}", tipBody, axisBrush, tipRect.X + 10f, tipRect.Y + 56f);
        }

        return plot;
    }

    public static void DrawSevenDayForecastCard(
        Graphics g,
        RectangleF rect,
        WeatherSnapshot snapshot,
        DashboardInteractionState state,
        WeatherThemePalette palette,
        List<HitRegion> hitRegions)
    {
        WeatherDrawingHelpers.DrawGlassCard(
            g,
            rect,
            palette,
            radius: 16f,
            headerTitle: "7-Day Forecast",
            headerRight: "Thermal Range");

        var daily = snapshot.Daily;
        if (daily.Count == 0)
        {
            return;
        }

        double weekMin = daily.Min(d => d.TempMinC);
        double weekMax = daily.Max(d => d.TempMaxC);
        double weekSpan = Math.Max(1.0, weekMax - weekMin);

        float startY = rect.Y + 38f;
        float availH = rect.Height - 48f;
        float rowH = availH / daily.Count;

        using var dayFont = new Font("Arial", 9f, FontStyle.Bold);
        using var subFont = new Font("Arial", 7.5f, FontStyle.Regular);
        using var tempFont = new Font("Arial", 8.8f, FontStyle.Bold);
        using var primaryBrush = new SolidBrush(palette.TextPrimary);
        using var mutedBrush = new SolidBrush(palette.TextMuted);
        using var rainBrush = new SolidBrush(palette.RainColor);
        using var sepPen = new Pen(Color.FromArgb(35, 255, 255, 255), 1f);
        using var rightSf = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };
        using var leftSf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center };

        for (int i = 0; i < daily.Count; i++)
        {
            var d = daily[i];
            var rowRect = new RectangleF(rect.X + 10f, startY + i * rowH, rect.Width - 20f, rowH);
            bool isSelected = state.SelectedDayIndex == i;
            bool isHovered = state.HoveredAction == DashboardHitAction.SelectDay && state.HoveredPayloadIndex == i;

            if (isSelected || isHovered)
            {
                var hlRect = new RectangleF(rowRect.X, rowRect.Y + 2f, rowRect.Width, rowRect.Height - 4f);
                using var hlPath = WeatherDrawingHelpers.CreateRoundedRectPath(hlRect, 10f);
                using var hlBrush = new SolidBrush(isSelected ? Color.FromArgb(65, palette.AccentPrimary) : Color.FromArgb(35, 255, 255, 255));
                g.FillPath(hlBrush, hlPath);
            }

            if (i > 0)
            {
                g.DrawLine(sepPen, rowRect.X + 6f, rowRect.Y, rowRect.Right - 6f, rowRect.Y);
            }

            // Day name
            string dayName = i == 0 ? "Today" : d.Date.ToString("ddd");
            string condName = WmoWeatherCatalog.Describe(d.WeatherCode, isDay: true).ShortTitle;
            g.DrawString(dayName, dayFont, primaryBrush, rowRect.X + 8f, rowRect.Y + rowH * 0.20f);
            g.DrawString(condName, subFont, mutedBrush, rowRect.X + 8f, rowRect.Y + rowH * 0.54f);

            // Vector icon
            float iconS = MathF.Min(rowH - 8f, 32f);
            var iconRect = new RectangleF(rowRect.X + 94f, rowRect.Y + (rowH - iconS) * 0.5f, iconS, iconS);
            WeatherIconRenderer.DrawWeatherIcon(g, iconRect, d.WeatherCode, isDay: true, state.AnimationTime + i * 0.5f, detailed: false);

            // Rain probability badge
            if (d.PrecipitationProbabilityMax >= 15)
            {
                g.DrawString($"{d.PrecipitationProbabilityMax}%", subFont, rainBrush, new RectangleF(iconRect.Right + 2f, rowRect.Y, 34f, rowH), leftSf);
            }

            // Temperature bar: Low | [====gradient====] | High
            float rightEdge = rowRect.Right - 8f;
            float tempColW = 34f;
            float barRight = rightEdge - tempColW - 6f;
            float barLeft = MathF.Max(iconRect.Right + 40f, barRight - MathF.Min(115f, rowRect.Width * 0.28f));
            float barW = MathF.Max(36f, barRight - barLeft);
            float barY = rowRect.Y + (rowH - 7f) * 0.5f;

            // Low temp
            g.DrawString(state.FormatTemp(d.TempMinC, includeUnit: false), tempFont, mutedBrush, new RectangleF(barLeft - tempColW - 6f, rowRect.Y, tempColW, rowH), rightSf);

            // Track
            var trackRect = new RectangleF(barLeft, barY, barW, 7f);
            using (var trackPath = WeatherDrawingHelpers.CreateRoundedRectPath(trackRect, 3.5f))
            using (var trackBrush = new SolidBrush(Color.FromArgb(65, 15, 23, 42)))
            {
                g.FillPath(trackBrush, trackPath);
            }

            // Active gradient range pill
            float startFrac = (float)((d.TempMinC - weekMin) / weekSpan);
            float endFrac = (float)((d.TempMaxC - weekMin) / weekSpan);
            float fillX = barLeft + startFrac * barW;
            float fillW = MathF.Max(8f, (endFrac - startFrac) * barW);
            var fillRect = new RectangleF(fillX, barY, MathF.Min(fillW, barRight - fillX), 7f);
            using (var fillPath = WeatherDrawingHelpers.CreateRoundedRectPath(fillRect, 3.5f))
            using (var fillBrush = new LinearGradientBrush(
                       trackRect,
                       palette.CoolColor,
                       palette.WarmColor,
                       LinearGradientMode.Horizontal))
            {
                g.FillPath(fillBrush, fillPath);
            }

            // High temp
            g.DrawString(state.FormatTemp(d.TempMaxC, includeUnit: false), tempFont, primaryBrush, new RectangleF(barRight + 6f, rowRect.Y, tempColW, rowH), leftSf);

            hitRegions.Add(new HitRegion(rowRect.X, rowRect.Y, rowRect.Width, rowRect.Height, DashboardHitAction.SelectDay, i));
        }
    }
}
