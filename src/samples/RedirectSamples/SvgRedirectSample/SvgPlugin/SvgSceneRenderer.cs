using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Text;
using Svg;

namespace SvgPlugin;

/// <summary>
/// Third-party SVG rendering facade compiled strictly against Svg.NET (Svg 3.4.8)
/// and Microsoft's <c>System.Drawing.Common</c> (zero reference to <c>System.Drawing.Skia</c>).
/// </summary>
public static class SvgSceneRenderer
{
    public const int SceneCount = 5;

    private static readonly (string Primary, string Secondary, string Accent)[] s_palettes =
    [
        ("#2563EB", "#0D9488", "#EA580C"),
        ("#7C3AED", "#DB2777", "#0284C7"),
        ("#059669", "#2563EB", "#D97706"),
        ("#E11D48", "#4F46E5", "#0891B2")
    ];

    public static byte[] RenderScenePng(
        int sceneIndex,
        int width,
        int height,
        double phase,
        double parameter,
        int seed,
        string? customSvgMarkup,
        out string drawingAssemblyName,
        out double elapsedMs)
    {
        drawingAssemblyName = typeof(Bitmap).Assembly.GetName().Name ?? "Unknown";

        var sw = Stopwatch.StartNew();
        string svgText = sceneIndex == 4 && !string.IsNullOrWhiteSpace(customSvgMarkup)
            ? customSvgMarkup
            : BuildSceneSvg(sceneIndex, phase, parameter, seed);

        var document = SvgDocument.FromSvg<SvgDocument>(svgText);
        EnsureViewportViewBox(document);
        document.Width = new SvgUnit(SvgUnitType.Pixel, width);
        document.Height = new SvgUnit(SvgUnitType.Pixel, height);

        using Bitmap bmp = document.Draw(width, height);
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        sw.Stop();

        elapsedMs = sw.Elapsed.TotalMilliseconds;
        return ms.ToArray();
    }

    public static string GetDefaultCustomSvg() => BuildSceneSvg(0, 0.0, 1.0, 0);

    private static void EnsureViewportViewBox(SvgDocument document)
    {
        if (document.ViewBox.Width > 0f && document.ViewBox.Height > 0f)
        {
            return;
        }

        if (document.Width.Type is not (SvgUnitType.Percentage or SvgUnitType.None)
            && document.Height.Type is not (SvgUnitType.Percentage or SvgUnitType.None))
        {
            SizeF intrinsic = document.GetDimensions();
            if (intrinsic.Width > 0f && intrinsic.Height > 0f)
            {
                document.ViewBox = new SvgViewBox(0f, 0f, intrinsic.Width, intrinsic.Height);
                return;
            }
        }

        RectangleF contentBounds = document.Bounds;
        if (contentBounds.Width > 0f && contentBounds.Height > 0f)
        {
            document.ViewBox = new SvgViewBox(contentBounds.X, contentBounds.Y, contentBounds.Width, contentBounds.Height);
        }
    }

    private static string BuildSceneSvg(int sceneIndex, double phase, double parameter, int seed)
    {
        (string primary, string secondary, string accent) = s_palettes[Math.Abs(seed) % s_palettes.Length];
        return sceneIndex switch
        {
            1 => BuildTelemetryDialSvg(phase, parameter, primary, secondary, accent),
            2 => BuildBotanicalMandalaSvg(phase, parameter, primary, secondary, accent),
            3 => BuildArchitecturalBlueprintSvg(phase, parameter, primary, secondary, accent),
            _ => BuildIsometricCloudSvg(phase, parameter, primary, secondary, accent),
        };
    }

