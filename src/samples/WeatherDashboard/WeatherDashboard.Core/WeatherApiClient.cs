using System.Globalization;
using System.Net.Http;
using System.Text.Json;

namespace WeatherDashboard.Core;

public sealed class WeatherApiClient : IDisposable
{
    private readonly HttpClient _http;

    public WeatherApiClient()
    {
        _http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(10),
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("System.Drawing.Skia-WeatherDashboard/1.0");
    }

    public async Task<WeatherLocation?> DetectCurrentLocationAsync(CancellationToken ct = default)
    {
        // Provider 1: ipwho.is (HTTPS, no key)
        try
        {
            using var resp = await _http.GetAsync("https://ipwho.is/", ct).ConfigureAwait(false);
            if (resp.IsSuccessStatusCode)
            {
                await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
                var root = doc.RootElement;
                if (!root.TryGetProperty("success", out var ok) || ok.GetBoolean())
                {
                    string city = GetString(root, "city");
                    string region = GetString(root, "region");
                    string country = GetString(root, "country");
                    double lat = GetDouble(root, "latitude");
                    double lon = GetDouble(root, "longitude");
                    string tz = root.TryGetProperty("timezone", out var tzObj) && tzObj.ValueKind == JsonValueKind.Object
                        ? GetString(tzObj, "id", "auto")
                        : "auto";
                    if (!string.IsNullOrWhiteSpace(city) && (Math.Abs(lat) > 0.001 || Math.Abs(lon) > 0.001))
                    {
                        return new WeatherLocation(city, region, country, lat, lon, tz, IsAutoDetected: true);
                    }
                }
            }
        }
        catch
        {
            // Fall through to secondary IP geolocation provider.
        }

        // Provider 2: ipapi.co (HTTPS, no key)
        try
        {
            using var resp = await _http.GetAsync("https://ipapi.co/json/", ct).ConfigureAwait(false);
            if (resp.IsSuccessStatusCode)
            {
                await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
                var root = doc.RootElement;
                string city = GetString(root, "city");
                string region = GetString(root, "region");
                string country = GetString(root, "country_name");
                double lat = GetDouble(root, "latitude");
                double lon = GetDouble(root, "longitude");
                string tz = GetString(root, "timezone", "auto");
                if (!string.IsNullOrWhiteSpace(city) && (Math.Abs(lat) > 0.001 || Math.Abs(lon) > 0.001))
                {
                    return new WeatherLocation(city, region, country, lat, lon, tz, IsAutoDetected: true);
                }
            }
        }
        catch
        {
            // Fall through to tertiary IP geolocation provider.
        }

        // Provider 3: ip-api.com (no key)
        try
        {
            using var resp = await _http.GetAsync("http://ip-api.com/json/?fields=status,country,regionName,city,lat,lon,timezone", ct).ConfigureAwait(false);
            if (resp.IsSuccessStatusCode)
            {
                await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
                var root = doc.RootElement;
                if (string.Equals(GetString(root, "status"), "success", StringComparison.OrdinalIgnoreCase))
                {
                    return new WeatherLocation(
                        GetString(root, "city", "Unknown"),
                        GetString(root, "regionName"),
                        GetString(root, "country"),
                        GetDouble(root, "lat"),
                        GetDouble(root, "lon"),
                        GetString(root, "timezone", "auto"),
                        IsAutoDetected: true);
                }
            }
        }
        catch
        {
            // Offline or blocked; caller falls back gracefully.
        }

        return null;
    }

    public async Task<WeatherLocation?> SearchCityAsync(string query, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return null;
        }

        string url = $"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(query.Trim())}&count=1&language=en&format=json";
        using var resp = await _http.GetAsync(url, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
        if (!doc.RootElement.TryGetProperty("results", out var results) || results.GetArrayLength() == 0)
        {
            return null;
        }

        var first = results[0];
        return new WeatherLocation(
            GetString(first, "name", query.Trim()),
            GetString(first, "admin1"),
            GetString(first, "country"),
            GetDouble(first, "latitude"),
            GetDouble(first, "longitude"),
            GetString(first, "timezone", "auto"),
            IsAutoDetected: false);
    }

