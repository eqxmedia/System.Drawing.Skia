namespace WeatherDashboard.Core;

public sealed record WeatherLocation(
    string City,
    string Region,
    string Country,
    double Latitude,
    double Longitude,
    string Timezone,
    bool IsAutoDetected)
{
    public string DisplayName => string.IsNullOrWhiteSpace(Region) || string.Equals(Region, City, StringComparison.OrdinalIgnoreCase)
        ? $"{City}, {Country}"
        : $"{City}, {Region}, {Country}";
}
