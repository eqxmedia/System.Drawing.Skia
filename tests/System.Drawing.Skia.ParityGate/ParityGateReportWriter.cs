using System.Globalization;
using System.Text;

namespace System.Drawing.Skia.ParityGate;

internal static class ParityGateReportWriter
{
    public static void WriteConsoleSummary(
        IReadOnlyList<SceneParityResult> results,
        IReadOnlyList<string> failures)
    {
        foreach (IGrouping<string, SceneParityResult> suite in results.GroupBy(static r => r.Suite))
        {
            double avgParity = suite.Average(static r => r.ParityPercent);
            double medianRatio = PixelParityCalculator.Median(suite.Select(static r => r.SpeedRatio).ToList());
            Console.WriteLine(string.Format(
                CultureInfo.InvariantCulture,
                "=== {0} ({1} views) | Avg Parity: {2:F2}% | Median Skia/GDI+: {3:F2}x ===",
                suite.Key,
                suite.Count(),
                avgParity,
                medianRatio));

            foreach (SceneParityResult r in suite)
            {
                Console.WriteLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "  {0,-30} {1,6:F2}%  {2,-16}  GDI+={3,6:F2}ms  Skia={4,6:F2}ms  Ratio={5:F2}x",
                    r.SceneId,
                    r.ParityPercent,
                    PixelParityCalculator.FormatMatchLevel(r.MatchLevel),
                    r.GdiMs,
                    r.SkiaMs,
                    r.SpeedRatio));
            }

            Console.WriteLine();
        }

        if (failures.Count == 0)
        {
            Console.WriteLine($"PARITY GATE PASSED ({results.Count} views verified, 0 regressions).");
        }
        else
        {
            Console.WriteLine($"PARITY GATE FAILED ({failures.Count} regression(s) detected):");
            foreach (string failure in failures)
            {
                Console.WriteLine($"  - {failure}");
            }
        }
    }

    public static void TryWriteGitHubStepSummary(
        IReadOnlyList<SceneParityResult> results,
        IReadOnlyList<string> failures)
    {
        string? summaryPath = Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY");
        if (string.IsNullOrWhiteSpace(summaryPath))
        {
            return;
        }

        var sb = new StringBuilder();
        sb.AppendLine("## System.Drawing.Skia Parity & Speed Regression Gate");
        sb.AppendLine();
        sb.AppendLine(failures.Count == 0
            ? $"**Status:** PASSED ({results.Count} views across 7 suites, 0 regressions)"
            : $"**Status:** FAILED ({failures.Count} regression(s) across {results.Count} views)");
        sb.AppendLine();
        sb.AppendLine("| Suite | Views | Avg Parity (+-12 RGB) | Lowest Match Level | Median GDI+ (ms) | Median Skia (ms) | Median Ratio |");
        sb.AppendLine("| --- | ---: | ---: | --- | ---: | ---: | ---: |");

        foreach (IGrouping<string, SceneParityResult> suite in results.GroupBy(static r => r.Suite))
        {
            double avgParity = suite.Average(static r => r.ParityPercent);
            MatchLevel minLevel = suite.Min(static r => r.MatchLevel);
            double medGdi = PixelParityCalculator.Median(suite.Select(static r => r.GdiMs).ToList());
            double medSkia = PixelParityCalculator.Median(suite.Select(static r => r.SkiaMs).ToList());
            double medRatio = PixelParityCalculator.Median(suite.Select(static r => r.SpeedRatio).ToList());

            sb.AppendLine(string.Format(
                CultureInfo.InvariantCulture,
                "| **{0}** | {1} | {2:F2}% | {3} | {4:F2} | {5:F2} | {6:F2}x |",
                suite.Key,
                suite.Count(),
                avgParity,
                PixelParityCalculator.FormatMatchLevel(minLevel),
                medGdi,
                medSkia,
                medRatio));
        }

        if (failures.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("### Regressions");
            foreach (string failure in failures)
            {
                sb.AppendLine($"- {failure}");
            }
        }

        sb.AppendLine();
        File.AppendAllText(summaryPath, sb.ToString());
    }
}
