using System.Drawing;
using System.Drawing.Drawing2D;
using WeatherDashboard.Core;

namespace WeatherDashboard.Renderer;

internal static class WeatherHeroRenderer
{
    public static void DrawTopToolbar(
        Graphics g,
        RectangleF barRect,
        WeatherSnapshot snapshot,
        DashboardInteractionState state,
        WeatherThemePalette palette,
        List<HitRegion> hitRegions)
    {
        float x = barRect.X;
        float y = barRect.Y;
        float h = 34f;

        // Brand badge + live indicator
        using var brandFont = new Font("Arial", 12f, FontStyle.Bold);
        using var subFont = new Font("Arial", 8.5f, FontStyle.Regular);
        using var btnFont = new Font("Arial", 8.5f, FontStyle.Bold);
        using var pillFont = new Font("Arial", 8f, FontStyle.Bold);

        // Live pulsing dot
        float pulse = 0.6f + 0.4f * MathF.Sin(state.AnimationTime * 3.5f);
        Color dotColor = state.IsLoading
            ? Color.FromArgb(255, 251, 191, 36)
            : (snapshot.IsLiveData ? Color.FromArgb(255, 52, 211, 153) : Color.FromArgb(255, 248, 113, 113));
        using (var halo = new SolidBrush(Color.FromArgb((int)(90 * pulse), dotColor)))
            g.FillEllipse(halo, x, y + 9f, 16f, 16f);
        using (var core = new SolidBrush(dotColor))
            g.FillEllipse(core, x + 4f, y + 13f, 8f, 8f);

        using (var titleBrush = new SolidBrush(palette.TextPrimary))
            g.DrawString("ATMOS · System.Drawing Weather", brandFont, titleBrush, x + 22f, y + 7f);

        // Right-aligned Engine Toggle segmented control + Unit toggle
        float rightX = barRect.Right;

        // Unit toggle: [°C | °F]
        float unitW = 68f;
        var unitRect = new RectangleF(rightX - unitW, y + 2f, unitW, h - 4f);
        using (var unitPath = WeatherDrawingHelpers.CreateRoundedRectPath(unitRect, 9f))
        using (var unitBg = new SolidBrush(palette.PillBg))
        using (var unitBorder = new Pen(palette.CardBorder, 1f))
        {
            g.FillPath(unitBg, unitPath);
            g.DrawPath(unitBorder, unitPath);
        }

        var cRect = new RectangleF(unitRect.X + 2f, unitRect.Y + 2f, unitW * 0.5f - 3f, unitRect.Height - 4f);
        var fRect = new RectangleF(unitRect.X + unitW * 0.5f + 1f, unitRect.Y + 2f, unitW * 0.5f - 3f, unitRect.Height - 4f);
        WeatherDrawingHelpers.DrawPill(
            g,
            cRect,
            "°C",
            pillFont,
            state.Unit == TemperatureUnit.Celsius ? palette.PillActiveBg : (state.HoveredAction == DashboardHitAction.SelectCelsius ? palette.PillHoverBg : Color.Transparent),
            state.Unit == TemperatureUnit.Celsius ? Color.White : palette.TextSecondary,
            radius: 7f);
        WeatherDrawingHelpers.DrawPill(
            g,
            fRect,
            "°F",
            pillFont,
            state.Unit == TemperatureUnit.Fahrenheit ? palette.PillActiveBg : (state.HoveredAction == DashboardHitAction.SelectFahrenheit ? palette.PillHoverBg : Color.Transparent),
            state.Unit == TemperatureUnit.Fahrenheit ? Color.White : palette.TextSecondary,
            radius: 7f);
        hitRegions.Add(new HitRegion(cRect.X, cRect.Y, cRect.Width, cRect.Height, DashboardHitAction.SelectCelsius));
        hitRegions.Add(new HitRegion(fRect.X, fRect.Y, fRect.Width, fRect.Height, DashboardHitAction.SelectFahrenheit));

        rightX -= unitW + 10f;

        // Engine Switcher: [Skia Shim | Native GDI+ | Split]
        float engW = state.IsNativeGdiAvailable ? 264f : 112f;
        var engRect = new RectangleF(rightX - engW, y + 2f, engW, h - 4f);
        using (var engPath = WeatherDrawingHelpers.CreateRoundedRectPath(engRect, 9f))
        using (var engBg = new SolidBrush(palette.PillBg))
        using (var engBorder = new Pen(palette.CardBorder, 1f))
        {
            g.FillPath(engBg, engPath);
            g.DrawPath(engBorder, engPath);
        }

        if (state.IsNativeGdiAvailable)
        {
            float segW = (engW - 6f) / 3f;
            var skiaRect = new RectangleF(engRect.X + 2f, engRect.Y + 2f, segW, engRect.Height - 4f);
            var gdiRect = new RectangleF(engRect.X + 3f + segW, engRect.Y + 2f, segW, engRect.Height - 4f);
            var splitRect = new RectangleF(engRect.X + 4f + segW * 2f, engRect.Y + 2f, segW, engRect.Height - 4f);

            WeatherDrawingHelpers.DrawPill(
                g,
                skiaRect,
                "Skia Shim",
                pillFont,
                state.EngineKind == WeatherEngineKind.SkiaShim ? Color.FromArgb(240, 16, 185, 129) : (state.HoveredAction == DashboardHitAction.SelectSkiaEngine ? palette.PillHoverBg : Color.Transparent),
                state.EngineKind == WeatherEngineKind.SkiaShim ? Color.White : palette.TextSecondary,
                radius: 7f);
            WeatherDrawingHelpers.DrawPill(
                g,
                gdiRect,
                "Native GDI+",
                pillFont,
                state.EngineKind == WeatherEngineKind.NativeGdiPlus ? Color.FromArgb(240, 59, 130, 246) : (state.HoveredAction == DashboardHitAction.SelectNativeEngine ? palette.PillHoverBg : Color.Transparent),
                state.EngineKind == WeatherEngineKind.NativeGdiPlus ? Color.White : palette.TextSecondary,
                radius: 7f);
            WeatherDrawingHelpers.DrawPill(
                g,
                splitRect,
                "Split View",
                pillFont,
                state.EngineKind == WeatherEngineKind.SplitCompare ? Color.FromArgb(240, 139, 92, 246) : (state.HoveredAction == DashboardHitAction.SelectSplitCompare ? palette.PillHoverBg : Color.Transparent),
                state.EngineKind == WeatherEngineKind.SplitCompare ? Color.White : palette.TextSecondary,
                radius: 7f);

            hitRegions.Add(new HitRegion(skiaRect.X, skiaRect.Y, skiaRect.Width, skiaRect.Height, DashboardHitAction.SelectSkiaEngine));
            hitRegions.Add(new HitRegion(gdiRect.X, gdiRect.Y, gdiRect.Width, gdiRect.Height, DashboardHitAction.SelectNativeEngine));
            hitRegions.Add(new HitRegion(splitRect.X, splitRect.Y, splitRect.Width, splitRect.Height, DashboardHitAction.SelectSplitCompare));
        }
        else
        {
            var skiaRect = new RectangleF(engRect.X + 2f, engRect.Y + 2f, engW - 4f, engRect.Height - 4f);
            WeatherDrawingHelpers.DrawPill(g, skiaRect, "Skia Shim", pillFont, Color.FromArgb(235, 16, 185, 129), Color.White, radius: 7f);
        }

        rightX -= engW + 10f;

        // Refresh button
        float refW = 70f;
        var refRect = new RectangleF(rightX - refW, y + 2f, refW, h - 4f);
        WeatherDrawingHelpers.DrawPill(
            g,
            refRect,
            state.IsLoading ? "Sync..." : "Refresh",
            btnFont,
            state.HoveredAction == DashboardHitAction.RefreshWeather ? palette.PillHoverBg : palette.PillBg,
            palette.TextPrimary,
            palette.CardBorder,
            radius: 9f);
        hitRegions.Add(new HitRegion(refRect.X, refRect.Y, refRect.Width, refRect.Height, DashboardHitAction.RefreshWeather));

        rightX -= refW + 8f;

        // Auto-Locate button
        float locW = 86f;
        var locRect = new RectangleF(rightX - locW, y + 2f, locW, h - 4f);
        WeatherDrawingHelpers.DrawPill(
            g,
            locRect,
            "My Location",
            btnFont,
            state.HoveredAction == DashboardHitAction.AutoLocate ? palette.PillHoverBg : palette.PillBg,
            palette.AccentPrimary,
            palette.CardBorder,
            radius: 9f);
        hitRegions.Add(new HitRegion(locRect.X, locRect.Y, locRect.Width, locRect.Height, DashboardHitAction.AutoLocate));

        rightX -= locW + 10f;

        // Search box (occupies remaining center space)
        float searchLeft = x + 295f;
        float searchW = MathF.Max(130f, MathF.Min(260f, rightX - searchLeft));
        if (searchW >= 120f)
        {
            var searchRect = new RectangleF(rightX - searchW, y + 2f, searchW, h - 4f);
            using var sPath = WeatherDrawingHelpers.CreateRoundedRectPath(searchRect, 9f);
            using var sBg = new SolidBrush(state.IsSearchFocused ? Color.FromArgb(195, 15, 23, 48) : palette.PillBg);
            using var sPen = new Pen(state.IsSearchFocused ? palette.AccentPrimary : palette.CardBorder, state.IsSearchFocused ? 1.5f : 1f);
            g.FillPath(sBg, sPath);
            g.DrawPath(sPen, sPath);

            // Magnifier icon
            using var iconPen = new Pen(palette.TextMuted, 1.5f);
            g.DrawEllipse(iconPen, searchRect.X + 10f, searchRect.Y + 8f, 9f, 9f);
            g.DrawLine(iconPen, searchRect.X + 17.5f, searchRect.Y + 15.5f, searchRect.X + 21f, searchRect.Y + 19f);

            string displayQuery;
            Color queryColor;
            if (state.IsSearchFocused)
            {
                bool caret = ((int)(state.AnimationTime * 2f) % 2) == 0;
                displayQuery = state.SearchQuery + (caret ? "|" : "");
                queryColor = palette.TextPrimary;
            }
            else if (!string.IsNullOrEmpty(state.SearchQuery))
            {
                displayQuery = state.SearchQuery;
                queryColor = palette.TextPrimary;
            }
            else
            {
                displayQuery = "Search city... (press /)";
                queryColor = palette.TextMuted;
            }

            using var qBrush = new SolidBrush(queryColor);
            using var qSf = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
            g.DrawString(displayQuery, subFont, qBrush, new RectangleF(searchRect.X + 27f, searchRect.Y, searchRect.Width - 34f, searchRect.Height), qSf);
            hitRegions.Add(new HitRegion(searchRect.X, searchRect.Y, searchRect.Width, searchRect.Height, DashboardHitAction.FocusSearch));
        }

        // Second row: Quick preset city pills + live status message
        float stripY = y + h + 6f;
        float cx = x;
        using var chipFont = new Font("Arial", 7.8f, FontStyle.Bold);
        var presets = FallbackWeatherFactory.PresetCities;
        for (int i = 0; i < presets.Count; i++)
        {
            var city = presets[i];
            bool isSelected = string.Equals(snapshot.Location.City, city.City, StringComparison.OrdinalIgnoreCase);
            bool isHovered = state.HoveredAction == DashboardHitAction.SelectPresetCity && state.HoveredPayloadIndex == i;
            float cw = g.MeasureString(city.City, chipFont).Width + 18f;
            var chipRect = new RectangleF(cx, stripY, cw, 22f);
            WeatherDrawingHelpers.DrawPill(
                g,
                chipRect,
                city.City,
                chipFont,
                isSelected ? palette.PillActiveBg : (isHovered ? palette.PillHoverBg : Color.FromArgb(95, palette.PillBg)),
                isSelected ? Color.White : palette.TextSecondary,
                isSelected ? Color.FromArgb(140, 255, 255, 255) : Color.FromArgb(55, palette.CardBorder),
                radius: 11f);
            hitRegions.Add(new HitRegion(chipRect.X, chipRect.Y, chipRect.Width, chipRect.Height, DashboardHitAction.SelectPresetCity, i, city.City));
            cx += cw + 6f;
        }

        // Status text on the right side of the preset strip
        string statusRight = $"{snapshot.SourceLabel} · Updated {snapshot.FetchedUtc.ToLocalTime():HH:mm:ss} · {state.StatusMessage}";
        using var statusBrush = new SolidBrush(palette.TextMuted);
        using var statusSf = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
        g.DrawString(statusRight, subFont, statusBrush, new RectangleF(cx + 8f, stripY, MathF.Max(80f, barRect.Right - cx - 8f), 22f), statusSf);
    }

