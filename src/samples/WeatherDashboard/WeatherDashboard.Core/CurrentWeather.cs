namespace WeatherDashboard.Core;

public sealed record CurrentWeather(
    double TemperatureC,
    double ApparentTemperatureC,
    int HumidityPercent,
    double DewPointC,
    bool IsDay,
    int WeatherCode,
    int CloudCoverPercent,
    double PressureHpa,
    double WindSpeedKmh,
    double WindDirectionDeg,
    double WindGustsKmh,
    double PrecipitationMm,
    double VisibilityKm,
    double UvIndex,
    DateTime LocalTime);
