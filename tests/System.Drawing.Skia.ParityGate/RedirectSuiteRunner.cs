using System.Reflection;
using RedirectSample.Common;

namespace System.Drawing.Skia.ParityGate;

internal static class RedirectSuiteRunner
{
    public static List<SceneParityResult> RunScottPlot(string baseDir, string facadePath, int toleranceRgb, int iterations)
    {
        string[] chartNames =
        [
            "harmonic-signal",
            "quarterly-bar-chart",
            "telemetry-scatter",
            "multi-axis-radar",
            "platform-donut-pie",
            "interference-heatmap",
            "financial-candlesticks",
            "radial-kpi-gauges",
        ];

        string pluginPath = Path.Combine(baseDir, "plugins", "ScottPlotChartPlugin", "ScottPlotChartPlugin.dll");
        (MethodInfo nativeMethod, MethodInfo skiaMethod) = LoadPluginPair(
            pluginPath, facadePath, "ScottPlotChartPlugin.ChartGenerator", "RenderChartPng");

        var results = new List<SceneParityResult>(chartNames.Length);
        for (int i = 0; i < chartNames.Length; i++)
        {
            double param = i == 4 ? 0.5 : 1.2;
            Func<object?[]> makeArgs = () => [i, 680, 440, 0.5, param, 42, null, 0.0];
            results.Add(RunPluginScene(
                "ScottPlotRedirectSample", chartNames[i], nativeMethod, skiaMethod, makeArgs, 6, 7, toleranceRgb, iterations));
        }

        return results;
    }

    public static List<SceneParityResult> RunSvg(string baseDir, string facadePath, int toleranceRgb, int iterations)
    {
        string[] sceneNames =
        [
            "isometric-cloud-topology",
            "precision-telemetry-gauge",
            "parametric-vector-mandala",
            "architectural-cad-schematic",
        ];

        string pluginPath = Path.Combine(baseDir, "plugins", "SvgPlugin", "SvgPlugin.dll");
        (MethodInfo nativeMethod, MethodInfo skiaMethod) = LoadPluginPair(
            pluginPath, facadePath, "SvgPlugin.SvgSceneRenderer", "RenderScenePng");

        var results = new List<SceneParityResult>(sceneNames.Length + 19);
        for (int i = 0; i < sceneNames.Length; i++)
        {
            Func<object?[]> makeArgs = () => [i, 680, 425, 0.5, 1.0, 42, null, null, 0.0];
            results.Add(RunPluginScene(
                "SvgRedirectSample", sceneNames[i], nativeMethod, skiaMethod, makeArgs, 7, 8, toleranceRgb, iterations));
        }

        string svgCorpusDir = Path.Combine(baseDir, "plugins", "SvgPlugin", "svg");
        if (Directory.Exists(svgCorpusDir))
        {
            string[] svgFiles = [.. Directory.GetFiles(svgCorpusDir, "*.svg").OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)];
            for (int i = 0; i < svgFiles.Length; i++)
            {
                string svgPath = svgFiles[i];
                string markup = File.ReadAllText(svgPath);
                string sceneId = $"svg-{Path.GetFileNameWithoutExtension(svgPath)}";
                Func<object?[]> makeCustomArgs = () => [4, 680, 425, 0.0, 1.0, 0, markup, null, 0.0];
                results.Add(RunPluginScene(
                    "SvgRedirectSample", sceneId, nativeMethod, skiaMethod, makeCustomArgs, 7, 8, toleranceRgb, iterations));
            }
        }

