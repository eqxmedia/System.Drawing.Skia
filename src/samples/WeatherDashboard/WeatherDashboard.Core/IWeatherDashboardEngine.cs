namespace WeatherDashboard.Core;

public interface IWeatherDashboardEngine
{
    string EngineName { get; }
    string ShortName { get; }
    bool IsNativeGdi { get; }

    RenderedDashboardFrame Render(
        WeatherSnapshot snapshot,
        DashboardInteractionState state,
        int width,
        int height);
}