    private static string BuildIsometricCloudSvg(double phase, double parameter, string primary, string secondary, string accent)
    {
        double dashOffset = -(phase * 28.0) % 48.0;
        double pulse = 0.5 + (0.5 * Math.Sin(phase * 2.0));
        double loadScale = Math.Clamp(parameter, 0.4, 2.0);
        double bar1 = Math.Clamp(42.0 * loadScale + (12.0 * Math.Sin(phase)), 12.0, 96.0);
        double bar2 = Math.Clamp(58.0 * loadScale + (10.0 * Math.Cos(phase * 1.3)), 12.0, 96.0);
        double bar3 = Math.Clamp(34.0 * loadScale + (14.0 * Math.Sin(phase * 0.8 + 1.2)), 12.0, 96.0);

        return string.Create(
            CultureInfo.InvariantCulture,
            $"""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 800 500">
              <defs>
                <linearGradient id="bgGrad" x1="0%" y1="0%" x2="100%" y2="100%">
                  <stop offset="0%" stop-color="#F8FAFC" />
                  <stop offset="100%" stop-color="#E2E8F0" />
                </linearGradient>
                <linearGradient id="topFace" x1="0%" y1="0%" x2="100%" y2="100%">
                  <stop offset="0%" stop-color="{primary}" />
                  <stop offset="100%" stop-color="{secondary}" />
                </linearGradient>
                <linearGradient id="accentFace" x1="0%" y1="0%" x2="0%" y2="100%">
                  <stop offset="0%" stop-color="{accent}" />
                  <stop offset="100%" stop-color="#9A3412" />
                </linearGradient>
                <radialGradient id="glow" cx="50%" cy="50%" r="50%">
                  <stop offset="0%" stop-color="{primary}" stop-opacity="{0.22 + (0.14 * pulse):F2}" />
                  <stop offset="100%" stop-color="{primary}" stop-opacity="0" />
                </radialGradient>
              </defs>

              <rect width="800" height="500" fill="url(#bgGrad)" rx="12" />
              <circle cx="400" cy="245" r="210" fill="url(#glow)" />

              <text x="400" y="42" text-anchor="middle" font-family="Arial" font-size="22" font-weight="bold" fill="#0F172A">
                Svg.NET - Isometric Cloud Topology
              </text>
              <text x="400" y="64" text-anchor="middle" font-family="Arial" font-size="13" fill="#475569">
                Linear &amp; Radial Gradients, Dashed Curves, Opacity &amp; Vector Typography
              </text>

              <!-- Animated dashed flow connectors -->
              <path d="M 190 250 C 260 250, 290 190, 355 190" fill="none" stroke="{primary}" stroke-width="4" stroke-dasharray="10,6" stroke-dashoffset="{dashOffset:F1}" />
              <path d="M 445 190 C 510 190, 540 250, 610 250" fill="none" stroke="{secondary}" stroke-width="4" stroke-dasharray="10,6" stroke-dashoffset="{dashOffset:F1}" />
              <path d="M 190 270 C 275 335, 525 335, 610 270" fill="none" stroke="{accent}" stroke-width="3.5" stroke-dasharray="8,6" stroke-dashoffset="{-dashOffset:F1}" />

              <!-- Left Edge Gateway Node -->
              <g transform="translate(135, 225)">
                <polygon points="0,-32 58,-4 0,24 -58,-4" fill="url(#topFace)" stroke="#FFFFFF" stroke-width="2" />
                <polygon points="-58,-4 0,24 0,60 -58,32" fill="#1E3A8A" opacity="0.88" />
                <polygon points="58,-4 0,24 0,60 58,32" fill="#1D4ED8" opacity="0.72" />
                <text x="0" y="84" text-anchor="middle" font-family="Arial" font-size="13" font-weight="bold" fill="#1E293B">Edge Gateway</text>
              </g>

              <!-- Center Compute Cluster Node -->
              <g transform="translate(400, 175)">
                <polygon points="0,-42 74,-6 0,30 -74,-6" fill="url(#topFace)" stroke="#FFFFFF" stroke-width="2.5" />
                <polygon points="-74,-6 0,30 0,76 -74,40" fill="#0F766E" opacity="0.90" />
                <polygon points="74,-6 0,30 0,76 74,40" fill="#14B8A6" opacity="0.76" />
                <circle cx="0" cy="-6" r="14" fill="#FFFFFF" opacity="0.92" />
                <circle cx="0" cy="-6" r="7" fill="{accent}" />
                <text x="0" y="100" text-anchor="middle" font-family="Arial" font-size="14" font-weight="bold" fill="#0F172A">Skia Render Cluster</text>
              </g>

              <!-- Right Storage Vault Node -->
              <g transform="translate(665, 225)">
                <polygon points="0,-32 58,-4 0,24 -58,-4" fill="url(#accentFace)" stroke="#FFFFFF" stroke-width="2" />
                <polygon points="-58,-4 0,24 0,60 -58,32" fill="#9A3412" opacity="0.90" />
                <polygon points="58,-4 0,24 0,60 58,32" fill="#EA580C" opacity="0.75" />
                <text x="0" y="84" text-anchor="middle" font-family="Arial" font-size="13" font-weight="bold" fill="#1E293B">Asset Store</text>
              </g>

              <!-- Live throughput telemetry bars -->
              <g transform="translate(230, 385)">
                <rect x="0" y="0" width="340" height="86" rx="10" fill="#FFFFFF" stroke="#CBD5E1" stroke-width="1.5" />
                <text x="16" y="24" font-family="Arial" font-size="12" font-weight="bold" fill="#334155">LIVE PIPELINE UTILIZATION</text>
                <rect x="16" y="34" width="308" height="10" rx="5" fill="#E2E8F0" />
                <rect x="16" y="34" width="{bar1 * 3.0:F1}" height="10" rx="5" fill="{primary}" />
                <rect x="16" y="50" width="308" height="10" rx="5" fill="#E2E8F0" />
                <rect x="16" y="50" width="{bar2 * 3.0:F1}" height="10" rx="5" fill="{secondary}" />
                <rect x="16" y="66" width="308" height="10" rx="5" fill="#E2E8F0" />
                <rect x="16" y="66" width="{bar3 * 3.0:F1}" height="10" rx="5" fill="{accent}" />
              </g>
            </svg>
            """);
    }

