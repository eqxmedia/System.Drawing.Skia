namespace TypographyStudio;

public static class PixelParityAnalyzer
{
    public static ParityComparisonResult Compare(byte[] gdiBgra, byte[] skiaBgra, int tolerance)
    {
        int len = Math.Min(gdiBgra.Length, skiaBgra.Length);
        int totalPixels = len / 4;
        byte[] diff = new byte[len];

        int matched = 0;
        long deltaSum = 0;
        int maxDelta = 0;

        for (int i = 0; i < len; i += 4)
        {
            int db = Math.Abs(skiaBgra[i] - gdiBgra[i]);
            int dg = Math.Abs(skiaBgra[i + 1] - gdiBgra[i + 1]);
            int dr = Math.Abs(skiaBgra[i + 2] - gdiBgra[i + 2]);
            int d = Math.Max(dr, Math.Max(dg, db));

            deltaSum += d;
            if (d > maxDelta) maxDelta = d;

            if (d <= tolerance)
            {
                matched++;
                // Muted grayscale base for matching pixels
                byte lum = (byte)((gdiBgra[i + 2] * 30 + gdiBgra[i + 1] * 59 + gdiBgra[i] * 11) / 300);
                diff[i] = lum;
                diff[i + 1] = lum;
                diff[i + 2] = lum;
                diff[i + 3] = 255;
            }
            else
            {
                // High-contrast magenta/amber heatmap for divergent pixels
                int amp = Math.Min(255, 110 + d * 2);
                diff[i] = (byte)(d > 80 ? 220 : 80);
                diff[i + 1] = (byte)(d > 80 ? 40 : 190);
                diff[i + 2] = (byte)amp;
                diff[i + 3] = 255;
            }
        }

        double matchPct = totalPixels > 0 ? matched * 100.0 / totalPixels : 100.0;
        double meanDelta = totalPixels > 0 ? (double)deltaSum / totalPixels : 0.0;
        return new ParityComparisonResult(matchPct, meanDelta, maxDelta, diff);
    }
}
