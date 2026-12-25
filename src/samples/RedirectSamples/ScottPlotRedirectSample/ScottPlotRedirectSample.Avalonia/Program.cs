using System.Reflection;
using Avalonia;
using RedirectSample.Common;

namespace ScottPlotRedirectSample.Avalonia;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        string pluginPath = Path.Combine(AppContext.BaseDirectory, "plugin", "ScottPlotChartPlugin.dll");
        string facadePath = Path.Combine(AppContext.BaseDirectory, "facade", "System.Drawing.Common.dll");
        if (!File.Exists(pluginPath) || !File.Exists(facadePath))
        {
            Console.Error.WriteLine($"Required files not found:\n{pluginPath}\n{facadePath}");
            return 1;
        }

        int verifyIdx = Array.FindIndex(args, static a => string.Equals(a, "--verify", StringComparison.OrdinalIgnoreCase));
        if (verifyIdx >= 0)
        {
            string? logPath = verifyIdx + 1 < args.Length ? args[verifyIdx + 1] : null;
            return RunHeadlessVerification(pluginPath, facadePath, logPath);
        }

        App.PluginPath = pluginPath;
        App.FacadePath = facadePath;

        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace()
            .StartWithClassicDesktopLifetime(args);
    }

    private static int RunHeadlessVerification(string pluginPath, string facadePath, string? logPath)
    {
        var lines = new List<string>();
        try
        {
            var skiaContext = new SkiaDrawingLoadContext(pluginPath, facadePath);
            Assembly skiaPlugin = skiaContext.LoadFromAssemblyPath(pluginPath);
            var skiaHost = new ChartPluginHost(skiaPlugin);

            for (int i = 0; i < 8; i++)
            {
                double param = i == 4 ? 0.5 : 1.2;
                ChartRenderResult skiaResult = skiaHost.Render(i, 640, 440, phase: 0.5, parameter: param, seed: 42);
                string line =
                    $"Chart {i}: Skia={skiaResult.DrawingAssemblyName} ({skiaResult.PngBytes.Length} bytes, {skiaResult.ElapsedMs:F2} ms)";
                lines.Add(line);

                if (!string.Equals(skiaResult.DrawingAssemblyName, "System.Drawing.Skia", StringComparison.Ordinal) ||
                    skiaResult.PngBytes.Length < 1000)
                {
                    if (logPath is not null)
                    {
                        File.WriteAllLines(logPath, lines);
                    }

                    return 2;
                }
            }

            if (logPath is not null)
            {
                File.WriteAllLines(logPath, lines);
            }

            return 0;
        }
        catch (Exception ex)
        {
            lines.Add(ex.ToString());
            if (logPath is not null)
            {
                File.WriteAllLines(logPath, lines);
            }

            return 3;
        }
    }
}
