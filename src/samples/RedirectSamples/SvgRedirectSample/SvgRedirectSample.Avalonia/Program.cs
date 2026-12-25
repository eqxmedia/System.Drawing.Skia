using System.Reflection;
using Avalonia;
using RedirectSample.Common;

namespace SvgRedirectSample.Avalonia;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        string pluginPath = Path.Combine(AppContext.BaseDirectory, "plugin", "SvgPlugin.dll");
        string facadePath = Path.Combine(AppContext.BaseDirectory, "facade", "System.Drawing.Common.dll");
        if (!File.Exists(pluginPath) || !File.Exists(facadePath))
        {
            Console.Error.WriteLine($"Required files not found:\n{pluginPath}\n{facadePath}");
            return 1;
        }

        int verifyIdx = Array.FindIndex(args, static a => string.Equals(a, "--verify", StringComparison.OrdinalIgnoreCase));
        if (verifyIdx >= 0)
        {
            return RunHeadlessVerification(pluginPath, facadePath);
        }

        App.PluginPath = pluginPath;
        App.FacadePath = facadePath;

        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace()
            .StartWithClassicDesktopLifetime(args);
    }

    private static int RunHeadlessVerification(string pluginPath, string facadePath)
    {
        try
        {
            var skiaContext = new SkiaDrawingLoadContext(pluginPath, facadePath);
            Assembly pluginAssembly = skiaContext.LoadFromAssemblyPath(pluginPath);
            var host = new SvgPluginHost(pluginAssembly);

            for (int i = 0; i < 5; i++)
            {
                string? custom = i == 4 ? host.GetDefaultCustomSvg() : null;
                SvgRenderResult result = host.Render(i, 640, 400, phase: 0.5, parameter: 1.0, seed: i, customSvg: custom);
                Console.WriteLine($"SVG Scene {i}: {result.DrawingAssemblyName} ({result.PngBytes.Length} bytes, {result.ElapsedMs:F2} ms)");

                if (!string.Equals(result.DrawingAssemblyName, "System.Drawing.Skia", StringComparison.Ordinal) ||
                    result.PngBytes.Length < 1000)
                {
                    return 2;
                }
            }

            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 3;
        }
    }
}
