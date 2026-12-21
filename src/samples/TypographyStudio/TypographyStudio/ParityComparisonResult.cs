namespace TypographyStudio;

public sealed record ParityComparisonResult(
    double MatchPercent,
    double MeanChannelDelta,
    int MaxChannelDelta,
    byte[] DiffBgraPixels);
