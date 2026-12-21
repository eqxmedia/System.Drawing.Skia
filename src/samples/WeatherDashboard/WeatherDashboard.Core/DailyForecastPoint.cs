namespace WeatherDashboard.Core;

public sealed record DailyForecastPoint(
    DateOnly Date,
    int WeatherCode,
    double TempMaxC,
    double TempMinC,
    DateTime Sunrise,
    DateTime Sunset,
    double UvIndexMax,
    double PrecipitationSumMm,
    int PrecipitationProbabilityMax,
    double WindSpeedMaxKmh,
    double WindDirectionDominantDeg);
