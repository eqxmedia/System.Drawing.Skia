using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace BannerGenerator;

internal static class BannerRenderer
{
    public const int BannerWidth = 1280;
    public const int BannerHeight = 400;

    public static void RenderToFile(string outputPath)
    {
        string? directory = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using var bitmap = new Bitmap(BannerWidth, BannerHeight, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.Clear(Color.Transparent);

            var cardBounds = new RectangleF(0.5f, 0.5f, BannerWidth - 1f, BannerHeight - 1f);
            using GraphicsPath cardPath = CreateRoundedRect(cardBounds, 18f);
            g.SetClip(cardPath);

            DrawBackground(g);
            DrawLeftHeroColumn(g);
            DrawRightPreviewCard(g);

            g.ResetClip();
            using var outerBorderPen = new Pen(Color.FromArgb(90, 148, 163, 184), 1.5f);
            g.DrawPath(outerBorderPen, cardPath);
        }

        bitmap.Save(outputPath, ImageFormat.Png);
    }

    private static void DrawBackground(Graphics g)
    {
        var fullRect = new RectangleF(0, 0, BannerWidth, BannerHeight);
        using (var bgBrush = new LinearGradientBrush(
            fullRect,
            Color.FromArgb(255, 10, 15, 30),
            Color.FromArgb(255, 24, 24, 62),
            LinearGradientMode.ForwardDiagonal))
        {
            var blend = new ColorBlend
            {
                Positions = [0.0f, 0.52f, 1.0f],
                Colors =
                [
                    Color.FromArgb(255, 9, 14, 28),
                    Color.FromArgb(255, 15, 23, 46),
                    Color.FromArgb(255, 28, 22, 66),
                ],
            };
            bgBrush.InterpolationColors = blend;
            g.FillRectangle(bgBrush, fullRect);
        }

        DrawRadialGlow(g, new RectangleF(760, -140, 620, 520), Color.FromArgb(58, 56, 189, 248));
        DrawRadialGlow(g, new RectangleF(-120, 160, 520, 380), Color.FromArgb(46, 129, 140, 248));
        DrawRadialGlow(g, new RectangleF(940, 200, 420, 320), Color.FromArgb(40, 52, 211, 153));

        // Subtle engineering grid
        using var gridPen = new Pen(Color.FromArgb(14, 148, 163, 184), 1f);
        for (int x = 32; x < BannerWidth; x += 32)
        {
            g.DrawLine(gridPen, x, 0, x, BannerHeight);
        }

        for (int y = 32; y < BannerHeight; y += 32)
        {
            g.DrawLine(gridPen, 0, y, BannerWidth, y);
        }
    }

    private static void DrawRadialGlow(Graphics g, RectangleF bounds, Color centerColor)
    {
        using var ellipsePath = new GraphicsPath();
        ellipsePath.AddEllipse(bounds);
        using var glow = new PathGradientBrush(ellipsePath)
        {
            CenterColor = centerColor,
            SurroundColors = [Color.FromArgb(0, centerColor.R, centerColor.G, centerColor.B)],
        };
        g.FillPath(glow, ellipsePath);
    }