    public async Task<WeatherSnapshot> FetchWeatherAsync(WeatherLocation location, CancellationToken ct = default)
    {
        string lat = location.Latitude.ToString("F4", CultureInfo.InvariantCulture);
        string lon = location.Longitude.ToString("F4", CultureInfo.InvariantCulture);

        string forecastUrl =
            $"https://api.open-meteo.com/v1/forecast?latitude={lat}&longitude={lon}" +
            "&current=temperature_2m,relative_humidity_2m,apparent_temperature,is_day,precipitation,weather_code,cloud_cover,pressure_msl,wind_speed_10m,wind_direction_10m,wind_gusts_10m" +
            "&hourly=temperature_2m,relative_humidity_2m,dew_point_2m,apparent_temperature,precipitation_probability,precipitation,weather_code,visibility,wind_speed_10m,uv_index,is_day" +
            "&daily=weather_code,temperature_2m_max,temperature_2m_min,sunrise,sunset,uv_index_max,precipitation_sum,precipitation_probability_max,wind_speed_10m_max,wind_direction_10m_dominant" +
            "&timezone=auto&forecast_days=7";

        string aqiUrl =
            $"https://air-quality-api.open-meteo.com/v1/air-quality?latitude={lat}&longitude={lon}&current=european_aqi,us_aqi,pm10,pm2_5";

        var forecastTask = _http.GetAsync(forecastUrl, ct);
        var aqiTask = TryFetchAirQualityAsync(aqiUrl, ct);

        using var forecastResp = await forecastTask.ConfigureAwait(false);
        forecastResp.EnsureSuccessStatusCode();
        await using var stream = await forecastResp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
        var root = doc.RootElement;

        string resolvedTz = GetString(root, "timezone", location.Timezone);
        var updatedLocation = location with { Timezone = resolvedTz };

        var curEl = root.GetProperty("current");
        DateTime currentTime = ParseIsoDateTime(GetString(curEl, "time"), DateTime.Now);

        // Parse hourly arrays
        var hourlyEl = root.GetProperty("hourly");
        var hTimes = hourlyEl.GetProperty("time");
        var hTemps = hourlyEl.GetProperty("temperature_2m");
        var hApp = hourlyEl.GetProperty("apparent_temperature");
        var hHum = hourlyEl.GetProperty("relative_humidity_2m");
        var hDew = hourlyEl.GetProperty("dew_point_2m");
        var hPop = hourlyEl.GetProperty("precipitation_probability");
        var hPrecip = hourlyEl.GetProperty("precipitation");
        var hCode = hourlyEl.GetProperty("weather_code");
        var hVis = hourlyEl.GetProperty("visibility");
        var hWind = hourlyEl.GetProperty("wind_speed_10m");
        var hUv = hourlyEl.GetProperty("uv_index");
        var hDay = hourlyEl.GetProperty("is_day");

        int totalHours = hTimes.GetArrayLength();
        int startIdx = 0;
        for (int i = 0; i < totalHours; i++)
        {
            var ht = ParseIsoDateTime(hTimes[i].GetString(), currentTime);
            if (ht >= new DateTime(currentTime.Year, currentTime.Month, currentTime.Day, currentTime.Hour, 0, 0))
            {
                startIdx = i;
                break;
            }
        }

        double currentDewPoint = startIdx < totalHours ? GetArrayDouble(hDew, startIdx, 8.0) : 8.0;
        double currentVisKm = startIdx < totalHours ? GetArrayDouble(hVis, startIdx, 16000.0) / 1000.0 : 16.0;
        double currentUv = startIdx < totalHours ? GetArrayDouble(hUv, startIdx, 0.0) : 0.0;

        var current = new CurrentWeather(
            TemperatureC: GetDouble(curEl, "temperature_2m"),
            ApparentTemperatureC: GetDouble(curEl, "apparent_temperature"),
            HumidityPercent: (int)Math.Round(GetDouble(curEl, "relative_humidity_2m")),
            DewPointC: currentDewPoint,
            IsDay: GetInt(curEl, "is_day", 1) == 1,
            WeatherCode: GetInt(curEl, "weather_code"),
            CloudCoverPercent: (int)Math.Round(GetDouble(curEl, "cloud_cover")),
            PressureHpa: GetDouble(curEl, "pressure_msl", 1013.2),
            WindSpeedKmh: GetDouble(curEl, "wind_speed_10m"),
            WindDirectionDeg: GetDouble(curEl, "wind_direction_10m"),
            WindGustsKmh: GetDouble(curEl, "wind_gusts_10m"),
            PrecipitationMm: GetDouble(curEl, "precipitation"),
            VisibilityKm: currentVisKm,
            UvIndex: currentUv,
            LocalTime: currentTime);

        var hourly = new List<HourlyForecastPoint>(24);
        int endIdx = Math.Min(totalHours, startIdx + 24);
        for (int i = startIdx; i < endIdx; i++)
        {
            hourly.Add(new HourlyForecastPoint(
                Time: ParseIsoDateTime(hTimes[i].GetString(), currentTime.AddHours(i - startIdx)),
                TemperatureC: GetArrayDouble(hTemps, i),
                ApparentTemperatureC: GetArrayDouble(hApp, i),
                PrecipitationProbability: (int)Math.Round(GetArrayDouble(hPop, i)),
                PrecipitationMm: GetArrayDouble(hPrecip, i),
                HumidityPercent: (int)Math.Round(GetArrayDouble(hHum, i)),
                WindSpeedKmh: GetArrayDouble(hWind, i),
                UvIndex: GetArrayDouble(hUv, i),
                WeatherCode: (int)Math.Round(GetArrayDouble(hCode, i)),
                IsDay: GetArrayDouble(hDay, i, 1.0) >= 0.5));
        }

        // Parse 7-day daily arrays
        var dailyEl = root.GetProperty("daily");
        var dTimes = dailyEl.GetProperty("time");
        var dCode = dailyEl.GetProperty("weather_code");
        var dMax = dailyEl.GetProperty("temperature_2m_max");
        var dMin = dailyEl.GetProperty("temperature_2m_min");
        var dRise = dailyEl.GetProperty("sunrise");
        var dSet = dailyEl.GetProperty("sunset");
        var dUv = dailyEl.GetProperty("uv_index_max");
        var dPrecipSum = dailyEl.GetProperty("precipitation_sum");
        var dPopMax = dailyEl.GetProperty("precipitation_probability_max");
        var dWindMax = dailyEl.GetProperty("wind_speed_10m_max");
        var dWindDir = dailyEl.GetProperty("wind_direction_10m_dominant");

        int dayCount = dTimes.GetArrayLength();
        var daily = new List<DailyForecastPoint>(dayCount);
        for (int i = 0; i < dayCount; i++)
        {
            var date = DateOnly.TryParse(dTimes[i].GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDate)
                ? parsedDate
                : DateOnly.FromDateTime(currentTime.AddDays(i));

            daily.Add(new DailyForecastPoint(
                Date: date,
                WeatherCode: (int)Math.Round(GetArrayDouble(dCode, i)),
                TempMaxC: GetArrayDouble(dMax, i),
                TempMinC: GetArrayDouble(dMin, i),
                Sunrise: ParseIsoDateTime(dRise[i].GetString(), date.ToDateTime(new TimeOnly(6, 45))),
                Sunset: ParseIsoDateTime(dSet[i].GetString(), date.ToDateTime(new TimeOnly(19, 15))),
                UvIndexMax: GetArrayDouble(dUv, i),
                PrecipitationSumMm: GetArrayDouble(dPrecipSum, i),
                PrecipitationProbabilityMax: (int)Math.Round(GetArrayDouble(dPopMax, i)),
                WindSpeedMaxKmh: GetArrayDouble(dWindMax, i),
                WindDirectionDominantDeg: GetArrayDouble(dWindDir, i)));
        }

        var aqi = await aqiTask.ConfigureAwait(false);
        return new WeatherSnapshot(
            updatedLocation,
            current,
            hourly,
            daily,
            aqi,
            DateTime.UtcNow,
            IsLiveData: true,
            SourceLabel: "Live · Open-Meteo");
    }