    public static void DrawHeroCard(
        Graphics g,
        RectangleF rect,
        WeatherSnapshot snapshot,
        DashboardInteractionState state,
        WeatherThemePalette palette)
    {
        WeatherDrawingHelpers.DrawGlassCard(g, rect, palette, radius: 16f);

        var cur = snapshot.Current;
        var wmo = WmoWeatherCatalog.Describe(cur.WeatherCode, cur.IsDay);
        var today = snapshot.Daily.Count > 0 ? snapshot.Daily[0] : null;

        // Subtle ambient glow behind weather icon
        float iconSize = MathF.Min(rect.Height - 28f, 132f);
        var iconRect = new RectangleF(rect.X + 18f, rect.Y + (rect.Height - iconSize) * 0.5f, iconSize, iconSize);
        WeatherIconRenderer.DrawWeatherIcon(g, iconRect, cur.WeatherCode, cur.IsDay, state.AnimationTime, detailed: true);

        // Temperature & location block
        float textX = iconRect.Right + 16f;
        using var cityFont = new Font("Arial", 16f, FontStyle.Bold);
        using var metaFont = new Font("Arial", 8.5f, FontStyle.Regular);
        using var bigTempFont = new Font("Arial", MathF.Min(46f, rect.Height * 0.25f), FontStyle.Bold);
        using var condFont = new Font("Arial", 12.5f, FontStyle.Bold);
        using var statLabelFont = new Font("Arial", 7.5f, FontStyle.Bold);
        using var statValFont = new Font("Arial", 10.5f, FontStyle.Bold);

        using var primaryBrush = new SolidBrush(palette.TextPrimary);
        using var secondaryBrush = new SolidBrush(palette.TextSecondary);
        using var mutedBrush = new SolidBrush(palette.TextMuted);
        using var accentBrush = new SolidBrush(palette.AccentPrimary);

        bool showQuickColumn = rect.Width > 540f;
        float quickW = 165f;
        float maxHeaderW = showQuickColumn
            ? (rect.Right - quickW - 28f) - textX
            : (rect.Right - 16f) - textX;

        string locBadge = snapshot.Location.IsAutoDetected ? "CURRENT LOCATION" : "SELECTED CITY";
        using var noWrapEllipsis = new StringFormat
        {
            FormatFlags = StringFormatFlags.NoWrap,
            Trimming = StringTrimming.EllipsisCharacter,
        };
        g.DrawString(
            $"{locBadge}  ·  {snapshot.Location.Latitude:F2}°, {snapshot.Location.Longitude:F2}°  ·  {cur.LocalTime:ddd, MMM d · HH:mm}",
            statLabelFont,
            accentBrush,
            new RectangleF(textX, rect.Y + 15f, MathF.Max(80f, maxHeaderW), 16f),
            noWrapEllipsis);

        string displayName = snapshot.Location.DisplayName;
        float measuredCityW = g.MeasureString(displayName, cityFont).Width;
        using var fittedCityFont = measuredCityW > maxHeaderW
            ? new Font("Arial", 13f, FontStyle.Bold)
            : new Font("Arial", 16f, FontStyle.Bold);
        g.DrawString(
            displayName,
            fittedCityFont,
            primaryBrush,
            new RectangleF(textX, rect.Y + 30f, MathF.Max(80f, maxHeaderW), 26f),
            noWrapEllipsis);

        string tempText = state.FormatTemp(cur.TemperatureC);
        g.DrawString(tempText, bigTempFont, primaryBrush, textX - 2f, rect.Y + 58f);
        float tempW = g.MeasureString(tempText, bigTempFont).Width;

        float condX = textX + tempW + 12f;
        float condY = rect.Y + 68f;
        float maxCondW = MathF.Max(80f, (showQuickColumn ? rect.Right - quickW - 28f : rect.Right - 16f) - condX);
        g.DrawString(wmo.Title, condFont, primaryBrush, new RectangleF(condX, condY, maxCondW, 22f), noWrapEllipsis);
        g.DrawString($"Feels like {state.FormatTempDecimal(cur.ApparentTemperatureC)}", metaFont, secondaryBrush, new RectangleF(condX, condY + 23f, maxCondW, 16f), noWrapEllipsis);

        if (today is not null)
        {
            string hiLo = $"High {state.FormatTemp(today.TempMaxC)}   ·   Low {state.FormatTemp(today.TempMinC)}";
            g.DrawString(hiLo, metaFont, mutedBrush, new RectangleF(condX, condY + 40f, maxCondW, 16f), noWrapEllipsis);
        }

        // Right-side vertical quick telemetry column inside the hero card (if space permits)
        if (showQuickColumn)
        {
            float qx = rect.Right - quickW - 16f;
            float qy = rect.Y + 18f;
            float qh = (rect.Height - 48f) / 3f;

            DrawQuickChip(g, new RectangleF(qx, qy, quickW, qh), "PRECIPITATION", $"{cur.PrecipitationMm:F1} mm/h", palette.RainColor, statLabelFont, statValFont, palette);
            DrawQuickChip(g, new RectangleF(qx, qy + qh + 6f, quickW, qh), "CLOUD COVER", $"{cur.CloudCoverPercent}%", palette.TextSecondary, statLabelFont, statValFont, palette);
            DrawQuickChip(g, new RectangleF(qx, qy + (qh + 6f) * 2f, quickW, qh), "DEW POINT", state.FormatTempDecimal(cur.DewPointC), palette.CoolColor, statLabelFont, statValFont, palette);
        }
    }

    private static void DrawQuickChip(
        Graphics g,
        RectangleF rect,
        string label,
        string value,
        Color accent,
        Font labelFont,
        Font valueFont,
        WeatherThemePalette palette)
    {
        using var path = WeatherDrawingHelpers.CreateRoundedRectPath(rect, 9f);
        using var bg = new SolidBrush(Color.FromArgb(95, 10, 18, 36));
        using var border = new Pen(Color.FromArgb(45, 255, 255, 255), 1f);
        g.FillPath(bg, path);
        g.DrawPath(border, path);

        using var bar = new SolidBrush(accent);
        g.FillRectangle(bar, rect.X + 8f, rect.Y + 9f, 3f, rect.Height - 18f);

        using var lblBrush = new SolidBrush(palette.TextMuted);
        using var valBrush = new SolidBrush(palette.TextPrimary);
        g.DrawString(label, labelFont, lblBrush, rect.X + 18f, rect.Y + 6f);
        g.DrawString(value, valueFont, valBrush, rect.X + 18f, rect.Y + rect.Height * 0.45f);
    }
}
