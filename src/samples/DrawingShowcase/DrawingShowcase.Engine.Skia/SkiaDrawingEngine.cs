using System.Drawing;
using System.Drawing.Drawing2D;
using DrawingShowcase.Scenes;
using SkiaSharp;

namespace DrawingShowcase.Engine.Skia;

public sealed class SkiaDrawingEngine : DrawingEngineBase
{
    public override string Name => "System.Drawing.Skia";
    public override string ShortName => "Skia";
    public override string Description => "Cross-platform SkiaSharp shim (Windows, Linux, macOS, WebAssembly)";

    /// <summary>
    /// Renders an animated radar directly onto a live <see cref="SKCanvas"/> via <see cref="SkiaExtensions.ToGraphics"/>
    /// with zero intermediate bitmap copies.
    /// </summary>
    public static void RenderLiveInteropRadar(SKCanvas skCanvas, float w, float h, float t, float mx, float my, bool darkTheme = true)
    {
        using var g = skCanvas.ToGraphics();
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var rect = new RectangleF(0, 0, w, h);
        Color bgStart = darkTheme ? Color.FromArgb(255, 11, 17, 32) : Color.FromArgb(255, 241, 245, 249);
        Color bgEnd = darkTheme ? Color.FromArgb(255, 22, 33, 62) : Color.FromArgb(255, 226, 232, 240);
        using (var bg = new LinearGradientBrush(rect, bgStart, bgEnd, 135f))
        {
            g.FillRectangle(bg, rect);
        }

        float cx = w * 0.5f;
        float cy = h * 0.5f;
        float maxR = MathF.Min(w, h) * 0.42f;

        Color radarAccent = darkTheme ? Color.FromArgb(255, 56, 189, 248) : Color.FromArgb(255, 2, 132, 199);
        using (var ringPen = new Pen(Color.FromArgb(darkTheme ? 55 : 65, radarAccent), 1f))
        {
            for (int i = 1; i <= 4; i++)
            {
                float r = maxR * (i / 4f);
                g.DrawEllipse(ringPen, cx - r, cy - r, r * 2, r * 2);
            }

            g.DrawLine(ringPen, cx - maxR - 16, cy, cx + maxR + 16, cy);
            g.DrawLine(ringPen, cx, cy - maxR - 16, cx, cy + maxR + 16);
        }

        float sweepDeg = (t * 68f) % 360f;
        var radarRect = new RectangleF(cx - maxR, cy - maxR, maxR * 2, maxR * 2);
        using (var sweepBrush = new SolidBrush(Color.FromArgb(darkTheme ? 42 : 36, radarAccent)))
        {
            g.FillPie(sweepBrush, radarRect, sweepDeg - 48f, 48f);
        }

        float beamRad = sweepDeg * MathF.PI / 180f;
        using (var beamPen = new Pen(Color.FromArgb(220, radarAccent), 2f))
        {
            g.DrawLine(beamPen, cx, cy, cx + MathF.Cos(beamRad) * maxR, cy + MathF.Sin(beamRad) * maxR);
        }

        var orbitPts = new PointF[12];
        for (int i = 0; i < orbitPts.Length; i++)
        {
            float a = i * (MathF.PI * 2f / orbitPts.Length) + t * 0.6f;
            float r = maxR * (0.58f + 0.18f * MathF.Sin(i * 3f + t * 2.4f));
            orbitPts[i] = new PointF(cx + MathF.Cos(a) * r, cy + MathF.Sin(a) * r);
        }

        Color ribbonColor = darkTheme ? Color.FromArgb(190, 129, 140, 248) : Color.FromArgb(200, 79, 70, 229);
        using (var ribbonPen = new Pen(ribbonColor, 2.2f))
        {
            g.DrawClosedCurve(ribbonPen, orbitPts, 0.65f, FillMode.Alternate);
        }

        Color targetColor = darkTheme ? Color.FromArgb(255, 52, 211, 153) : Color.FromArgb(255, 5, 150, 105);
        using (var targetPen = new Pen(Color.FromArgb(220, targetColor), 1.5f) { DashStyle = DashStyle.Dash })
        {
            g.DrawLine(targetPen, cx, cy, mx, my);
            g.DrawEllipse(targetPen, mx - 18, my - 18, 36, 36);
        }

        using (var dot = new SolidBrush(targetColor))
        {
            g.FillEllipse(dot, mx - 4, my - 4, 8, 8);
        }

        using var hudFont = new Font("Arial", 9f, FontStyle.Bold);
        using var subFont = new Font("Arial", 8f);
        using var titleBrush = new SolidBrush(darkTheme ? Color.FromArgb(255, 241, 245, 249) : Color.FromArgb(255, 15, 23, 42));
        using var subBrush = new SolidBrush(radarAccent);
        g.DrawString("DIRECT AVALONIA ↔ SKIASHARP ↔ SYSTEM.DRAWING INTEROP (60 FPS)", hudFont, titleBrush, 16, 14);
        g.DrawString($"Zero-copy skCanvas.ToGraphics() · Pointer=({mx:F0}, {my:F0}) · Sweep={sweepDeg:F0}°", subFont, subBrush, 16, 34);
    }
}