    private async Task<AirQualityData?> TryFetchAirQualityAsync(string url, CancellationToken ct)
    {
        try
        {
            using var resp = await _http.GetAsync(url, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                return null;
            }

            await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
            if (!doc.RootElement.TryGetProperty("current", out var cur))
            {
                return null;
            }

            return new AirQualityData(
                EuropeanAqi: (int)Math.Round(GetDouble(cur, "european_aqi", 20)),
                UsAqi: (int)Math.Round(GetDouble(cur, "us_aqi", 25)),
                Pm25: GetDouble(cur, "pm2_5", 6.0),
                Pm10: GetDouble(cur, "pm10", 12.0));
        }
        catch
        {
            return null;
        }
    }

    private static DateTime ParseIsoDateTime(string? value, DateTime fallback)
        => DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt) ? dt : fallback;

    private static string GetString(JsonElement el, string prop, string fallback = "")
        => el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? fallback) : fallback;

    private static double GetDouble(JsonElement el, string prop, double fallback = 0.0)
        => el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : fallback;

    private static int GetInt(JsonElement el, string prop, int fallback = 0)
        => el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : fallback;

    private static double GetArrayDouble(JsonElement arr, int index, double fallback = 0.0)
        => index < arr.GetArrayLength() && arr[index].ValueKind == JsonValueKind.Number ? arr[index].GetDouble() : fallback;

    public void Dispose() => _http.Dispose();
}
