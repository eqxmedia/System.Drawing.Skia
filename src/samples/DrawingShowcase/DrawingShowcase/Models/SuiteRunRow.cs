namespace DrawingShowcase.Models;

public sealed record SuiteRunRow(
    string SceneId,
    string Title,
    string Category,
    double GdiMs,
    double SkiaMs,
    double Speedup,
    double MatchPercent,
    int MaxDelta,
    bool HasGdiReference,
    string Status);
