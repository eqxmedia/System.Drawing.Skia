using System.Globalization;
using System.Text.Json;

namespace System.Drawing.Skia.ParityGate;

internal static class Program
{
    private static readonly JsonSerializerOptions s_jsonOptions = new()
    {
        WriteIndented = true,
    };

    private static int Main(string[] args)
    {
        bool updateBaselines = HasFlag(args, "--update-baselines");
        bool forceUpdate = HasFlag(args, "--force");
        bool skipSpeed = HasFlag(args, "--skip-speed");
        int iterations = ParseIntArg(args, "--iterations", 5);
        string baselinePath = ParseStringArg(args, "--baselines")
            ?? Path.Combine(AppContext.BaseDirectory, "parity-baselines.json");

        ParityBaselineDocument? baselineDoc = File.Exists(baselinePath)
            ? JsonSerializer.Deserialize<ParityBaselineDocument>(File.ReadAllText(baselinePath), s_jsonOptions)
            : null;

        int toleranceRgb = baselineDoc?.ToleranceRgb ?? 12;
        string baseDir = AppContext.BaseDirectory;
        string facadePath = Path.Combine(baseDir, "facade", "System.Drawing.Common.dll");
        if (!File.Exists(facadePath))
        {
            Console.Error.WriteLine($"Facade assembly not found at: {facadePath}");
            return 1;
        }

        var allResults = new List<SceneParityResult>(52);
        allResults.AddRange(DualEngineSuiteRunner.RunDrawingShowcase(toleranceRgb, iterations));
        allResults.AddRange(DualEngineSuiteRunner.RunTypographyStudio(toleranceRgb, iterations));
        allResults.AddRange(DualEngineSuiteRunner.RunWeatherDashboard(toleranceRgb, iterations));
        allResults.AddRange(RedirectSuiteRunner.RunScottPlot(baseDir, facadePath, toleranceRgb, iterations));
        allResults.AddRange(RedirectSuiteRunner.RunSvg(baseDir, facadePath, toleranceRgb, iterations));
        allResults.AddRange(RedirectSuiteRunner.RunHtmlRenderer(baseDir, facadePath, toleranceRgb, iterations));
        allResults.AddRange(RedirectSuiteRunner.RunQrCoder(baseDir, facadePath, toleranceRgb, iterations));

        if (updateBaselines)
        {
            if (baselineDoc is not null && !forceUpdate)
            {
                double updateParityMargin = ParseDoubleArg(args, "--parity-margin", baselineDoc.ParityMarginPercent);
                double updateSpeedMargin = ParseDoubleArg(args, "--speed-margin", baselineDoc.SpeedRatioMarginFactor);
                List<string> regressions = EvaluateAgainstBaselines(
                    allResults,
                    baselineDoc,
                    updateParityMargin,
                    baselineDoc.SuiteAvgParityMarginPercent,
                    updateSpeedMargin,
                    skipSpeed,
                    allowMissingBaselines: true);

                if (regressions.Count > 0)
                {
                    ParityGateReportWriter.WriteConsoleSummary(allResults, regressions);
                    Console.Error.WriteLine(
                        "Refusing to update parity baselines because regression(s) were detected. Pass --force to override.");
                    return 1;
                }
            }

            ParityBaselineDocument updated = BuildBaselineDocument(allResults, toleranceRgb);
            string json = JsonSerializer.Serialize(updated, s_jsonOptions);
            File.WriteAllText(baselinePath, json + Environment.NewLine);
            ParityGateReportWriter.WriteConsoleSummary(allResults, []);
            Console.WriteLine($"Updated parity baselines written to: {baselinePath}");
            return 0;
        }

        if (baselineDoc is null)
        {
            Console.Error.WriteLine($"Baseline file not found: {baselinePath}. Run with --update-baselines to generate it.");
            return 1;
        }

        double parityMargin = ParseDoubleArg(args, "--parity-margin", baselineDoc.ParityMarginPercent);
        double suiteAvgMargin = baselineDoc.SuiteAvgParityMarginPercent;
        double speedMarginFactor = ParseDoubleArg(args, "--speed-margin", baselineDoc.SpeedRatioMarginFactor);

        List<string> failures = EvaluateAgainstBaselines(
            allResults, baselineDoc, parityMargin, suiteAvgMargin, speedMarginFactor, skipSpeed, allowMissingBaselines: false);

        ParityGateReportWriter.WriteConsoleSummary(allResults, failures);
        ParityGateReportWriter.TryWriteGitHubStepSummary(allResults, failures);
        return failures.Count == 0 ? 0 : 1;
    }

    private static ParityBaselineDocument BuildBaselineDocument(
        IReadOnlyList<SceneParityResult> results,
        int toleranceRgb)
    {
        var doc = new ParityBaselineDocument
        {
            ToleranceRgb = toleranceRgb,
            ParityMarginPercent = 1.5,
            SuiteAvgParityMarginPercent = 1.0,
            SpeedRatioMarginFactor = 1.6,
        };

        foreach (IGrouping<string, SceneParityResult> suite in results.GroupBy(static r => r.Suite))
        {
            var suiteBaseline = new SuiteBaseline
            {
                AvgParityPercent = Math.Round(suite.Average(static r => r.ParityPercent), 2),
                MedianSpeedRatio = Math.Round(
                    PixelParityCalculator.Median(suite.Select(static r => r.SpeedRatio).ToList()), 2),
            };

            foreach (SceneParityResult r in suite)
            {
                suiteBaseline.Scenes[r.SceneId] = new SceneBaseline
                {
                    ParityPercent = Math.Round(r.ParityPercent, 2),
                    MatchLevel = PixelParityCalculator.FormatMatchLevel(r.MatchLevel),
                    SpeedRatio = Math.Round(r.SpeedRatio, 2),
                };
            }

            doc.Suites[suite.Key] = suiteBaseline;
        }

        return doc;
    }

