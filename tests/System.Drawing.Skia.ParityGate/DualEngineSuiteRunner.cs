using System.Diagnostics;
using DrawingShowcase.Abstractions;
using DrawingShowcase.Engine.Common;
using DrawingShowcase.Engine.Skia;
using TypographyStudio.Core;
using TypographyStudio.Engine.Common;
using TypographyStudio.Engine.Skia;
using WeatherDashboard.Core;
using WeatherDashboard.Engine.Common;
using WeatherDashboard.Engine.Skia;

namespace System.Drawing.Skia.ParityGate;

internal static class DualEngineSuiteRunner
{
    public static List<SceneParityResult> RunDrawingShowcase(int toleranceRgb, int iterations)
    {
        var gdiEngine = new CommonDrawingEngine();
        var skiaEngine = new SkiaDrawingEngine();
        var parameters = new SceneParameters();
        var results = new List<SceneParityResult>(gdiEngine.Scenes.Count);

        foreach (SceneDescriptor scene in gdiEngine.Scenes)
        {
            // Warmup both engines once before timing
            _ = gdiEngine.Render(scene.Id, 620, 440, parameters);
            _ = skiaEngine.Render(scene.Id, 620, 440, parameters);

            (byte[] gdiPixels, byte[] skiaPixels, double gdiMs, double skiaMs) = MeasurePair(
                iterations,
                () => gdiEngine.Render(scene.Id, 620, 440, parameters).BgraPixels,
                () => skiaEngine.Render(scene.Id, 620, 440, parameters).BgraPixels);

            (double parity, double meanDelta, MatchLevel level) = PixelParityCalculator.CompareBgra(
                gdiPixels, skiaPixels, toleranceRgb);

            results.Add(new SceneParityResult(
                "DrawingShowcase", scene.Id, parity, meanDelta, level, gdiMs, skiaMs));
        }

        return results;
    }

    public static List<SceneParityResult> RunTypographyStudio(int toleranceRgb, int iterations)
    {
        var gdiEngine = new CommonTypographyEngine();
        var skiaEngine = new SkiaTypographyEngine();
        var parameters = new TypographyParameters();
        var results = new List<SceneParityResult>(gdiEngine.Scenes.Count);

        foreach (TypographySceneDescriptor scene in gdiEngine.Scenes)
        {
            _ = gdiEngine.RenderScene(scene.Id, 680, 520, parameters);
            _ = skiaEngine.RenderScene(scene.Id, 680, 520, parameters);

            (byte[] gdiPixels, byte[] skiaPixels, double gdiMs, double skiaMs) = MeasurePair(
                iterations,
                () => gdiEngine.RenderScene(scene.Id, 680, 520, parameters).BgraPixels,
                () => skiaEngine.RenderScene(scene.Id, 680, 520, parameters).BgraPixels);

            (double parity, double meanDelta, MatchLevel level) = PixelParityCalculator.CompareBgra(
                gdiPixels, skiaPixels, toleranceRgb);

            results.Add(new SceneParityResult(
                "TypographyStudio", scene.Id, parity, meanDelta, level, gdiMs, skiaMs));
        }

        return results;
    }

    public static List<SceneParityResult> RunWeatherDashboard(int toleranceRgb, int iterations)
    {
        var gdiEngine = new CommonWeatherDashboardEngine();
        var skiaEngine = new SkiaWeatherDashboardEngine();
        var state = new DashboardInteractionState();
        string[] cityIds = ["amsterdam", "newyork", "tokyo", "reykjavik"];
        var results = new List<SceneParityResult>(cityIds.Length);

        for (int i = 0; i < cityIds.Length; i++)
        {
            WeatherLocation city = FallbackWeatherFactory.PresetCities[i];
            WeatherSnapshot snapshot = FallbackWeatherFactory.CreateLoadingOrOfflineSnapshot(city, "ParityGate");

            _ = gdiEngine.Render(snapshot, state, 1280, 800);
            _ = skiaEngine.Render(snapshot, state, 1280, 800);

            (byte[] gdiPixels, byte[] skiaPixels, double gdiMs, double skiaMs) = MeasurePair(
                iterations,
                () => gdiEngine.Render(snapshot, state, 1280, 800).BgraPixels,
                () => skiaEngine.Render(snapshot, state, 1280, 800).BgraPixels);

            (double parity, double meanDelta, MatchLevel level) = PixelParityCalculator.CompareBgra(
                gdiPixels, skiaPixels, toleranceRgb);

            results.Add(new SceneParityResult(
                "WeatherDashboard", cityIds[i], parity, meanDelta, level, gdiMs, skiaMs));
        }

        return results;
    }

    private static (byte[] GdiPixels, byte[] SkiaPixels, double GdiMs, double SkiaMs) MeasurePair(
        int iterations,
        Func<byte[]> renderGdi,
        Func<byte[]> renderSkia)
    {
        int count = Math.Max(1, iterations);
        var gdiTimes = new List<double>(count);
        var skiaTimes = new List<double>(count);
        byte[] gdiPixels = [];
        byte[] skiaPixels = [];
        var sw = new Stopwatch();

        for (int i = 0; i < count; i++)
        {
            sw.Restart();
            gdiPixels = renderGdi();
            sw.Stop();
            gdiTimes.Add(sw.Elapsed.TotalMilliseconds);

            sw.Restart();
            skiaPixels = renderSkia();
            sw.Stop();
            skiaTimes.Add(sw.Elapsed.TotalMilliseconds);
        }

        return (gdiPixels, skiaPixels, PixelParityCalculator.Median(gdiTimes), PixelParityCalculator.Median(skiaTimes));
    }
}
