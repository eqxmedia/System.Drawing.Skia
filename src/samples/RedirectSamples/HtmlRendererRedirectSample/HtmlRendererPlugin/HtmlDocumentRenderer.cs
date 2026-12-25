using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using TheArtOfDev.HtmlRenderer.WinForms;

namespace HtmlRendererPlugin;

/// <summary>
/// Third-party HTML rendering facade compiled strictly against TheArtOfDev.HtmlRenderer
/// and Microsoft's <c>System.Drawing.Common</c> (zero reference to <c>System.Drawing.Skia</c>).
/// </summary>
public static class HtmlDocumentRenderer
{
    public const int TemplateCount = 4;

    private static readonly (string Accent, string SoftBg, string Border)[] s_themes =
    [
        ("#2563EB", "#EFF6FF", "#BFDBFE"),
        ("#0D9488", "#F0FDFA", "#99F6E4"),
        ("#7C3AED", "#F5F3FF", "#DDD6FE"),
        ("#EA580C", "#FFF7ED", "#FED7AA")
    ];

    public static byte[] RenderHtmlPng(
        int templateIndex,
        int width,
        int height,
        double fontScale,
        int themeSeed,
        string? customHtml,
        out string drawingAssemblyName,
        out double elapsedMs)
    {
        drawingAssemblyName = typeof(Bitmap).Assembly.GetName().Name ?? "Unknown";

        var sw = Stopwatch.StartNew();
        string html = templateIndex == 3 && !string.IsNullOrWhiteSpace(customHtml)
            ? customHtml
            : BuildTemplateHtml(templateIndex, fontScale, themeSeed);

        using var bitmap = new Bitmap(width, height);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.White);
            HtmlRender.RenderGdiPlus(g, html, new PointF(0f, 0f), new SizeF(width, height));
        }

        using var ms = new MemoryStream();
        bitmap.Save(ms, ImageFormat.Png);
        sw.Stop();

        elapsedMs = sw.Elapsed.TotalMilliseconds;
        return ms.ToArray();
    }

    public static string GetDefaultCustomHtml() => BuildTemplateHtml(0, 1.0, 0);

    private static string BuildTemplateHtml(int templateIndex, double fontScale, int themeSeed)
    {
        (string accent, string softBg, string border) = s_themes[Math.Abs(themeSeed) % s_themes.Length];
        int basePt = (int)Math.Round(13.0 * Math.Clamp(fontScale, 0.75, 1.6));
        int h1Pt = (int)Math.Round(22.0 * Math.Clamp(fontScale, 0.75, 1.6));
        int h2Pt = (int)Math.Round(15.0 * Math.Clamp(fontScale, 0.75, 1.6));

        return templateIndex switch
        {
            1 => BuildReleaseNotesHtml(basePt, h1Pt, h2Pt, accent, softBg, border),
            2 => BuildEditorialArticleHtml(basePt, h1Pt, h2Pt, accent, softBg, border),
            _ => BuildInvoiceHtml(basePt, h1Pt, h2Pt, accent, softBg, border),
        };
    }

    private static string BuildInvoiceHtml(int basePt, int h1Pt, int h2Pt, string accent, string softBg, string border)
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"""
            <html>
            <body style="font-family: Arial; font-size: {basePt}px; color: #1E293B; margin: 22px; background-color: #FFFFFF;">
              <table width="100%" cellspacing="0" cellpadding="0" style="border-bottom: 2px solid {accent}; padding-bottom: 10px; margin-bottom: 16px;">
                <tr>
                  <td>
                    <div style="font-size: {h1Pt}px; font-weight: bold; color: {accent};">EQX MEDIA B.V.</div>
                    <div style="color: #64748B;">Cross-Platform .NET Engineering Invoice</div>
                  </td>
                  <td align="right">
                    <div style="font-size: {h2Pt}px; font-weight: bold;">INVOICE #2026-1104</div>
                    <div style="color: #64748B;">Issued: Dec 25, 2026</div>
                  </td>
                </tr>
              </table>

              <div style="background-color: {softBg}; border: 1px solid {border}; padding: 10px 14px; margin-bottom: 16px;">
                <b>Rendered By:</b> TheArtOfDev.HtmlRenderer (System.Drawing.Common) redirected at runtime to <b>System.Drawing.Skia</b>
              </div>

              <table width="100%" cellspacing="0" cellpadding="8" style="border-collapse: collapse; border: 1px solid #CBD5E1;">
                <tr style="background-color: {accent}; color: #FFFFFF; font-weight: bold;">
                  <td align="left">Deliverable</td>
                  <td align="center">Qty</td>
                  <td align="right">Unit Price</td>
                  <td align="right">Total</td>
                </tr>
                <tr style="background-color: #F8FAFC; border-bottom: 1px solid #E2E8F0;">
                  <td><b>System.Drawing.Skia v1.1.0</b><br/><span style="color: #64748B;">100% API parity &amp; NativeAOT multi-TFM build</span></td>
                  <td align="center">1</td>
                  <td align="right">$0.00</td>
                  <td align="right"><b>MIT</b></td>
                </tr>
                <tr style="border-bottom: 1px solid #E2E8F0;">
                  <td><b>Cross-Platform Screen Capture</b><br/><span style="color: #64748B;">Windows, macOS, Linux, FreeBSD, Android, iOS, Browser</span></td>
                  <td align="center">8</td>
                  <td align="right">$0.00</td>
                  <td align="right"><b>MIT</b></td>
                </tr>
                <tr style="background-color: #F8FAFC;">
                  <td><b>Third-Party Library Redirection</b><br/><span style="color: #64748B;">ScottPlot, Svg.NET, HtmlRenderer, QRCoder</span></td>
                  <td align="center">4</td>
                  <td align="right">$0.00</td>
                  <td align="right"><b>MIT</b></td>
                </tr>
              </table>

              <p style="margin-top: 16px; color: #475569;">
                <i>Notice how tables, CSS borders, font weights, italics, padding, and alignment render cleanly with zero GDI+ dependency.</i>
              </p>
            </body>
            </html>
            """);
    }

    private static string BuildReleaseNotesHtml(int basePt, int h1Pt, int h2Pt, string accent, string softBg, string border)
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"""
            <html>
            <body style="font-family: Arial; font-size: {basePt}px; color: #0F172A; margin: 22px;">
              <h1 style="font-size: {h1Pt}px; color: {accent}; margin-top: 0;">Release v1.1.0 - Full API Parity</h1>
              <p>Welcome to <b>System.Drawing.Skia</b> running inside an Avalonia desktop app while hosting an unmodified <code>System.Drawing.Common</code> HTML renderer.</p>

              <div style="background-color: {softBg}; border-left: 4px solid {accent}; padding: 10px 14px; margin: 14px 0;">
                <b>Highlight:</b> Zero code changes in <code>HtmlRenderer.WinForms</code>. Type-forwarding redirects every <code>Graphics</code>, <code>Font</code>, and <code>Bitmap</code> call straight to SkiaSharp.
              </div>

              <h2 style="font-size: {h2Pt}px; color: #1E293B;">Key Capabilities Exercised</h2>
              <ul>
                <li><b>Typography:</b> Multi-font fallback, bold/italic styles, and <code>MeasureString</code> word wrapping</li>
                <li><b>Box Model:</b> Nested borders, padding, margins, background fills, and clipping regions</li>
                <li><b>Cross-Platform:</b> Runs identically on Windows, Linux, macOS, and FreeBSD</li>
              </ul>

              <div style="font-family: Consolas, monospace; background-color: #0F172A; color: #E2E8F0; padding: 12px; border: 1px solid {border};">
                dotnet add package EQXMedia.System.Drawing.Skia --version 1.1.0
              </div>
            </body>
            </html>
            """);
    }

    private static string BuildEditorialArticleHtml(int basePt, int h1Pt, int h2Pt, string accent, string softBg, string border)
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"""
            <html>
            <body style="font-family: Georgia, serif; font-size: {basePt}px; color: #1E293B; margin: 24px; line-height: 1.5;">
              <div style="color: {accent}; font-family: Arial; font-weight: bold; font-size: {Math.Max(10, basePt - 2)}px;">ARCHITECTURE DEEP DIVE</div>
              <h1 style="font-size: {h1Pt}px; margin: 4px 0 12px 0; color: #0F172A;">Bridging Legacy GDI+ Libraries to Modern Skia</h1>
              <p>
                Thousands of production .NET libraries still target <b>System.Drawing.Common</b> for charting,
                barcode generation, SVG rasterization, and HTML document rendering. By pairing a type-forwarding
                facade with a custom <code>AssemblyLoadContext</code>, those libraries run unchanged on SkiaSharp.
              </p>
              <blockquote style="background-color: {softBg}; border-left: 4px solid {accent}; border-top: 1px solid {border}; border-right: 1px solid {border}; border-bottom: 1px solid {border}; padding: 12px 16px; margin: 16px 0; font-style: italic;">
                "High visual fidelity with 100% binary compatibility means teams can modernize their runtime
                without rewriting battle-tested third-party rendering pipelines."
              </blockquote>
              <h2 style="font-size: {h2Pt}px; font-family: Arial; color: {accent};">Why HtmlRenderer Is a Great Stress Test</h2>
              <p>
                HTML layout engines measure thousands of glyph runs, clip overflow containers, and paint
                nested CSS boxes on every resize. That makes <b>TheArtOfDev.HtmlRenderer</b> an ideal
                real-world benchmark for text metrics and clipping parity.
              </p>
            </body>
            </html>
            """);
    }
}