        return results;
    }

    public static List<SceneParityResult> RunHtmlRenderer(string baseDir, string facadePath, int toleranceRgb, int iterations)
    {
        string[] docNames =
        [
            "executive-invoice-ledger",
            "developer-release-notes",
            "editorial-article-quote",
        ];

        string pluginPath = Path.Combine(baseDir, "plugins", "HtmlRendererPlugin", "HtmlRendererPlugin.dll");
        (MethodInfo nativeMethod, MethodInfo skiaMethod) = LoadPluginPair(
            pluginPath, facadePath, "HtmlRendererPlugin.HtmlDocumentRenderer", "RenderHtmlPng", isolateLegacyNetFramework: true);

        var results = new List<SceneParityResult>(docNames.Length);
        for (int i = 0; i < docNames.Length; i++)
        {
            Func<object?[]> makeArgs = () => [i, 680, 460, 1.0, 0, null, null, 0.0];
            results.Add(RunPluginScene(
                "HtmlRendererRedirectSample", docNames[i], nativeMethod, skiaMethod, makeArgs, 6, 7, toleranceRgb, iterations));
        }

        return results;
    }

    public static List<SceneParityResult> RunQrCoder(string baseDir, string facadePath, int toleranceRgb, int iterations)
    {
        string[] styleNames =
        [
            "classic-high-contrast-qr",
            "branded-qr-vector-badge",
            "artqrcode-dotted-matrix",
            "artqrcode-rounded-finders",
        ];

        string pluginPath = Path.Combine(baseDir, "plugins", "QrCoderPlugin", "QrCoderPlugin.dll");
        (MethodInfo nativeMethod, MethodInfo skiaMethod) = LoadPluginPair(
            pluginPath, facadePath, "QrCoderPlugin.QrCodeRenderer", "RenderQrPng");

        var results = new List<SceneParityResult>(styleNames.Length);
        for (int i = 0; i < styleNames.Length; i++)
        {
            Func<object?[]> makeArgs = () => [i, "https://github.com/eqxmedia/System.Drawing.Skia", 2, 16, 0, null, 0.0];
            results.Add(RunPluginScene(
                "QrCoderRedirectSample", styleNames[i], nativeMethod, skiaMethod, makeArgs, 5, 6, toleranceRgb, iterations));
        }

        return results;
    }

    private static (MethodInfo NativeMethod, MethodInfo SkiaMethod) LoadPluginPair(
        string pluginPath,
        string facadePath,
        string typeName,
        string methodName,
        bool isolateLegacyNetFramework = false)
    {
        if (!File.Exists(pluginPath))
        {
            throw new FileNotFoundException($"Redirect plugin not found: {pluginPath}", pluginPath);
        }

        var nativeContext = new NativePluginLoadContext(pluginPath);
        Assembly nativeAssembly = nativeContext.LoadFromAssemblyPath(pluginPath);
        MethodInfo nativeMethod = ResolveMethod(nativeAssembly, typeName, methodName);

        var skiaContext = new SkiaDrawingLoadContext(pluginPath, facadePath, isolateLegacyNetFramework);
        Assembly skiaAssembly = skiaContext.LoadFromAssemblyPath(pluginPath);
        MethodInfo skiaMethod = ResolveMethod(skiaAssembly, typeName, methodName);

        return (nativeMethod, skiaMethod);
    }

    private static MethodInfo ResolveMethod(Assembly assembly, string typeName, string methodName)
    {
        Type type = assembly.GetType(typeName, throwOnError: true)!;
        return type.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static)
            ?? throw new MissingMethodException(typeName, methodName);
    }

    private static SceneParityResult RunPluginScene(
        string suiteName,
        string sceneId,
        MethodInfo nativeMethod,
        MethodInfo skiaMethod,
        Func<object?[]> makeArgs,
        int assemblyArgIndex,
        int elapsedArgIndex,
        int toleranceRgb,
        int iterations)
    {
        // Warmup
        _ = InvokePlugin(nativeMethod, makeArgs(), assemblyArgIndex, elapsedArgIndex, "System.Drawing.Common");
        _ = InvokePlugin(skiaMethod, makeArgs(), assemblyArgIndex, elapsedArgIndex, "System.Drawing.Skia");

        int count = Math.Max(1, iterations);
        var gdiTimes = new List<double>(count);
        var skiaTimes = new List<double>(count);
        byte[] gdiPng = [];
        byte[] skiaPng = [];

        for (int i = 0; i < count; i++)
        {
            (gdiPng, double gdiMs) = InvokePlugin(nativeMethod, makeArgs(), assemblyArgIndex, elapsedArgIndex, "System.Drawing.Common");
            gdiTimes.Add(gdiMs);

            (skiaPng, double skiaMs) = InvokePlugin(skiaMethod, makeArgs(), assemblyArgIndex, elapsedArgIndex, "System.Drawing.Skia");
            skiaTimes.Add(skiaMs);
        }

        (double parity, double meanDelta, MatchLevel level) = PixelParityCalculator.ComparePng(gdiPng, skiaPng, toleranceRgb);
        return new SceneParityResult(
            suiteName,
            sceneId,
            parity,
            meanDelta,
            level,
            PixelParityCalculator.Median(gdiTimes),
            PixelParityCalculator.Median(skiaTimes));
    }

    private static (byte[] PngBytes, double ElapsedMs) InvokePlugin(
        MethodInfo method,
        object?[] args,
        int assemblyArgIndex,
        int elapsedArgIndex,
        string expectedAssembly)
    {
        var png = (byte[])method.Invoke(null, args)!;
        string actualAssembly = args[assemblyArgIndex] as string ?? string.Empty;
        if (!string.Equals(actualAssembly, expectedAssembly, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Expected drawing backend '{expectedAssembly}' but plugin loaded '{actualAssembly}'.");
        }

        double elapsedMs = args[elapsedArgIndex] is double ms ? ms : 0.0;
        return (png, elapsedMs);
    }
}
