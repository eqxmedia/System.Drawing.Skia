namespace WeatherDashboard.Core;

public sealed record AirQualityData(
    int EuropeanAqi,
    int UsAqi,
    double Pm25,
    double Pm10);
