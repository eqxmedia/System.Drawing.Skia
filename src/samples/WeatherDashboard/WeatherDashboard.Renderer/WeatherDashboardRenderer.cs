using System.Drawing;
using System.Drawing.Drawing2D;
using WeatherDashboard.Core;

namespace WeatherDashboard.Renderer;

internal static class WeatherDashboardRenderer
{
    public static (List<HitRegion> HitRegions, RectangleF HourlyPlot) Render(
        Graphics g,
        int width,
        int height,
        WeatherSnapshot snapshot,
        DashboardInteractionState state,
        string activeEngineName)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var hitRegions = new List<HitRegion>(24);
        var wmo = WmoWeatherCatalog.Describe(snapshot.Current.WeatherCode, snapshot.Current.IsDay);
        var palette = WeatherThemePalette.ForCondition(wmo.ConditionKind, snapshot.Current.IsDay);

        // 1. Dynamic atmospheric sky background
        DrawAtmosphericBackground(g, width, height, wmo.ConditionKind, snapshot.Current.IsDay, state.AnimationTime, palette);

        float pad = 16f;
        float topBarH = 66f;
        var toolbarRect = new RectangleF(pad, 12f, width - pad * 2f, topBarH);
        WeatherHeroRenderer.DrawTopToolbar(g, toolbarRect, snapshot, state, palette, hitRegions);

        // 2. Main responsive Bento Grid
        float contentTop = toolbarRect.Bottom + 10f;
        float footerH = 28f;
        float contentH = MathF.Max(340f, height - contentTop - footerH - 12f);
        float gap = 14f;
        float totalW = width - pad * 2f;

        float leftW = MathF.Round(totalW * 0.635f);
        float rightW = totalW - leftW - gap;
        float rightX = pad + leftW + gap;

        // Left column: Hero (29%) + 24h Chart (37%) + 3 Telemetry Gauges (34%)
        float heroH = MathF.Round((contentH - gap * 2f) * 0.29f);
        float chartH = MathF.Round((contentH - gap * 2f) * 0.37f);
        float bottomH = contentH - heroH - chartH - gap * 2f;

        var heroRect = new RectangleF(pad, contentTop, leftW, heroH);
        var chartRect = new RectangleF(pad, heroRect.Bottom + gap, leftW, chartH);

        WeatherHeroRenderer.DrawHeroCard(g, heroRect, snapshot, state, palette);
        var hourlyPlot = WeatherChartsRenderer.DrawHourlyChartCard(g, chartRect, snapshot, state, palette);

        // Bottom 3 instrument cards on the left
        float gaugeW = (leftW - gap * 2f) / 3f;
        float bottomY = chartRect.Bottom + gap;
        WeatherGaugesRenderer.DrawWindCompassCard(g, new RectangleF(pad, bottomY, gaugeW, bottomH), snapshot, state, palette);
        WeatherGaugesRenderer.DrawSolarPathCard(g, new RectangleF(pad + gaugeW + gap, bottomY, gaugeW, bottomH), snapshot, state, palette);
        WeatherGaugesRenderer.DrawBarometerCard(g, new RectangleF(pad + (gaugeW + gap) * 2f, bottomY, gaugeW, bottomH), snapshot, palette);

        // Right column: 7-Day Forecast (top 66%) + 2 bottom cards (UV/Humidity & AQI/Vis)
        float sevenDayH = heroH + gap + chartH;
        var sevenDayRect = new RectangleF(rightX, contentTop, rightW, sevenDayH);
        WeatherChartsRenderer.DrawSevenDayForecastCard(g, sevenDayRect, snapshot, state, palette, hitRegions);

        float rightCardW = (rightW - gap) * 0.5f;
        WeatherGaugesRenderer.DrawUvAndHumidityCard(g, new RectangleF(rightX, bottomY, rightCardW, bottomH), snapshot, palette);
        WeatherGaugesRenderer.DrawAirQualityAndVisibilityCard(g, new RectangleF(rightX + rightCardW + gap, bottomY, rightCardW, bottomH), snapshot, state, palette);

        // 3. Footer live engine performance HUD
        DrawFooterHud(g, new RectangleF(pad, height - footerH - 4f, totalW, footerH), state, activeEngineName, palette);

