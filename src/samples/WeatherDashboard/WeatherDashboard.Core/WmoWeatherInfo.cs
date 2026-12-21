namespace WeatherDashboard.Core;

public sealed record WmoWeatherInfo(
    int Code,
    string Title,
    string ShortTitle,
    WeatherConditionKind ConditionKind);