    private static void DrawLeftHeroColumn(Graphics g)
    {
        const float LeftX = 52f;

        // Top eyebrow pill
        DrawPill(
            g,
            new RectangleF(LeftX, 38f, 296f, 28f),
            "PURE SKIASHARP  \u2022  ZERO LIBGDIPLUS  \u2022  .NET 8 - 11",
            Color.FromArgb(34, 56, 189, 248),
            Color.FromArgb(120, 56, 189, 248),
            Color.FromArgb(255, 125, 211, 252),
            9.2f);

        // Hero title: "System.Drawing" in crisp white + ".Skia" in sky-to-violet gradient
        using var titleFont = new Font("Segoe UI", 40f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var titleFormat = new StringFormat(StringFormat.GenericTypographic);
        const string Prefix = "System.Drawing";
        const string Suffix = ".Skia";

        SizeF prefixSize = g.MeasureString(Prefix, titleFont, new PointF(LeftX, 82f), titleFormat);
        g.DrawString(Prefix, titleFont, Brushes.White, new PointF(LeftX, 82f), titleFormat);

        var suffixRect = new RectangleF(LeftX + prefixSize.Width - 2f, 82f, 160f, 56f);
        using var accentBrush = new LinearGradientBrush(
            suffixRect,
            Color.FromArgb(255, 56, 189, 248),
            Color.FromArgb(255, 167, 139, 250),
            LinearGradientMode.Horizontal);
        g.DrawString(Suffix, titleFont, accentBrush, new PointF(LeftX + prefixSize.Width - 2f, 82f), titleFormat);

        // Primary & secondary taglines
        using var taglineFont = new Font("Segoe UI", 18.5f, FontStyle.Regular, GraphicsUnit.Pixel);
        using var subFont = new Font("Segoe UI", 13.5f, FontStyle.Regular, GraphicsUnit.Pixel);
        using var taglineBrush = new SolidBrush(Color.FromArgb(255, 226, 232, 240));
        using var subBrush = new SolidBrush(Color.FromArgb(255, 148, 163, 184));

        g.DrawString("Keep your System.Drawing code. Ship it everywhere .NET runs.", taglineFont, taglineBrush, LeftX, 146f);
        g.DrawString("Drop-in System.Drawing.Common replacement, including unmodified WinForms & 3rd-party NuGet libraries.", subFont, subBrush, LeftX, 178f);

        // 4 KPI metric cards
        const float CardY = 228f;
        const float CardW = 166f;
        const float CardH = 92f;
        const float Gap = 14f;

        DrawKpiCard(g, new RectangleF(LeftX + ((CardW + Gap) * 0), CardY, CardW, CardH), "100%", "API Parity", "182 types, 0 stubs", Color.FromArgb(255, 56, 189, 248));
        DrawKpiCard(g, new RectangleF(LeftX + ((CardW + Gap) * 1), CardY, CardW, CardH), "97.3%+", "GDI+ Parity", "CI-gated (52 views)", Color.FromArgb(255, 52, 211, 153));
        DrawKpiCard(g, new RectangleF(LeftX + ((CardW + Gap) * 2), CardY, CardW, CardH), "1.4x - 4.9x", "Faster", "vs. Windows GDI+", Color.FromArgb(255, 251, 191, 36));
        DrawKpiCard(g, new RectangleF(LeftX + ((CardW + Gap) * 3), CardY, CardW, CardH), "10+", "Targets", "OS, Mobile & WASM", Color.FromArgb(255, 167, 139, 250));

        // Bottom dogfooding stamp
        using var stampFont = new Font("Segoe UI", 11f, FontStyle.Regular, GraphicsUnit.Pixel);
        using var stampBrush = new SolidBrush(Color.FromArgb(200, 148, 163, 184));
        using var dotBrush = new SolidBrush(Color.FromArgb(255, 52, 211, 153));
        g.FillEllipse(dotBrush, LeftX + 2f, 349f, 7f, 7f);
        g.DrawString(
            "Banner rendered 100% by System.Drawing.Skia  \u2022  NativeAOT Ready  \u2022  750+ Tests (>85% Coverage)",
            stampFont,
            stampBrush,
            LeftX + 16f,
            344f);
    }

    private static void DrawKpiCard(
        Graphics g,
        RectangleF rect,
        string metric,
        string label,
        string detail,
        Color accent)
    {
        using GraphicsPath path = CreateRoundedRect(rect, 10f);
        using var bgBrush = new SolidBrush(Color.FromArgb(145, 15, 23, 42));
        using var borderPen = new Pen(Color.FromArgb(65, 148, 163, 184), 1f);
        g.FillPath(bgBrush, path);
        g.DrawPath(borderPen, path);

        // Top accent bar
        using var barBrush = new SolidBrush(accent);
        g.FillRectangle(barBrush, rect.X + 14f, rect.Y + 1f, 40f, 3f);

        using var metricFont = new Font("Segoe UI", 22f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var labelFont = new Font("Segoe UI", 12f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var detailFont = new Font("Segoe UI", 10.5f, FontStyle.Regular, GraphicsUnit.Pixel);
        using var metricBrush = new SolidBrush(Color.White);
        using var labelBrush = new SolidBrush(accent);
        using var detailBrush = new SolidBrush(Color.FromArgb(255, 148, 163, 184));

        g.DrawString(metric, metricFont, metricBrush, rect.X + 14f, rect.Y + 14f);
        g.DrawString(label, labelFont, labelBrush, rect.X + 14f, rect.Y + 46f);
        g.DrawString(detail, detailFont, detailBrush, rect.X + 14f, rect.Y + 66f);
    }

    private static void DrawRightPreviewCard(Graphics g)
    {
        var panelRect = new RectangleF(804f, 36f, 428f, 328f);
        using GraphicsPath panelPath = CreateRoundedRect(panelRect, 14f);
        using var panelBg = new LinearGradientBrush(
            panelRect,
            Color.FromArgb(215, 15, 23, 42),
            Color.FromArgb(225, 17, 24, 54),
            LinearGradientMode.Vertical);
        using var panelBorder = new Pen(Color.FromArgb(95, 148, 163, 184), 1.2f);
        g.FillPath(panelBg, panelPath);
        g.DrawPath(panelBorder, panelPath);

        // Window chrome header
        using var dotRed = new SolidBrush(Color.FromArgb(255, 248, 113, 113));
        using var dotAmber = new SolidBrush(Color.FromArgb(255, 251, 191, 36));
        using var dotGreen = new SolidBrush(Color.FromArgb(255, 52, 211, 153));
        g.FillEllipse(dotRed, panelRect.X + 16f, panelRect.Y + 15f, 9f, 9f);
        g.FillEllipse(dotAmber, panelRect.X + 31f, panelRect.Y + 15f, 9f, 9f);
        g.FillEllipse(dotGreen, panelRect.X + 46f, panelRect.Y + 15f, 9f, 9f);

        using var headerFont = new Font("Segoe UI", 11f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var headerBrush = new SolidBrush(Color.FromArgb(255, 148, 163, 184));
        g.DrawString("Graphics.FromImage  \u2022  Vector & Parity Preview", headerFont, headerBrush, panelRect.X + 68f, panelRect.Y + 12f);

        using var dividerPen = new Pen(Color.FromArgb(45, 148, 163, 184), 1f);
        g.DrawLine(dividerPen, panelRect.X + 12f, panelRect.Y + 36f, panelRect.Right - 12f, panelRect.Y + 36f);

        // Top half: Smooth spline performance chart
        DrawSplineChart(g, new RectangleF(panelRect.X + 20f, panelRect.Y + 50f, panelRect.Width - 40f, 118f));

        // Bottom-left: Radial parity gauge
        DrawRadialGauge(g, new RectangleF(panelRect.X + 24f, panelRect.Y + 184f, 126f, 126f));

        // Bottom-right: Platform target pills
        DrawPlatformGrid(g, panelRect.X + 168f, panelRect.Y + 188f);
    }

    private static void DrawSplineChart(Graphics g, RectangleF area)
    {
        using var dashPen = new Pen(Color.FromArgb(35, 148, 163, 184), 1f) { DashStyle = DashStyle.Dash };
        for (int i = 0; i <= 3; i++)
        {
            float y = area.Y + (area.Height * i / 3f);
            g.DrawLine(dashPen, area.X, y, area.Right, y);
        }

        PointF[] points =
        [
            new(area.X + 0f, area.Bottom - 26f),
            new(area.X + (area.Width * 0.16f), area.Bottom - 54f),
            new(area.X + (area.Width * 0.33f), area.Bottom - 44f),
            new(area.X + (area.Width * 0.52f), area.Bottom - 84f),
            new(area.X + (area.Width * 0.72f), area.Bottom - 70f),
            new(area.X + (area.Width * 0.88f), area.Bottom - 104f),
            new(area.Right, area.Bottom - 112f),
        ];

        using var areaPath = new GraphicsPath();
        areaPath.AddCurve(points, 0.45f);
        areaPath.AddLine(points[^1], new PointF(area.Right, area.Bottom));
        areaPath.AddLine(new PointF(area.Right, area.Bottom), new PointF(area.X, area.Bottom));
        areaPath.CloseFigure();

        using var fillBrush = new LinearGradientBrush(
            area,
            Color.FromArgb(110, 56, 189, 248),
            Color.FromArgb(8, 56, 189, 248),
            LinearGradientMode.Vertical);
        g.FillPath(fillBrush, areaPath);

        using var glowPen = new Pen(Color.FromArgb(90, 56, 189, 248), 6f) { LineJoin = LineJoin.Round };
        using var linePen = new Pen(Color.FromArgb(255, 56, 189, 248), 2.5f) { LineJoin = LineJoin.Round };
        g.DrawCurve(glowPen, points, 0.45f);
        g.DrawCurve(linePen, points, 0.45f);

        // Secondary GDI+ baseline comparison curve
        PointF[] gdiPoints =
        [
            new(area.X + 0f, area.Bottom - 14f),
            new(area.X + (area.Width * 0.25f), area.Bottom - 28f),
            new(area.X + (area.Width * 0.55f), area.Bottom - 36f),
            new(area.X + (area.Width * 0.80f), area.Bottom - 32f),
            new(area.Right, area.Bottom - 42f),
        ];
        using var gdiPen = new Pen(Color.FromArgb(160, 167, 139, 250), 1.8f) { DashStyle = DashStyle.Dot };
        g.DrawCurve(gdiPen, gdiPoints, 0.45f);

        using var nodeFill = new SolidBrush(Color.White);
        using var nodeRing = new Pen(Color.FromArgb(255, 56, 189, 248), 2f);
        foreach (PointF pt in points)
        {
            g.FillEllipse(nodeFill, pt.X - 3.5f, pt.Y - 3.5f, 7f, 7f);
            g.DrawEllipse(nodeRing, pt.X - 3.5f, pt.Y - 3.5f, 7f, 7f);
        }

        using var legendFont = new Font("Segoe UI", 10f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var skiaLegend = new SolidBrush(Color.FromArgb(255, 125, 211, 252));
        using var gdiLegend = new SolidBrush(Color.FromArgb(255, 196, 181, 253));
        g.DrawString("Skia Throughput", legendFont, skiaLegend, area.X + 4f, area.Y + 2f);
        g.DrawString("GDI+ Baseline", legendFont, gdiLegend, area.X + 104f, area.Y + 2f);
    }

    private static void DrawRadialGauge(Graphics g, RectangleF bounds)
    {
        var outer = new RectangleF(bounds.X + 7f, bounds.Y + 7f, bounds.Width - 14f, bounds.Height - 14f);
        var inner = new RectangleF(bounds.X + 21f, bounds.Y + 21f, bounds.Width - 42f, bounds.Height - 42f);

        using var trackPen = new Pen(Color.FromArgb(40, 148, 163, 184), 9f);
        g.DrawEllipse(trackPen, outer);
        g.DrawEllipse(trackPen, inner);

        using var outerArcPen = new Pen(Color.FromArgb(255, 52, 211, 153), 9f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Triangle,
        };
        g.DrawArc(outerArcPen, outer, -90f, 342f);

        using var innerArcPen = new Pen(Color.FromArgb(255, 56, 189, 248), 7f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
        };
        g.DrawArc(innerArcPen, inner, -90f, 305f);

        using var valFont = new Font("Segoe UI", 16f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var capFont = new Font("Segoe UI", 9.5f, FontStyle.Regular, GraphicsUnit.Pixel);
        using var centerFmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var capBrush = new SolidBrush(Color.FromArgb(255, 148, 163, 184));

        g.DrawString("97.3%", valFont, Brushes.White, new RectangleF(bounds.X, bounds.Y + 37f, bounds.Width, 30f), centerFmt);
        g.DrawString("PARITY", capFont, capBrush, new RectangleF(bounds.X, bounds.Y + 64f, bounds.Width, 20f), centerFmt);
    }

    private static void DrawPlatformGrid(Graphics g, float startX, float startY)
    {
        using var titleFont = new Font("Segoe UI", 11f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var titleBrush = new SolidBrush(Color.FromArgb(255, 203, 213, 225));
        g.DrawString("Cross-Platform Targets", titleFont, titleBrush, startX, startY);

        (string Label, Color Accent)[] targets =
        [
            ("Windows", Color.FromArgb(255, 56, 189, 248)),
            ("Linux", Color.FromArgb(255, 52, 211, 153)),
            ("macOS", Color.FromArgb(255, 167, 139, 250)),
            ("FreeBSD", Color.FromArgb(255, 248, 113, 113)),
            ("Android", Color.FromArgb(255, 74, 222, 128)),
            ("iOS", Color.FromArgb(255, 125, 211, 252)),
            ("tvOS", Color.FromArgb(255, 192, 132, 252)),
            ("WASM", Color.FromArgb(255, 251, 191, 36)),
            ("NativeAOT", Color.FromArgb(255, 244, 114, 182)),
        ];

        const float PillW = 76f;
        const float PillH = 26f;
        const float GapX = 8f;
        const float GapY = 9f;

        for (int i = 0; i < targets.Length; i++)
        {
            int col = i % 3;
            int row = i / 3;
            var rect = new RectangleF(
                startX + (col * (PillW + GapX)),
                startY + 24f + (row * (PillH + GapY)),
                PillW,
                PillH);

            Color accent = targets[i].Accent;
            DrawPill(
                g,
                rect,
                targets[i].Label,
                Color.FromArgb(28, accent.R, accent.G, accent.B),
                Color.FromArgb(115, accent.R, accent.G, accent.B),
                Color.FromArgb(255, 226, 232, 240),
                10.5f);
        }
    }

    private static void DrawPill(
        Graphics g,
        RectangleF rect,
        string text,
        Color fillColor,
        Color borderColor,
        Color textColor,
        float fontSizePx)
    {
        using GraphicsPath pill = CreateRoundedRect(rect, rect.Height * 0.5f);
        using var fill = new SolidBrush(fillColor);
        using var border = new Pen(borderColor, 1f);
        g.FillPath(fill, pill);
        g.DrawPath(border, pill);

        using var font = new Font("Segoe UI", fontSizePx, FontStyle.Bold, GraphicsUnit.Pixel);
        using var textBrush = new SolidBrush(textColor);
        using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(text, font, textBrush, rect, fmt);
    }

    private static GraphicsPath CreateRoundedRect(RectangleF bounds, float radius)
    {
        float d = MathF.Min(radius * 2f, MathF.Min(bounds.Width, bounds.Height));
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, d, d, 180f, 90f);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270f, 90f);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0f, 90f);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90f, 90f);
        path.CloseFigure();
        return path;
    }
}
