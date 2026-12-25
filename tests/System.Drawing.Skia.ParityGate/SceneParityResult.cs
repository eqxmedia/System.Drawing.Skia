namespace System.Drawing.Skia.ParityGate;

internal sealed record SceneParityResult(
    string Suite,
    string SceneId,
    double ParityPercent,
    double MeanDelta,
    MatchLevel MatchLevel,
    double GdiMs,
    double SkiaMs)
{
    public double SpeedRatio => GdiMs > 0.001 ? SkiaMs / GdiMs : 1.0;
}
