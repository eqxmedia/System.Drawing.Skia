using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using DrawingShowcase.Abstractions;

namespace DrawingShowcase.Scenes;

internal sealed class PrintingAndBufferingScene : IShowcaseScene
{
    public SceneDescriptor Descriptor { get; } = new(
        Id: "printing-buffering",
        Title: "PrintDocument & BufferedGraphics",
        Subtitle: "Multi-page PreviewPrintController report preview + BufferedGraphicsManager",
        Category: SceneCategory.Printing,
        Description: "Executes a real System.Drawing.Printing.PrintDocument through PreviewPrintController to render a 2-page report preview, plus a BufferedGraphics double-buffered badge.",
        Highlights: ["PrintDocument + PrintPage event", "PreviewPrintController multi-page", "BufferedGraphicsManager allocation", "Zero-flicker offscreen composition"],
        Parameters:
        [
            new("AntiAlias", "Anti-Aliasing", ParameterControlKind.Toggle),
            new("PaletteIndex", "Brand Color", ParameterControlKind.Choice, Choices: ["Indigo", "Emerald", "Amber", "Rose"]),
        ],
        SourceCode: """
            using var doc = new PrintDocument { DocumentName = "Quarterly Report" };
            var preview = new PreviewPrintController();
            doc.PrintController = preview;
            doc.PrintPage += (_, e) => { DrawInvoicePage(e.Graphics!, page); e.HasMorePages = page < 2; };
            doc.Print();
            var pages = preview.GetPreviewPageInfo();
            g.DrawImage(pages[0].Image, page1Rect);
            """);

    public string? Render(Graphics g, int width, int height, SceneParameters p)
    {
        bool dark = p.DarkTheme;
        SceneHelpers.DrawSubtleGrid(g, width, height, dark);
        Color accent = SceneHelpers.GetAccent(p.PaletteIndex, dark);

        // 1. Render a 2-page PrintDocument using PreviewPrintController
        using var doc = new PrintDocument { DocumentName = "System.Drawing.Skia Report" };
        doc.DefaultPageSettings.PaperSize = new PaperSize("PreviewCard", 260, 340);
        var preview = new PreviewPrintController();
        doc.PrintController = preview;

        int currentPage = 0;
        doc.PrintPage += (_, e) =>
        {
            currentPage++;
            if (e.Graphics is null)
            {
                return;
            }

            e.Graphics.SmoothingMode = p.AntiAlias ? SmoothingMode.AntiAlias : SmoothingMode.None;
            DrawReportPage(e.Graphics, 260, 340, currentPage, accent, dark);
            e.HasMorePages = currentPage < 2;
        };
        doc.Print();

        var pages = preview.GetPreviewPageInfo();

        int pad = 16;
        float pageW = MathF.Min((width - pad * 3) * 0.48f, (height - 86) * (260f / 340f));
        float pageH = pageW * (340f / 260f);
        float startX = (width - (pageW * 2 + pad)) * 0.5f;
        float pageY = 44f;

        using var titleFont = new Font("Arial", 9.5f, FontStyle.Bold);
        using var titleBrush = new SolidBrush(SceneHelpers.TextPrimary(dark));
        g.DrawString($"PrintDocument + PreviewPrintController ({pages.Length} pages rendered)", titleFont, titleBrush, pad, 14);

        using var shadowBrush = new SolidBrush(dark ? Color.FromArgb(120, 2, 6, 23) : Color.FromArgb(36, 15, 23, 42));
        using var pageBorder = new Pen(SceneHelpers.CardBorder(dark), 1f);

        for (int i = 0; i < Math.Min(2, pages.Length); i++)
        {
            float px = startX + i * (pageW + pad);
            g.FillRectangle(shadowBrush, px + 4, pageY + 4, pageW, pageH);
            if (pages[i].Image is not null)
            {
                g.DrawImage(pages[i].Image, new RectangleF(px, pageY, pageW, pageH));
            }
            g.DrawRectangle(pageBorder, px, pageY, pageW, pageH);
        }

        // 2. BufferedGraphicsManager badge along the bottom
        var bufRect = new Rectangle(pad, height - 34, width - pad * 2, 24);
        using (var bg = BufferedGraphicsManager.Current.Allocate(g, bufRect))
        {
            bg.Graphics.SmoothingMode = p.AntiAlias ? SmoothingMode.AntiAlias : SmoothingMode.None;
            using var barBrush = new LinearGradientBrush(bufRect, accent, Color.FromArgb(255, 15, 23, 42), LinearGradientMode.Horizontal);
            bg.Graphics.FillRectangle(barBrush, bufRect);
            using var bf = new Font("Arial", 8f, FontStyle.Bold);
            using var wb = new SolidBrush(Color.White);
            using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            bg.Graphics.DrawString("Composited via BufferedGraphicsManager.Current.Allocate() + Render()", bf, wb, bufRect, fmt);
            bg.Render();
        }

        return $"PreviewPrintController pages={pages.Length}";
    }

