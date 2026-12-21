namespace WeatherDashboard.Core;

public sealed class DashboardInteractionState
{
    public WeatherEngineKind EngineKind { get; set; } = WeatherEngineKind.SkiaShim;
    public bool IsNativeGdiAvailable { get; set; }
    public TemperatureUnit Unit { get; set; } = TemperatureUnit.Celsius;
    public float MouseX { get; set; } = -1f;
    public float MouseY { get; set; } = -1f;
    public DashboardHitAction HoveredAction { get; set; } = DashboardHitAction.None;
    public int HoveredPayloadIndex { get; set; } = -1;
    public int HoveredHourIndex { get; set; } = -1;
    public int SelectedDayIndex { get; set; }
    public float AnimationTime { get; set; }
    public float SplitCurtainRatio { get; set; } = 0.5f;
    public bool IsDraggingSplitCurtain { get; set; }
    public bool IsSearchFocused { get; set; }
    public string SearchQuery { get; set; } = string.Empty;
    public bool IsLoading { get; set; }
    public string StatusMessage { get; set; } = "Detecting current location...";
    public double LastSkiaMs { get; set; }
    public double LastGdiMs { get; set; }
    public double LastSplitMatchPercent { get; set; }
    public double CurrentFps { get; set; }

    public string FormatTemp(double tempC, bool includeUnit = true)
    {
        double val = Unit == TemperatureUnit.Fahrenheit ? (tempC * 9.0 / 5.0) + 32.0 : tempC;
        return includeUnit ? $"{val:F0}°{(Unit == TemperatureUnit.Fahrenheit ? "F" : "C")}" : $"{val:F0}°";
    }

    public string FormatTempDecimal(double tempC)
    {
        double val = Unit == TemperatureUnit.Fahrenheit ? (tempC * 9.0 / 5.0) + 32.0 : tempC;
        return $"{val:F1}°{(Unit == TemperatureUnit.Fahrenheit ? "F" : "C")}";
    }

    public string FormatWind(double kmh)
    {
        if (Unit == TemperatureUnit.Fahrenheit)
        {
            return $"{kmh * 0.621371:F0} mph";
        }

        return $"{kmh:F0} km/h";
    }

    public string FormatVisibility(double km)
    {
        if (Unit == TemperatureUnit.Fahrenheit)
        {
            return $"{km * 0.621371:F1} mi";
        }

        return $"{km:F1} km";
    }
}