    private static string BuildTelemetryDialSvg(double phase, double parameter, string primary, string secondary, string accent)
    {
        double normalized = Math.Clamp(0.5 + (0.42 * Math.Sin(phase * 1.1) * Math.Clamp(parameter, 0.3, 1.8)), 0.05, 0.98);
        double needleDeg = -135.0 + (270.0 * normalized);
        int readout = (int)Math.Round(normalized * 100.0);

        var ticks = new StringBuilder();
        for (int i = 0; i <= 24; i++)
        {
            double deg = -135.0 + (i * 11.25);
            bool major = i % 4 == 0;
            double r1 = major ? 132 : 142;
            double r2 = 156;
            double rad = (deg - 90.0) * Math.PI / 180.0;
            double x1 = 400 + (r1 * Math.Cos(rad));
            double y1 = 265 + (r1 * Math.Sin(rad));
            double x2 = 400 + (r2 * Math.Cos(rad));
            double y2 = 265 + (r2 * Math.Sin(rad));
            string color = i >= 20 ? accent : major ? "#0F172A" : "#94A3B8";
            double sw = major ? 3.5 : 1.8;
            ticks.Append(CultureInfo.InvariantCulture, $"<line x1=\"{x1:F1}\" y1=\"{y1:F1}\" x2=\"{x2:F1}\" y2=\"{y2:F1}\" stroke=\"{color}\" stroke-width=\"{sw:F1}\" stroke-linecap=\"round\" />\n");
        }

        return string.Create(
            CultureInfo.InvariantCulture,
            $"""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 800 500">
              <defs>
                <radialGradient id="dialFace" cx="50%" cy="40%" r="60%">
                  <stop offset="0%" stop-color="#FFFFFF" />
                  <stop offset="100%" stop-color="#E2E8F0" />
                </radialGradient>
                <linearGradient id="bezel" x1="0%" y1="0%" x2="100%" y2="100%">
                  <stop offset="0%" stop-color="{primary}" />
                  <stop offset="100%" stop-color="{secondary}" />
                </linearGradient>
              </defs>

              <rect width="800" height="500" fill="#F1F5F9" />
              <text x="400" y="42" text-anchor="middle" font-family="Arial" font-size="22" font-weight="bold" fill="#0F172A">
                Svg.NET - Precision Telemetry Gauge
              </text>

              <circle cx="400" cy="265" r="184" fill="url(#bezel)" />
              <circle cx="400" cy="265" r="170" fill="url(#dialFace)" stroke="#CBD5E1" stroke-width="2" />
              {ticks}

              <g transform="translate(400, 265) rotate({needleDeg:F2})">
                <polygon points="-7,22 0,-136 7,22" fill="{accent}" />
                <circle cx="0" cy="0" r="16" fill="#0F172A" />
                <circle cx="0" cy="0" r="7" fill="#FFFFFF" />
              </g>

              <rect x="330" y="346" width="140" height="44" rx="8" fill="#0F172A" />
              <text x="400" y="376" text-anchor="middle" font-family="Arial" font-size="24" font-weight="bold" fill="#FFFFFF">{readout}%</text>
            </svg>
            """);
    }