        return (hitRegions, hourlyPlot);
    }

    private static void DrawAtmosphericBackground(
        Graphics g,
        int width,
        int height,
        WeatherConditionKind kind,
        bool isDay,
        float animTime,
        WeatherThemePalette palette)
    {
        var fullRect = new RectangleF(0f, 0f, width, height);
        using (var skyBrush = new LinearGradientBrush(fullRect, palette.SkyTop, palette.SkyBottom, LinearGradientMode.Vertical))
        {
            skyBrush.InterpolationColors = new ColorBlend
            {
                Colors = [palette.SkyTop, palette.SkyMid, palette.SkyBottom],
                Positions = [0f, 0.52f, 1f],
            };
            g.FillRectangle(skyBrush, fullRect);
        }

        // Soft upper-left atmospheric light bloom
        var bloomRect = new RectangleF(-width * 0.12f, -height * 0.18f, width * 0.65f, height * 0.65f);
        using (var bp = new GraphicsPath())
        {
            bp.AddEllipse(bloomRect);
            using var bb = new PathGradientBrush(bp)
            {
                CenterColor = isDay
                    ? Color.FromArgb(42, palette.AccentPrimary)
                    : Color.FromArgb(36, palette.AccentSecondary),
                SurroundColors = [Color.FromArgb(0, palette.SkyTop)],
            };
            g.FillEllipse(bb, bloomRect);
        }

        // Subtle live weather ambience particles
        if (!isDay && kind is WeatherConditionKind.Clear or WeatherConditionKind.PartlyCloudy)
        {
            for (int i = 0; i < 28; i++)
            {
                float sx = ((i * 197 + 43) % 997) / 997f * width;
                float sy = ((i * 113 + 29) % 421) / 421f * (height * 0.55f);
                float alpha = 55f + 85f * MathF.Abs(MathF.Sin(animTime * 1.1f + i * 1.7f));
                using var star = new SolidBrush(Color.FromArgb((int)alpha, 241, 245, 249));
                g.FillEllipse(star, sx, sy, 2f, 2f);
            }
        }
        else if (kind is WeatherConditionKind.Rain or WeatherConditionKind.Drizzle or WeatherConditionKind.Showers or WeatherConditionKind.Thunderstorm)
        {
            using var rainPen = new Pen(Color.FromArgb(32, 186, 230, 253), 1f);
            for (int i = 0; i < 36; i++)
            {
                float rx = ((i * 173 + 19) % 991) / 991f * width;
                float phase = ((animTime * 0.9f) + (i * 0.13f)) % 1f;
                float ry = phase * height;
                g.DrawLine(rainPen, rx, ry, rx - 4f, ry + 16f);
            }
        }
        else if (kind == WeatherConditionKind.Snow)
        {
            for (int i = 0; i < 32; i++)
            {
                float baseX = ((i * 167 + 31) % 983) / 983f * width;
                float phase = ((animTime * 0.22f) + (i * 0.17f)) % 1f;
                float sx = baseX + MathF.Sin(animTime * 1.4f + i) * 14f;
                float sy = phase * height;
                using var flake = new SolidBrush(Color.FromArgb(65, 240, 249, 255));
                g.FillEllipse(flake, sx, sy, 3.5f, 3.5f);
            }
        }
    }

    private static void DrawFooterHud(
        Graphics g,
        RectangleF rect,
        DashboardInteractionState state,
        string activeEngineName,
        WeatherThemePalette palette)
    {
        using var font = new Font("Arial", 8f, FontStyle.Regular);
        using var boldFont = new Font("Arial", 8f, FontStyle.Bold);
        using var muted = new SolidBrush(palette.TextMuted);
        using var accent = new SolidBrush(palette.AccentPrimary);
        using var rightSf = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };
        using var leftSf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center };

        string leftText;
        if (state.EngineKind == WeatherEngineKind.SplitCompare)
        {
            string speedup = state.LastSkiaMs > 0.01 && state.LastGdiMs > 0.01
                ? $"{state.LastGdiMs / state.LastSkiaMs:F2}× faster"
                : "";
            leftText = $"100% System.Drawing Pipeline · Split View (Left: Native GDI+ {state.LastGdiMs:F2} ms | Right: Skia Shim {state.LastSkiaMs:F2} ms · {speedup} · Parity {state.LastSplitMatchPercent:F1}%)";
        }
        else
        {
            double ms = state.EngineKind == WeatherEngineKind.NativeGdiPlus ? state.LastGdiMs : state.LastSkiaMs;
            leftText = $"100% System.Drawing Pipeline · Active Engine: {activeEngineName} ({ms:F2} ms/frame · {state.CurrentFps:F0} FPS)";
        }

        g.DrawString(leftText, boldFont, accent, rect, leftSf);
        g.DrawString("Shortcuts: [E] Toggle Engine · [U] °C/°F · [/] Search City · [L] My Location · [R] Refresh", font, muted, rect, rightSf);
    }
}