    private static List<string> EvaluateAgainstBaselines(
        IReadOnlyList<SceneParityResult> results,
        ParityBaselineDocument baselineDoc,
        double parityMargin,
        double suiteAvgMargin,
        double speedMarginFactor,
        bool skipSpeed,
        bool allowMissingBaselines)
    {
        var failures = new List<string>();
        foreach (IGrouping<string, SceneParityResult> suite in results.GroupBy(static r => r.Suite))
        {
            if (!baselineDoc.Suites.TryGetValue(suite.Key, out SuiteBaseline? suiteBaseline))
            {
                if (!allowMissingBaselines)
                {
                    failures.Add($"[{suite.Key}] Missing suite baseline.");
                }

                continue;
            }

            EvaluateSuite(suite, suiteBaseline, parityMargin, suiteAvgMargin, speedMarginFactor, skipSpeed, allowMissingBaselines, failures);
        }

        return failures;
    }

    private static void EvaluateSuite(
        IGrouping<string, SceneParityResult> suite,
        SuiteBaseline suiteBaseline,
        double parityMargin,
        double suiteAvgMargin,
        double speedMarginFactor,
        bool skipSpeed,
        bool allowMissingBaselines,
        List<string> failures)
    {
        double avgParity = suite.Average(static r => r.ParityPercent);
        if (avgParity + suiteAvgMargin < suiteBaseline.AvgParityPercent)
        {
            failures.Add(string.Format(
                CultureInfo.InvariantCulture,
                "[{0}] Suite average parity regressed: {1:F2}% < baseline {2:F2}% (margin {3:F2}%).",
                suite.Key,
                avgParity,
                suiteBaseline.AvgParityPercent,
                suiteAvgMargin));
        }

        if (!skipSpeed)
        {
            double medRatio = PixelParityCalculator.Median(suite.Select(static r => r.SpeedRatio).ToList());
            double maxAllowedRatio = Math.Max(suiteBaseline.MedianSpeedRatio * speedMarginFactor, suiteBaseline.MedianSpeedRatio + 0.5);
            if (medRatio > maxAllowedRatio)
            {
                failures.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "[{0}] Suite median speed ratio regressed: {1:F2}x > allowed {2:F2}x (baseline {3:F2}x).",
                    suite.Key,
                    medRatio,
                    maxAllowedRatio,
                    suiteBaseline.MedianSpeedRatio));
            }
        }

        foreach (SceneParityResult r in suite)
        {
            EvaluateScene(r, suiteBaseline, parityMargin, allowMissingBaselines, failures);
        }
    }

    private static void EvaluateScene(
        SceneParityResult result,
        SuiteBaseline suiteBaseline,
        double parityMargin,
        bool allowMissingBaselines,
        List<string> failures)
    {
        if (!suiteBaseline.Scenes.TryGetValue(result.SceneId, out SceneBaseline? sceneBaseline))
        {
            if (!allowMissingBaselines)
            {
                failures.Add($"[{result.Suite}/{result.SceneId}] Missing scene baseline.");
            }

            return;
        }

        if (result.ParityPercent + parityMargin < sceneBaseline.ParityPercent)
        {
            failures.Add(string.Format(
                CultureInfo.InvariantCulture,
                "[{0}/{1}] Parity regressed: {2:F2}% < baseline {3:F2}% (margin {4:F2}%).",
                result.Suite,
                result.SceneId,
                result.ParityPercent,
                sceneBaseline.ParityPercent,
                parityMargin));
        }

        MatchLevel expectedLevel = PixelParityCalculator.ParseMatchLevel(sceneBaseline.MatchLevel);
        if (result.MatchLevel < expectedLevel)
        {
            failures.Add(string.Format(
                CultureInfo.InvariantCulture,
                "[{0}/{1}] Match level regressed: {2} < baseline {3} ({4:F2}%).",
                result.Suite,
                result.SceneId,
                PixelParityCalculator.FormatMatchLevel(result.MatchLevel),
                sceneBaseline.MatchLevel,
                result.ParityPercent));
        }
    }

    private static bool HasFlag(string[] args, string flag)
    {
        return Array.Exists(args, a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));
    }

    private static string? ParseStringArg(string[] args, string name)
    {
        int idx = Array.FindIndex(args, a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
        return idx >= 0 && idx + 1 < args.Length ? args[idx + 1] : null;
    }

    private static int ParseIntArg(string[] args, string name, int defaultValue)
    {
        string? raw = ParseStringArg(args, name);
        return raw is not null && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v)
            ? v
            : defaultValue;
    }

    private static double ParseDoubleArg(string[] args, string name, double defaultValue)
    {
        string? raw = ParseStringArg(args, name);
        return raw is not null && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
            ? v
            : defaultValue;
    }
}