    private static void DrawReportPage(Graphics g, int w, int h, int pageNum, Color accent, bool dark)
    {
        g.Clear(SceneHelpers.CardBg(dark));
        Color hdrFill = dark ? Color.FromArgb(255, 79, 70, 229) : accent;
        if (accent.G > 170 && accent.R < 100)
        {
            hdrFill = Color.FromArgb(255, 5, 150, 105);
        }
        else if (accent.R > 230 && accent.G > 140)
        {
            hdrFill = Color.FromArgb(255, 217, 119, 6);
        }
        else if (accent.R > 230 && accent.G < 130)
        {
            hdrFill = Color.FromArgb(255, 219, 39, 119);
        }

        using var hdr = new SolidBrush(hdrFill);
        using var accentValueBrush = new SolidBrush(accent);
        g.FillRectangle(hdr, 0, 0, w, 46);

        using var hdrFont = new Font("Arial", 10f, FontStyle.Bold);
        using var subFont = new Font("Arial", 7.5f);
        using var bodyFont = new Font("Arial", 8f);
        using var white = new SolidBrush(Color.White);
        using var primaryText = new SolidBrush(SceneHelpers.TextPrimary(dark));
        using var muted = new SolidBrush(SceneHelpers.TextSecondary(dark));
        using var linePen = new Pen(SceneHelpers.CardBorder(dark), 1f);

        g.DrawString(pageNum == 1 ? "EXECUTIVE SUMMARY" : "PERFORMANCE BREAKDOWN", hdrFont, white, 14, 10);
        g.DrawString($"Page {pageNum} of 2 · System.Drawing.Printing", subFont, white, 14, 28);

        if (pageNum == 1)
        {
            string[] items = ["Core Primitives", "Cardinal Splines", "Brushes & Gradients", "Text & Bidi Engine", "Image Effects"];
            string[] values = ["100%", "100%", "100%", "100%", "100%"];
            for (int i = 0; i < items.Length; i++)
            {
                float y = 66 + i * 28;
                g.DrawString(items[i], bodyFont, primaryText, 16, y);
                g.DrawString(values[i], bodyFont, accentValueBrush, w - 50, y);
                g.DrawLine(linePen, 16, y + 20, w - 16, y + 20);
            }

            // Mini pie chart
            var pie = new Rectangle(16, 224, 84, 84);
            using var b1 = new SolidBrush(accent);
            using var b2 = new SolidBrush(Color.FromArgb(255, 16, 185, 129));
            using var b3 = new SolidBrush(Color.FromArgb(255, 245, 158, 11));
            g.FillPie(b1, pie, 0, 210);
            g.FillPie(b2, pie, 210, 95);
            g.FillPie(b3, pie, 305, 55);
            g.DrawString("API Parity\nBreakdown\nby Module", bodyFont, muted, 114, 244);
        }
        else
        {
            float[] bars = [0.88f, 0.72f, 0.94f, 0.65f, 0.82f];
            string[] cats = ["Vector", "Text", "Path", "Image", "Effect"];
            for (int i = 0; i < bars.Length; i++)
            {
                float y = 72 + i * 44;
                g.DrawString(cats[i], bodyFont, primaryText, 16, y);
                float maxW = w - 84;
                using var bg = new SolidBrush(SceneHelpers.SurfaceElevated(dark));
                g.FillRectangle(bg, 68, y + 1, maxW, 14);
                g.FillRectangle(accentValueBrush, 68, y + 1, maxW * bars[i], 14);
            }
        }
    }
}
