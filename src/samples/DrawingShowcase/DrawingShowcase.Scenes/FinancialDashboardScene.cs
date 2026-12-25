using System.Drawing;
using System.Drawing.Drawing2D;
using DrawingShowcase.Abstractions;

namespace DrawingShowcase.Scenes;

internal sealed class FinancialDashboardScene : IShowcaseScene
{
    public SceneDescriptor Descriptor { get; } = new(
        Id: "enterprise-dashboard",
        Title: "Enterprise Financial Analytics",
        Subtitle: "Real-world BI charting & KPI dashboard rendered 100% with System.Drawing",
        Category: SceneCategory.Enterprise,
        Description: "Demonstrates how legacy .NET charting, reporting, and telemetry dashboards built on System.Drawing.Common render identically on System.Drawing.Skia with zero code changes.",
        Highlights: ["LinearGradientBrush area fill", "Smooth cardinal spline trendline", "Multi-line KPI cards", "Dashed gridlines & crisp axes"],
        Parameters:
        [
            new("AntiAlias", "Anti-Aliasing", ParameterControlKind.Toggle),
            new("Tension", "Curve Tension", ParameterControlKind.Slider, 0.0, 1.5, 0.05),
            new("PaletteIndex", "Accent Theme", ParameterControlKind.Choice, Choices: ["Indigo", "Emerald", "Amber", "Rose"]),
        ],
        SourceCode: """
            // Rendered identically on System.Drawing.Common & System.Drawing.Skia
            using var areaBrush = new LinearGradientBrush(chartRect, Color.FromArgb(95, accent), Color.FromArgb(10, accent), LinearGradientMode.Vertical);
            using var path = new GraphicsPath();
            path.AddLine(pts[0].X, chartRect.Bottom, pts[0].X, pts[0].Y);
            path.AddCurve(pts, parameters.Tension);
            path.AddLine(pts[^1].X, pts[^1].Y, pts[^1].X, chartRect.Bottom);
            path.CloseFigure();
            g.FillPath(areaBrush, path);
            using var curvePen = new Pen(accent, 2.5f);
            g.DrawCurve(curvePen, pts, parameters.Tension);
            """);

