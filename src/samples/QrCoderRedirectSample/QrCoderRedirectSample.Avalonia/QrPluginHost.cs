using System.Reflection;

namespace QrCoderRedirectSample.Avalonia;

internal sealed class QrPluginHost
{
    private readonly MethodInfo _renderMethod;

    public QrPluginHost(Assembly pluginAssembly)
    {
        Type rendererType = pluginAssembly.GetType("QrCoderPlugin.QrCodeRenderer", throwOnError: true)!;
        _renderMethod = rendererType.GetMethod("RenderQrPng", BindingFlags.Public | BindingFlags.Static)
            ?? throw new MissingMethodException("QrCoderPlugin.QrCodeRenderer", "RenderQrPng");
    }

    public QrRenderResult Render(int styleIndex, string payload, int eccLevelIndex, int pixelsPerModule, int paletteSeed)
    {
        object?[] args = [styleIndex, payload, eccLevelIndex, pixelsPerModule, paletteSeed, null, 0.0];
        byte[] pngBytes = (byte[])_renderMethod.Invoke(null, args)!;
        string assemblyName = (string)(args[5] ?? "Unknown");
        double elapsedMs = (double)(args[6] ?? 0.0);
        return new QrRenderResult(pngBytes, assemblyName, elapsedMs);
    }
}
