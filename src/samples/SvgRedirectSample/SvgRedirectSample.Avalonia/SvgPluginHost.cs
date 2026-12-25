using System.Reflection;

namespace SvgRedirectSample.Avalonia;

internal sealed class SvgPluginHost
{
    private readonly MethodInfo _renderMethod;
    private readonly MethodInfo _defaultSvgMethod;

    public SvgPluginHost(Assembly pluginAssembly)
    {
        Type rendererType = pluginAssembly.GetType("SvgPlugin.SvgSceneRenderer", throwOnError: true)!;
        _renderMethod = rendererType.GetMethod("RenderScenePng", BindingFlags.Public | BindingFlags.Static)
            ?? throw new MissingMethodException("SvgPlugin.SvgSceneRenderer", "RenderScenePng");
        _defaultSvgMethod = rendererType.GetMethod("GetDefaultCustomSvg", BindingFlags.Public | BindingFlags.Static)
            ?? throw new MissingMethodException("SvgPlugin.SvgSceneRenderer", "GetDefaultCustomSvg");
    }

    public string GetDefaultCustomSvg() => (string)_defaultSvgMethod.Invoke(null, null)!;

    public SvgRenderResult Render(int sceneIndex, int width, int height, double phase, double parameter, int seed, string? customSvg)
    {
        object?[] args = [sceneIndex, width, height, phase, parameter, seed, customSvg, null, 0.0];
        byte[] pngBytes = (byte[])_renderMethod.Invoke(null, args)!;
        string assemblyName = (string)(args[7] ?? "Unknown");
        double elapsedMs = (double)(args[8] ?? 0.0);
        return new SvgRenderResult(pngBytes, assemblyName, elapsedMs);
    }
}