    public string? Render(Graphics g, int width, int height, SceneParameters p)
    {
        bool dark = p.DarkTheme;
        Color accent = SceneHelpers.GetAccent(p.PaletteIndex, dark);
        g.Clear(dark ? Color.FromArgb(255, 11, 17, 32) : Color.FromArgb(255, 248, 250, 252));

        // Header bar
        Color hdrStart = dark ? Color.FromArgb(255, 24, 34, 54) : Color.FromArgb(255, 238, 242, 249);
        Color hdrEnd = dark ? Color.FromArgb(255, 15, 23, 42) : Color.FromArgb(255, 255, 255, 255);
        using (var hdrBrush = new LinearGradientBrush(new Rectangle(0, 0, width, 54), hdrStart, hdrEnd, LinearGradientMode.Horizontal))
        {
            g.FillRectangle(hdrBrush, 0, 0, width, 54);
        }

        using (var accentStrip = new SolidBrush(accent))
        {
            g.FillRectangle(accentStrip, 0, 0, width, 3);
        }

        using var titleFont = new Font("Arial", 12f, FontStyle.Bold);
        using var subFont = new Font("Arial", 8f, FontStyle.Regular);
        using var kpiValFont = new Font("Arial", 13f, FontStyle.Bold);
        using var whiteBrush = new SolidBrush(SceneHelpers.TextPrimary(dark));
        using var mutedBrush = new SolidBrush(SceneHelpers.TextSecondary(dark));
        using var greenBrush = new SolidBrush(dark ? Color.FromArgb(255, 52, 211, 153) : Color.FromArgb(255, 5, 150, 105));

        g.DrawString("PORTFOLIO PERFORMANCE · Q4 TELEMETRY", titleFont, whiteBrush, 18, 12);
        g.DrawString("Pure System.Drawing rendering pipeline (zero platform-specific APIs)", subFont, mutedBrush, 18, 33);

        // 3 KPI cards
        string[] kpiTitles = ["ARR RUN RATE", "RENDER THROUGHPUT", "PARITY SCORE"];
        string[] kpiValues = ["$4.82M", "1,420 fps", "99.8%"];
        string[] kpiDeltas = ["+24.6% YoY", "4.2x vs GDI+", "Cross-Platform"];
        int cardGap = 12;
        int cardW = (width - 36 - cardGap * 2) / 3;
        int cardY = 66;
        int cardH = 66;

        for (int i = 0; i < 3; i++)
        {
            int cx = 18 + i * (cardW + cardGap);
            using var cardBg = new SolidBrush(SceneHelpers.CardBg(dark));
            using var cardBorder = new Pen(SceneHelpers.CardBorder(dark), 1f);
            g.FillRectangle(cardBg, cx, cardY, cardW, cardH);
            g.DrawRectangle(cardBorder, cx, cardY, cardW, cardH);
            using var topBar = new SolidBrush(i == 0 ? accent : (i == 1 ? Color.FromArgb(255, 56, 189, 248) : Color.FromArgb(255, 52, 211, 153)));
            g.FillRectangle(topBar, cx, cardY, 3, cardH);

            g.DrawString(kpiTitles[i], subFont, mutedBrush, cx + 12, cardY + 8);
            g.DrawString(kpiValues[i], kpiValFont, whiteBrush, cx + 12, cardY + 24);
            g.DrawString(kpiDeltas[i], subFont, greenBrush, cx + 12, cardY + 46);
        }

        // Main chart panel
        var chartPanel = new Rectangle(18, 146, width - 36, height - 164);
        using (var panelBg = new SolidBrush(dark ? Color.FromArgb(255, 18, 27, 44) : Color.White))
        using (var panelBorder = new Pen(SceneHelpers.CardBorder(dark), 1f))
        {
            g.FillRectangle(panelBg, chartPanel);
            g.DrawRectangle(panelBorder, chartPanel);
        }

        var chartRect = new RectangleF(chartPanel.X + 46, chartPanel.Y + 28, chartPanel.Width - 64, chartPanel.Height - 58);

        // Horizontal dashed gridlines & Y-axis labels
        using (var gridPen = new Pen(Color.FromArgb(90, 100, 116, 139), 1f) { DashStyle = DashStyle.Dot })
        {
            for (int i = 0; i <= 4; i++)
            {
                float y = chartRect.Top + chartRect.Height * (i / 4f);
                g.DrawLine(gridPen, chartRect.Left, y, chartRect.Right, y);
                int val = 100 - i * 25;
                g.DrawString($"{val}k", subFont, mutedBrush, chartPanel.X + 10, y - 6);
            }
        }

        // Volume bars
        float[] volumes = [0.22f, 0.34f, 0.28f, 0.45f, 0.39f, 0.55f, 0.48f, 0.62f, 0.58f, 0.72f, 0.68f, 0.85f];
        float[] series = [0.24f, 0.31f, 0.28f, 0.42f, 0.49f, 0.44f, 0.58f, 0.64f, 0.61f, 0.76f, 0.82f, 0.91f];
        string[] months = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
        var pts = new PointF[series.Length];
        float stepX = chartRect.Width / (series.Length - 1);

        using (var volBrush = new SolidBrush(Color.FromArgb(55, 56, 189, 248)))
        {
            for (int i = 0; i < series.Length; i++)
            {
                float x = chartRect.Left + i * stepX;
                float y = chartRect.Bottom - series[i] * chartRect.Height;
                pts[i] = new PointF(x, y);

                float barH = volumes[i] * chartRect.Height * 0.35f;
                g.FillRectangle(volBrush, x - 6, chartRect.Bottom - barH, 12, barH);
                g.DrawString(months[i], subFont, mutedBrush, x - 10, chartRect.Bottom + 6);
            }
        }

        // Area gradient under cardinal spline
        using (var areaBrush = new LinearGradientBrush(chartRect, Color.FromArgb(120, accent), Color.FromArgb(12, accent), LinearGradientMode.Vertical))
        using (var areaPath = new GraphicsPath())
        {
            areaPath.AddLine(pts[0].X, chartRect.Bottom, pts[0].X, pts[0].Y);
            areaPath.AddCurve(pts, p.Tension);
            areaPath.AddLine(pts[^1].X, pts[^1].Y, pts[^1].X, chartRect.Bottom);
            areaPath.CloseFigure();
            g.FillPath(areaBrush, areaPath);
        }

        // Main spline curve + data points
        using (var curvePen = new Pen(accent, 2.5f) { LineJoin = LineJoin.Round })
        {
            g.DrawCurve(curvePen, pts, p.Tension);
        }

        using (var dotFill = new SolidBrush(dark ? Color.FromArgb(255, 15, 23, 42) : Color.White))
        using (var dotRing = new Pen(accent, 2f))
        {
            foreach (var pt in pts)
            {
                g.FillEllipse(dotFill, pt.X - 3.5f, pt.Y - 3.5f, 7f, 7f);
                g.DrawEllipse(dotRing, pt.X - 3.5f, pt.Y - 3.5f, 7f, 7f);
            }
        }

        g.DrawString("Monthly Revenue Velocity (Cardinal Spline + Gradient Fill)", subFont, whiteBrush, chartRect.Left, chartPanel.Y + 8);
        return $"12 data points, tension={p.Tension:F2}";
    }
}
