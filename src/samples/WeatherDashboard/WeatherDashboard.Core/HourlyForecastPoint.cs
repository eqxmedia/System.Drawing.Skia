namespace WeatherDashboard.Core;

public sealed record HourlyForecastPoint(
    DateTime Time,
    double TemperatureC,
    double ApparentTemperatureC,
    int PrecipitationProbability,
    double PrecipitationMm,
    int HumidityPercent,
    double WindSpeedKmh,
    double UvIndex,
    int WeatherCode,
    bool IsDay);
