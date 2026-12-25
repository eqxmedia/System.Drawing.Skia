using SkiaSharp;

namespace System.Drawing.Skia.ParityGate;

internal static class PixelParityCalculator
{
    public static (double ParityPercent, double MeanDelta, MatchLevel Level) CompareBgra(
        byte[] gdiBgra,
        byte[] skiaBgra,
        int toleranceRgb)
    {
        int pixelCount = Math.Min(gdiBgra.Length, skiaBgra.Length) / 4;
        if (pixelCount <= 0)
        {
            return (0.0, 255.0, MatchLevel.LowParity);
        }

        int matchingPixels = 0;
        long deltaSum = 0;
        int byteLen = pixelCount * 4;
        for (int i = 0; i < byteLen; i += 4)
        {
            int db = Math.Abs(gdiBgra[i] - skiaBgra[i]);
            int dg = Math.Abs(gdiBgra[i + 1] - skiaBgra[i + 1]);
            int dr = Math.Abs(gdiBgra[i + 2] - skiaBgra[i + 2]);
            int da = Math.Abs(gdiBgra[i + 3] - skiaBgra[i + 3]);
            int maxDiff = Math.Max(Math.Max(dr, dg), Math.Max(db, da));
            if (maxDiff <= toleranceRgb)
            {
                matchingPixels++;
            }

            deltaSum += (dr + dg + db + da) / 4;
        }

        double parityPercent = matchingPixels * 100.0 / pixelCount;
        double meanDelta = deltaSum / (double)pixelCount;
        return (parityPercent, meanDelta, ClassifyMatchLevel(parityPercent));
    }

    public static (double ParityPercent, double MeanDelta, MatchLevel Level) ComparePng(
        byte[] gdiPng,
        byte[] skiaPng,
        int toleranceRgb)
    {
        using SKBitmap gdiBitmap = DecodeToBgra8888(gdiPng);
        using SKBitmap skiaBitmap = DecodeToBgra8888(skiaPng);
        if (gdiBitmap.Width != skiaBitmap.Width || gdiBitmap.Height != skiaBitmap.Height)
        {
            return (0.0, 255.0, MatchLevel.LowParity);
        }

        byte[] gdiBytes = gdiBitmap.GetPixelSpan().ToArray();
        byte[] skiaBytes = skiaBitmap.GetPixelSpan().ToArray();
        return CompareBgra(gdiBytes, skiaBytes, toleranceRgb);
    }

    public static MatchLevel ClassifyMatchLevel(double parityPercent)
    {
        if (parityPercent >= 99.9)
        {
            return MatchLevel.BitExact;
        }

        if (parityPercent >= 98.0)
        {
            return MatchLevel.NearIdentical;
        }

        if (parityPercent >= 95.0)
        {
            return MatchLevel.ExcellentParity;
        }

        if (parityPercent >= 90.0)
        {
            return MatchLevel.HighParity;
        }

        if (parityPercent >= 80.0)
        {
            return MatchLevel.GoodParity;
        }

        return MatchLevel.LowParity;
    }

    public static string FormatMatchLevel(MatchLevel level)
    {
        return level switch
        {
            MatchLevel.BitExact => "Bit-Exact",
            MatchLevel.NearIdentical => "Near-Identical",
            MatchLevel.ExcellentParity => "Excellent Parity",
            MatchLevel.HighParity => "High Parity",
            MatchLevel.GoodParity => "Good Parity",
            _ => "Low Parity",
        };
    }

    public static MatchLevel ParseMatchLevel(string label)
    {
        return label switch
        {
            "Bit-Exact" => MatchLevel.BitExact,
            "Near-Identical" => MatchLevel.NearIdentical,
            "Excellent Parity" => MatchLevel.ExcellentParity,
            "High Parity" => MatchLevel.HighParity,
            "Good Parity" => MatchLevel.GoodParity,
            _ => MatchLevel.LowParity,
        };
    }

    public static double Median(IReadOnlyList<double> values)
    {
        if (values.Count == 0)
        {
            return 0.0;
        }

        double[] sorted = [.. values];
        Array.Sort(sorted);
        int mid = sorted.Length / 2;
        return sorted.Length % 2 == 1
            ? sorted[mid]
            : (sorted[mid - 1] + sorted[mid]) * 0.5;
    }

    private static SKBitmap DecodeToBgra8888(byte[] pngBytes)
    {
        using var skData = SKData.CreateCopy(pngBytes);
        using var codec = SKCodec.Create(skData)
            ?? throw new InvalidOperationException("Failed to decode rendered PNG image.");
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        var bitmap = new SKBitmap(info);
        SKCodecResult result = codec.GetPixels(info, bitmap.GetPixels());
        if (result != SKCodecResult.Success && result != SKCodecResult.IncompleteInput)
        {
            bitmap.Dispose();
            throw new InvalidOperationException($"Failed to read PNG pixels: {result}.");
        }

        return bitmap;
    }
}
