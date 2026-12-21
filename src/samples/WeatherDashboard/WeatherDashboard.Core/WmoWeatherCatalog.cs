namespace WeatherDashboard.Core;

public static class WmoWeatherCatalog
{
    public static WmoWeatherInfo Describe(int wmoCode, bool isDay = true) => wmoCode switch
    {
        0 => new(0, isDay ? "Clear Sky" : "Clear Night", "Clear", WeatherConditionKind.Clear),
        1 => new(1, isDay ? "Mainly Clear" : "Mostly Clear", "Mainly Clear", WeatherConditionKind.Clear),
        2 => new(2, "Partly Cloudy", "Partly Cloudy", WeatherConditionKind.PartlyCloudy),
        3 => new(3, "Overcast", "Overcast", WeatherConditionKind.Overcast),
        45 => new(45, "Fog", "Fog", WeatherConditionKind.Fog),
        48 => new(48, "Rime Fog", "Rime Fog", WeatherConditionKind.Fog),
        51 => new(51, "Light Drizzle", "Drizzle", WeatherConditionKind.Drizzle),
        53 => new(53, "Moderate Drizzle", "Drizzle", WeatherConditionKind.Drizzle),
        55 => new(55, "Dense Drizzle", "Heavy Drizzle", WeatherConditionKind.Drizzle),
        56 or 57 => new(wmoCode, "Freezing Drizzle", "Frz. Drizzle", WeatherConditionKind.Drizzle),
        61 => new(61, "Slight Rain", "Light Rain", WeatherConditionKind.Rain),
        63 => new(63, "Moderate Rain", "Rain", WeatherConditionKind.Rain),
        65 => new(65, "Heavy Rain", "Heavy Rain", WeatherConditionKind.Rain),
        66 or 67 => new(wmoCode, "Freezing Rain", "Frz. Rain", WeatherConditionKind.Rain),
        71 => new(71, "Slight Snowfall", "Light Snow", WeatherConditionKind.Snow),
        73 => new(73, "Moderate Snowfall", "Snow", WeatherConditionKind.Snow),
        75 => new(75, "Heavy Snowfall", "Heavy Snow", WeatherConditionKind.Snow),
        77 => new(77, "Snow Grains", "Snow Grains", WeatherConditionKind.Snow),
        80 => new(80, "Slight Rain Showers", "Showers", WeatherConditionKind.Showers),
        81 => new(81, "Moderate Rain Showers", "Showers", WeatherConditionKind.Showers),
        82 => new(82, "Violent Rain Showers", "Heavy Showers", WeatherConditionKind.Showers),
        85 or 86 => new(wmoCode, "Snow Showers", "Snow Showers", WeatherConditionKind.Snow),
        95 => new(95, "Thunderstorm", "Thunderstorm", WeatherConditionKind.Thunderstorm),
        96 or 99 => new(wmoCode, "Thunderstorm with Hail", "Hail Storm", WeatherConditionKind.Thunderstorm),
        _ => new(wmoCode, "Variable Conditions", "Variable", WeatherConditionKind.PartlyCloudy),
    };

    public static string CompassDirection(double degrees)
    {
        string[] dirs = ["N", "NNE", "NE", "ENE", "E", "ESE", "SE", "SSE", "S", "SSW", "SW", "WSW", "W", "WNW", "NW", "NNW"];
        double normalized = ((degrees % 360.0) + 360.0) % 360.0;
        int idx = (int)Math.Round(normalized / 22.5) % 16;
        return dirs[idx];
    }

    public static string UvCategory(double uv) => uv switch
    {
        < 3.0 => "Low",
        < 6.0 => "Moderate",
        < 8.0 => "High",
        < 11.0 => "Very High",
        _ => "Extreme",
    };

    public static string AqiCategory(int euAqi) => euAqi switch
    {
        <= 20 => "Good",
        <= 40 => "Fair",
        <= 60 => "Moderate",
        <= 80 => "Poor",
        <= 100 => "Very Poor",
        _ => "Hazardous",
    };

    public static string PressureTrend(double hpa) => hpa switch
    {
        < 1002.0 => "Low · Stormy",
        < 1011.0 => "Falling · Unsettled",
        <= 1020.0 => "Normal · Steady",
        <= 1028.0 => "High · Fair",
        _ => "Very High · Dry",
    };
}
