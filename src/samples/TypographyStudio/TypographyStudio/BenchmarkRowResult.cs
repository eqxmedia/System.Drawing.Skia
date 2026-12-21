namespace TypographyStudio;

public sealed record BenchmarkRowResult(
    string SceneId,
    string Title,
    string Category,
    double GdiMs,
    double SkiaMs,
    double MatchPercent);
