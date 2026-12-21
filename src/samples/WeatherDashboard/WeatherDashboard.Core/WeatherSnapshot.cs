namespace WeatherDashboard.Core;

public sealed record WeatherSnapshot(
    WeatherLocation Location,
    CurrentWeather Current,
    IReadOnlyList<HourlyForecastPoint> Hourly,
    IReadOnlyList<DailyForecastPoint> Daily,
    AirQualityData? AirQuality,
    DateTime FetchedUtc,
    bool IsLiveData,
    string SourceLabel);
