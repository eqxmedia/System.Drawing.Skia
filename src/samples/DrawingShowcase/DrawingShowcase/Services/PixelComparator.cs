using DrawingShowcase.Abstractions;
using DrawingShowcase.Models;

namespace DrawingShowcase.Services;

public static class PixelComparator
{
    public static PixelDiffMetrics Compare(RenderedFrame? reference, RenderedFrame? candidate, int tolerance = 12)
    {
        if (reference is null || candidate is null || !reference.Succeeded || !candidate.Succeeded ||
            reference.Width != candidate.Width || reference.Height != candidate.Height)
        {
            return new PixelDiffMetrics(0, 0, 0, 0, 0, []);
        }

        int width = reference.Width;
        int height = reference.Height;
        int totalPixels = width * height;
        byte[] a = reference.BgraPixels;
        byte[] b = candidate.BgraPixels;
        var heatmap = new byte[a.Length];

        int matching = 0;
        int maxDelta = 0;
        long sumDelta = 0;

        for (int i = 0; i < a.Length; i += 4)
        {
            int db = Math.Abs(a[i] - b[i]);
            int dg = Math.Abs(a[i + 1] - b[i + 1]);
            int dr = Math.Abs(a[i + 2] - b[i + 2]);
            int da = Math.Abs(a[i + 3] - b[i + 3]);

            int delta = Math.Max(Math.Max(dr, dg), Math.Max(db, da));
            sumDelta += delta;
            if (delta > maxDelta) maxDelta = delta;

            if (delta <= tolerance)
            {
                matching++;
                // Subtle dimmed grayscale background for matching pixels so structure stays recognizable.
                byte lum = (byte)((a[i + 2] * 30 + a[i + 1] * 59 + a[i] * 11) / 500 + 18);
                heatmap[i] = lum;
                heatmap[i + 1] = lum;
                heatmap[i + 2] = (byte)(lum + 6);
                heatmap[i + 3] = 255;
            }
            else
            {
                // High-contrast thermal ramp: cyan -> amber -> magenta.
                float t = Math.Clamp((delta - tolerance) / 140f, 0f, 1f);
                byte r, g, bl;
                if (t < 0.5f)
                {
                    float u = t * 2f;
                    r = (byte)(30 + 225 * u);
                    g = (byte)(210 - 30 * u);
                    bl = (byte)(255 - 230 * u);
                }
                else
                {
                    float u = (t - 0.5f) * 2f;
                    r = 255;
                    g = (byte)(180 - 150 * u);
                    bl = (byte)(25 + 195 * u);
                }
                heatmap[i] = bl;
                heatmap[i + 1] = g;
                heatmap[i + 2] = r;
                heatmap[i + 3] = 255;
            }
        }

        double matchPct = totalPixels > 0 ? (matching * 100.0) / totalPixels : 0.0;
        double meanDelta = totalPixels > 0 ? (double)sumDelta / totalPixels : 0.0;
        return new PixelDiffMetrics(matchPct, meanDelta, maxDelta, totalPixels - matching, totalPixels, heatmap);
    }

    public static bool TryGetPixel(RenderedFrame? frame, int x, int y, out byte r, out byte g, out byte b, out byte a)
    {
        r = g = b = a = 0;
        if (frame is null || !frame.Succeeded || x < 0 || y < 0 || x >= frame.Width || y >= frame.Height)
        {
            return false;
        }

        int idx = (y * frame.Width + x) * 4;
        b = frame.BgraPixels[idx];
        g = frame.BgraPixels[idx + 1];
        r = frame.BgraPixels[idx + 2];
        a = frame.BgraPixels[idx + 3];
        return true;
    }
}
