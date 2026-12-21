using System.Drawing;
using System.Drawing.Drawing2D;
using DrawingShowcase.Abstractions;

namespace DrawingShowcase.Scenes;

internal sealed class PrecisionGaugeScene : IShowcaseScene
{
    public SceneDescriptor Descriptor { get; } = new(
        Id: "enterprise-gauge",
        Title: "Precision Telemetry Dial & Clock",
        Subtitle: "Industrial instrument cluster with radial gradients, arcs, and matrix rotations",
        Category: SceneCategory.Enterprise,
        Description: "Showcases precision vector instrumentation using Matrix rotations, metallic LinearGradientBrush bezels, PathGradientBrush face lighting, DrawArc gauges, and anti-aliased needles.",
        Highlights: ["Matrix RotateTransform ticks", "Metallic LinearGradientBrush bezel", "PathGradientBrush radial dial", "Arc zone indicators & polygon needles"],
        Parameters:
        [
            new("AntiAlias", "Anti-Aliasing", ParameterControlKind.Toggle),
            new("RotationAngle", "Needle Angle", ParameterControlKind.Slider, 0, 360, 1, Suffix: "°"),
            new("PaletteIndex", "Accent Theme", ParameterControlKind.Choice, Choices: ["Indigo", "Emerald", "Amber", "Rose"]),
        ],
        SourceCode: """
            // Rotate coordinate system cleanly around dial center for tick marks & needle
            var state = g.Save();
            g.TranslateTransform(cx, cy);
            g.RotateTransform(angle);
            g.FillPolygon(needleBrush, [new PointF(-4, 16), new PointF(0, -radius * 0.78f), new PointF(4, 16)]);
            g.Restore(state);
            """);

    public string? Render(Graphics g, int width, int height, SceneParameters p)
    {
        Color accent = SceneHelpers.GetAccent(p.PaletteIndex);
        g.Clear(Color.FromArgb(255, 18, 24, 38));

        float r = MathF.Min(width * 0.21f, height * 0.36f);
        float leftCx = width * 0.28f;
        float rightCx = width * 0.72f;
        float cy = height * 0.52f;

        using var hdrFont = new Font("Arial", 10f, FontStyle.Bold);
        using var whiteBrush = new SolidBrush(Color.FromArgb(255, 226, 232, 240));
        using var centerFmt = new StringFormat { Alignment = StringAlignment.Center };

        g.DrawString("RPM TELEMETRY GAUGE", hdrFont, whiteBrush, new RectangleF(leftCx - r, 16, r * 2, 24), centerFmt);
        g.DrawString("PRECISION VECTOR CLOCK", hdrFont, whiteBrush, new RectangleF(rightCx - r, 16, r * 2, 24), centerFmt);

        DrawTelemetryGauge(g, leftCx, cy, r, p.RotationAngle, accent);
        DrawVectorClock(g, rightCx, cy, r, p.RotationAngle, accent);

        return $"Angle={p.RotationAngle:F0}°";
    }

