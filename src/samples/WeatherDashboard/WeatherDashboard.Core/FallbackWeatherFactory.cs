namespace WeatherDashboard.Core;

public static class FallbackWeatherFactory
{
    public static readonly IReadOnlyList<WeatherLocation> PresetCities =
    [
        new("Amsterdam", "North Holland", "Netherlands", 52.3676, 4.9041, "Europe/Amsterdam", false),
        new("New York", "New York", "United States", 40.7128, -74.0060, "America/New_York", false),
        new("Tokyo", "Tokyo", "Japan", 35.6762, 139.6503, "Asia/Tokyo", false),
        new("Reykjavik", "Capital Region", "Iceland", 64.1466, -21.9426, "Atlantic/Reykjavik", false),
        new("Sydney", "New South Wales", "Australia", -33.8688, 151.2093, "Australia/Sydney", false),
    ];

    public static WeatherSnapshot CreateLoadingOrOfflineSnapshot(WeatherLocation? location = null, string sourceLabel = "Connecting to Open-Meteo...")
    {
        var loc = location ?? PresetCities[0];
        var now = DateTime.Now;
        bool isDay = now.Hour is >= 7 and < 19;

        var current = new CurrentWeather(
            TemperatureC: 14.2,
            ApparentTemperatureC: 12.8,
            HumidityPercent: 68,
            DewPointC: 8.3,
            IsDay: isDay,
            WeatherCode: 2,
            CloudCoverPercent: 42,
            PressureHpa: 1016.4,
            WindSpeedKmh: 18.5,
            WindDirectionDeg: 245,
            WindGustsKmh: 29.0,
            PrecipitationMm: 0.0,
            VisibilityKm: 16.0,
            UvIndex: isDay ? 3.8 : 0.0,
            LocalTime: now);

        var hourly = new List<HourlyForecastPoint>(24);
        var startHour = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0);
        for (int i = 0; i < 24; i++)
        {
            var t = startHour.AddHours(i);
            double wave = Math.Sin((t.Hour - 9) * Math.PI / 12.0);
            double temp = 12.5 + 4.5 * wave;
            int pop = i is >= 5 and <= 9 ? 35 + (i - 5) * 10 : 10;
            bool hDay = t.Hour is >= 7 and < 19;
            hourly.Add(new HourlyForecastPoint(
                t,
                temp,
                temp - 1.2,
                pop,
                pop > 40 ? 0.6 : 0.0,
                Math.Clamp((int)(72 - 14 * wave), 35, 95),
                14.0 + 6.0 * Math.Abs(wave),
                hDay ? Math.Max(0.5, 4.8 * Math.Sin((t.Hour - 6) * Math.PI / 13.0)) : 0.0,
                pop > 45 ? 61 : (i % 3 == 0 ? 1 : 2),
                hDay));
        }

        var daily = new List<DailyForecastPoint>(7);
        int[] codes = [2, 61, 3, 1, 0, 80, 2];
        double[] highs = [17.0, 15.2, 14.1, 16.8, 18.9, 16.0, 17.4];
        double[] lows = [9.2, 8.8, 7.6, 8.4, 10.1, 9.5, 9.8];
        int[] pops = [25, 78, 40, 10, 5, 62, 20];
        for (int d = 0; d < 7; d++)
        {
            var day = DateOnly.FromDateTime(now.AddDays(d));
            daily.Add(new DailyForecastPoint(
                day,
                codes[d],
                highs[d],
                lows[d],
                day.ToDateTime(new TimeOnly(6, 54)).AddMinutes(-d),
                day.ToDateTime(new TimeOnly(19, 18)).AddMinutes(d),
                4.2 + (d % 3) * 0.8,
                pops[d] > 50 ? 4.2 : 0.2,
                pops[d],
                18 + d * 2,
                220 + d * 12));
        }

        return new WeatherSnapshot(
            loc,
            current,
            hourly,
            daily,
            new AirQualityData(24, 32, 7.4, 13.8),
            DateTime.UtcNow,
            IsLiveData: false,
            SourceLabel: sourceLabel);
    }
}
