namespace WeatherDashboard.Core;

public sealed record RenderedDashboardFrame(
    byte[] BgraPixels,
    int Width,
    int Height,
    double ElapsedMs,
    string EngineName,
    IReadOnlyList<HitRegion> HitRegions,
    float HourlyPlotLeft,
    float HourlyPlotTop,
    float HourlyPlotWidth,
    float HourlyPlotHeight,
    int HourlyPointCount);