    private static void DrawTelemetryGauge(Graphics g, float cx, float cy, float r, float angle, Color accent)
    {
        DrawMetallicBezel(g, cx, cy, r);

        // Colored arc zones (135° to 405° = 270° sweep)
        var arcRect = new RectangleF(cx - r * 0.78f, cy - r * 0.78f, r * 1.56f, r * 1.56f);
        using (var trackPen = new Pen(Color.FromArgb(255, 51, 65, 85), 8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawArc(trackPen, arcRect, 135f, 270f);

        float pct = Math.Clamp(angle / 360f, 0f, 1f);
        using (var activePen = new Pen(accent, 8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            if (pct > 0.01f) g.DrawArc(activePen, arcRect, 135f, 270f * pct);

        using (var redPen = new Pen(Color.FromArgb(255, 239, 68, 68), 3f))
            g.DrawArc(redPen, new RectangleF(cx - r * 0.86f, cy - r * 0.86f, r * 1.72f, r * 1.72f), 345f, 60f);

        // Tick marks
        using var majorPen = new Pen(Color.FromArgb(255, 226, 232, 240), 2f);
        using var minorPen = new Pen(Color.FromArgb(255, 100, 116, 139), 1f);
        for (int i = 0; i <= 24; i++)
        {
            float deg = 135f + i * (270f / 24f);
            var st = g.Save();
            g.TranslateTransform(cx, cy);
            g.RotateTransform(deg);
            bool major = i % 4 == 0;
            g.DrawLine(major ? majorPen : minorPen, r * (major ? 0.56f : 0.63f), 0, r * 0.70f, 0);
            g.Restore(st);
        }

        // Needle
        float needleDeg = 135f + 270f * pct + 90f;
        var nst = g.Save();
        g.TranslateTransform(cx, cy);
        g.RotateTransform(needleDeg);
        using (var needleBrush = new SolidBrush(Color.FromArgb(255, 244, 63, 94)))
        {
            g.FillPolygon(needleBrush, [new PointF(-3.5f, 14f), new PointF(0, -r * 0.68f), new PointF(3.5f, 14f)]);
        }
        g.Restore(nst);

        // Center hub & readout
        using (var hubBrush = new SolidBrush(Color.FromArgb(255, 226, 232, 240)))
            g.FillEllipse(hubBrush, cx - 7, cy - 7, 14, 14);
        using (var valFont = new Font("Arial", 11f, FontStyle.Bold))
        using (var valBrush = new SolidBrush(Color.White))
        using (var fmt = new StringFormat { Alignment = StringAlignment.Center })
            g.DrawString($"{(int)(pct * 8000)} RPM", valFont, valBrush, new RectangleF(cx - r * 0.6f, cy + r * 0.35f, r * 1.2f, 22), fmt);
    }

    private static void DrawVectorClock(Graphics g, float cx, float cy, float r, float angle, Color accent)
    {
        DrawMetallicBezel(g, cx, cy, r);

        using var hourTick = new Pen(Color.FromArgb(255, 226, 232, 240), 2.5f);
        using var minTick = new Pen(Color.FromArgb(255, 100, 116, 139), 1f);
        for (int i = 0; i < 60; i++)
        {
            var st = g.Save();
            g.TranslateTransform(cx, cy);
            g.RotateTransform(i * 6f);
            bool isHour = i % 5 == 0;
            g.DrawLine(isHour ? hourTick : minTick, 0, -r * 0.84f, 0, -r * (isHour ? 0.70f : 0.77f));
            g.Restore(st);
        }

        // Hour hand
        DrawHand(g, cx, cy, angle * 0.5f + 305f, r * 0.48f, 4.5f, Color.FromArgb(255, 241, 245, 249));
        // Minute hand
        DrawHand(g, cx, cy, angle * 1.5f + 60f, r * 0.68f, 3f, Color.FromArgb(255, 203, 213, 225));
        // Second hand
        DrawHand(g, cx, cy, angle * 6f, r * 0.76f, 1.5f, accent);

        using var cap = new SolidBrush(accent);
        g.FillEllipse(cap, cx - 5, cy - 5, 10, 10);
    }

    private static void DrawMetallicBezel(Graphics g, float cx, float cy, float r)
    {
        var outer = new RectangleF(cx - r, cy - r, r * 2, r * 2);
        using (var bezel = new LinearGradientBrush(outer, Color.FromArgb(255, 148, 163, 184), Color.FromArgb(255, 30, 41, 59), 45f))
            g.FillEllipse(bezel, outer);

        var inner = new RectangleF(cx - r * 0.92f, cy - r * 0.92f, r * 1.84f, r * 1.84f);
        using var facePath = new GraphicsPath();
        facePath.AddEllipse(inner);
        using (var face = new PathGradientBrush(facePath)
        {
            CenterColor = Color.FromArgb(255, 38, 52, 74),
            SurroundColors = [Color.FromArgb(255, 15, 23, 42)],
        })
        {
            g.FillEllipse(face, inner);
        }
    }

    private static void DrawHand(Graphics g, float cx, float cy, float degrees, float length, float width, Color color)
    {
        var st = g.Save();
        g.TranslateTransform(cx, cy);
        g.RotateTransform(degrees);
        using var pen = new Pen(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(pen, 0, length * 0.2f, 0, -length);
        g.Restore(st);
    }
}
