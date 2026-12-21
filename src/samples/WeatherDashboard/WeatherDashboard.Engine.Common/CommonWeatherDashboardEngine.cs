using WeatherDashboard.Renderer;

namespace WeatherDashboard.Engine.Common;

public sealed class CommonWeatherDashboardEngine : WeatherDashboardEngineBase
{
    public override string EngineName => "System.Drawing.Common (Native GDI+)";
    public override string ShortName => "GDI+";
    public override bool IsNativeGdi => true;
}