    private static string BuildBotanicalMandalaSvg(double phase, double parameter, string primary, string secondary, string accent)
    {
        int petals = Math.Clamp((int)Math.Round(10 * Math.Clamp(parameter, 0.5, 2.2)), 6, 20);
        double baseRot = (phase * 18.0) % 360.0;
        double bloom = 0.85 + (0.15 * Math.Sin(phase * 1.5));

        var sb = new StringBuilder();
        for (int i = 0; i < petals; i++)
        {
            double angle = baseRot + (i * (360.0 / petals));
            string fill = i % 2 == 0 ? "url(#petalA)" : "url(#petalB)";
            sb.Append(
                CultureInfo.InvariantCulture,
                $"<g transform=\"translate(400, 265) rotate({angle:F2}) scale({bloom:F3})\"><path d=\"M 0 0 C 34 -48, 34 -128, 0 -175 C -34 -128, -34 -48, 0 0 Z\" fill=\"{fill}\" opacity=\"0.78\" stroke=\"#FFFFFF\" stroke-width=\"1.5\" /></g>\n");
        }

        return string.Create(
            CultureInfo.InvariantCulture,
            $"""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 800 500">
              <defs>
                <radialGradient id="petalA" cx="50%" cy="30%" r="70%">
                  <stop offset="0%" stop-color="{primary}" />
                  <stop offset="100%" stop-color="{secondary}" />
                </radialGradient>
                <radialGradient id="petalB" cx="50%" cy="30%" r="70%">
                  <stop offset="0%" stop-color="{accent}" />
                  <stop offset="100%" stop-color="{primary}" />
                </radialGradient>
              </defs>
              <rect width="800" height="500" fill="#F8FAFC" />
              <text x="400" y="38" text-anchor="middle" font-family="Arial" font-size="22" font-weight="bold" fill="#0F172A">
                Svg.NET - Parametric Vector Mandala ({petals} Petals)
              </text>
              {sb}
              <circle cx="400" cy="265" r="34" fill="#FFFFFF" stroke="{primary}" stroke-width="4" />
              <circle cx="400" cy="265" r="14" fill="{accent}" />
            </svg>
            """);
    }

    private static string BuildArchitecturalBlueprintSvg(double phase, double parameter, string primary, string secondary, string accent)
    {
        double scale = Math.Clamp(parameter, 0.7, 1.4);
        double offsetX = Math.Sin(phase * 0.7) * 14.0;

        var grid = new StringBuilder();
        for (int x = 40; x < 760; x += 40)
        {
            grid.Append(CultureInfo.InvariantCulture, $"<line x1=\"{x}\" y1=\"76\" x2=\"{x}\" y2=\"460\" stroke=\"#CBD5E1\" stroke-width=\"1\" />\n");
        }

        for (int y = 80; y <= 460; y += 40)
        {
            grid.Append(CultureInfo.InvariantCulture, $"<line x1=\"40\" y1=\"{y}\" x2=\"760\" y2=\"{y}\" stroke=\"#CBD5E1\" stroke-width=\"1\" />\n");
        }

        return string.Create(
            CultureInfo.InvariantCulture,
            $"""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 800 500">
              <rect width="800" height="500" fill="#F8FAFC" />
              <text x="400" y="42" text-anchor="middle" font-family="Arial" font-size="22" font-weight="bold" fill="#0F172A">
                Svg.NET - Architectural CAD Schematic
              </text>
              {grid}
              <g transform="translate({400 + offsetX:F1}, 270) scale({scale:F3}) translate(-260, -140)">
                <rect x="0" y="0" width="520" height="280" fill="#FFFFFF" fill-opacity="0.92" stroke="{primary}" stroke-width="5" />
                <line x1="220" y1="0" x2="220" y2="280" stroke="{primary}" stroke-width="3.5" />
                <line x1="220" y1="150" x2="520" y2="150" stroke="{primary}" stroke-width="3.5" />
                <path d="M 220 90 A 55 55 0 0 1 275 145" fill="none" stroke="{accent}" stroke-width="2.5" stroke-dasharray="6,4" />
                <rect x="26" y="26" width="168" height="90" rx="6" fill="{secondary}" fill-opacity="0.16" stroke="{secondary}" stroke-width="2" />
                <text x="110" y="76" text-anchor="middle" font-family="Arial" font-size="14" font-weight="bold" fill="#0F172A">STUDIO A</text>
                <text x="370" y="82" text-anchor="middle" font-family="Arial" font-size="14" font-weight="bold" fill="#0F172A">CONFERENCE</text>
                <text x="370" y="220" text-anchor="middle" font-family="Arial" font-size="14" font-weight="bold" fill="#0F172A">LAB BAY</text>
                <!-- Dimension callout -->
                <line x1="0" y1="302" x2="520" y2="302" stroke="{accent}" stroke-width="2" />
                <text x="260" y="320" text-anchor="middle" font-family="Arial" font-size="12" font-weight="bold" fill="{accent}">12.40 m</text>
              </g>
            </svg>
            """);
    }
}
