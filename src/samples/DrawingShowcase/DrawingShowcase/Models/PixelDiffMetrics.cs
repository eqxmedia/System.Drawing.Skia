namespace DrawingShowcase.Models;

public sealed record PixelDiffMetrics(
    double MatchPercent,
    double MeanDelta,
    int MaxDelta,
    int DifferingPixels,
    int TotalPixels,
    byte[] DiffHeatmapBgra);
