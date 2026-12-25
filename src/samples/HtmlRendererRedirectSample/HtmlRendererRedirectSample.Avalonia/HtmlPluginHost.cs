using System.Reflection;

namespace HtmlRendererRedirectSample.Avalonia;

internal sealed class HtmlPluginHost
{
    private readonly MethodInfo _renderMethod;
    private readonly MethodInfo _defaultHtmlMethod;

    public HtmlPluginHost(Assembly pluginAssembly)
    {
        Type rendererType = pluginAssembly.GetType("HtmlRendererPlugin.HtmlDocumentRenderer", throwOnError: true)!;
        _renderMethod = rendererType.GetMethod("RenderHtmlPng", BindingFlags.Public | BindingFlags.Static)
            ?? throw new MissingMethodException("HtmlRendererPlugin.HtmlDocumentRenderer", "RenderHtmlPng");
        _defaultHtmlMethod = rendererType.GetMethod("GetDefaultCustomHtml", BindingFlags.Public | BindingFlags.Static)
            ?? throw new MissingMethodException("HtmlRendererPlugin.HtmlDocumentRenderer", "GetDefaultCustomHtml");
    }

    public string GetDefaultCustomHtml() => (string)_defaultHtmlMethod.Invoke(null, null)!;

    public HtmlRenderResult Render(int templateIndex, int width, int height, double fontScale, int themeSeed, string? customHtml)
    {
        object?[] args = [templateIndex, width, height, fontScale, themeSeed, customHtml, null, 0.0];
        byte[] pngBytes = (byte[])_renderMethod.Invoke(null, args)!;
        string assemblyName = (string)(args[6] ?? "Unknown");
        double elapsedMs = (double)(args[7] ?? 0.0);
        return new HtmlRenderResult(pngBytes, assemblyName, elapsedMs);
    }
}
