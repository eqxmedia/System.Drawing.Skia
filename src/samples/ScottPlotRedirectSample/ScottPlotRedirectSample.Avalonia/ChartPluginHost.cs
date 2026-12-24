using System.Reflection;

namespace ScottPlotRedirectSample.Avalonia;

internal sealed class ChartPluginHost
{
    private readonly MethodInfo _renderMethod;

    public ChartPluginHost(Assembly pluginAssembly)
    {
        Type generatorType = pluginAssembly.GetType("ScottPlotChartPlugin.ChartGenerator", throwOnError: true)!;
        _renderMethod = generatorType.GetMethod("RenderChartPng", BindingFlags.Public | BindingFlags.Static)
            ?? throw new MissingMethodException("ScottPlotChartPlugin.ChartGenerator", "RenderChartPng");
    }

    public ChartRenderResult Render(int chartIndex, int width, int height, double phase, double parameter, int seed)
    {
        object?[] args = [chartIndex, width, height, phase, parameter, seed, null, 0.0];
        byte[] pngBytes = (byte[])_renderMethod.Invoke(null, args)!;
        string assemblyName = (string)(args[6] ?? "Unknown");
        double elapsedMs = (double)(args[7] ?? 0.0);
        return new ChartRenderResult(pngBytes, assemblyName, elapsedMs);
    }
}
