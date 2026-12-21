using WeatherDashboard.Renderer;

namespace WeatherDashboard.Engine.Skia;

public sealed class SkiaWeatherDashboardEngine : WeatherDashboardEngineBase
{
    public override string EngineName => "System.Drawing.Skia (Shim)";
    public override string ShortName => "Skia";
    public override bool IsNativeGdi => false;
}
