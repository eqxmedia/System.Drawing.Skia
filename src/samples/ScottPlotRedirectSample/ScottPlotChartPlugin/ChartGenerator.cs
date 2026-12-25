using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using ScottPlot;

namespace ScottPlotChartPlugin;

/// <summary>
/// Third-party chart rendering facade compiled strictly against ScottPlot 4.1.x
/// and Microsoft's <c>System.Drawing.Common</c> (zero reference to <c>System.Drawing.Skia</c>).
/// </summary>
public static class ChartGenerator
{
    public const int ChartCount = 8;

    public static byte[] RenderChartPng(
        int chartIndex,
        int width,
        int height,
        double phase,
        double parameter,
        int seed,
        out string drawingAssemblyName,
        out double elapsedMs)
    {
        drawingAssemblyName = typeof(Bitmap).Assembly.GetName().Name ?? "Unknown";

        var sw = Stopwatch.StartNew();
        var plt = new Plot(width, height);
        ConfigurePlot(plt, chartIndex, phase, parameter, seed);

        using Bitmap bmp = plt.GetBitmap();
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        sw.Stop();

        elapsedMs = sw.Elapsed.TotalMilliseconds;
        return ms.ToArray();
    }

    private static void ConfigurePlot(Plot plt, int chartIndex, double phase, double parameter, int seed)
    {
        plt.Style(Style.Seaborn);

        switch (chartIndex)
        {
            case 1:
                ConfigureBarChart(plt, phase, parameter, seed);
                break;
            case 2:
                ConfigureScatterChart(plt, phase, parameter, seed);
                break;
            case 3:
                ConfigureCandlestickChart(plt, phase, parameter, seed);
                break;
            case 4:
                ConfigureDonutChart(plt, phase, parameter, seed);
                break;
            case 5:
                ConfigureRadarChart(plt, phase, parameter, seed);
                break;
            case 6:
                ConfigureHeatmapChart(plt, phase, parameter);
                break;
            case 7:
                ConfigureRadialGaugeChart(plt, phase, parameter, seed);
                break;
            default:
                ConfigureSignalChart(plt, phase, parameter);
                break;
        }
    }

    private static void ConfigureSignalChart(Plot plt, double phase, double frequency)
    {
        double freq = Math.Clamp(frequency, 0.5, 4.0);
        const int PointCount = 200;
        double[] xs = new double[PointCount];
        double[] sin = new double[PointCount];
        double[] cos = new double[PointCount];

        for (int i = 0; i < PointCount; i++)
        {
            double x = i * 0.05;
            xs[i] = x;
            sin[i] = Math.Sin((x * freq) + phase);
            cos[i] = Math.Cos((x * freq) + (phase * 0.85)) * 0.85;
        }

        plt.AddScatterLines(xs, sin, Color.FromArgb(37, 99, 235), lineWidth: 2.5f, label: $"Sine ({freq:F1}x)");
        plt.AddScatterLines(xs, cos, Color.FromArgb(220, 38, 38), lineWidth: 2.5f, label: $"Cosine ({freq:F1}x)");
        plt.SetAxisLimits(xMin: 0, xMax: 10, yMin: -1.25, yMax: 1.25);
        plt.Title("ScottPlot 4 - Live Harmonic Signal Comparison");
        plt.XLabel("Time (seconds)");
        plt.YLabel("Amplitude");
        plt.Legend(location: Alignment.UpperRight);
    }

    private static void ConfigureBarChart(Plot plt, double phase, double scale, int seed)
    {
        double mult = Math.Clamp(scale, 0.5, 1.8);
        var rng = new Random(seed);
        double[] baseValues = [26.4, 38.2, 44.7, 51.9, 63.5, 72.1];
        double[] values = new double[baseValues.Length];
        double[] positions = [0, 1, 2, 3, 4, 5];
        string[] labels = ["Q1", "Q2", "Q3", "Q4", "Q5", "Q6"];

        for (int i = 0; i < baseValues.Length; i++)
        {
            double jitter = seed == 42 ? 0.0 : (rng.NextDouble() - 0.5) * 18.0;
            double wave = Math.Sin(phase + (i * 0.9)) * 4.5;
            values[i] = Math.Round(Math.Clamp((baseValues[i] + jitter + wave) * mult, 5.0, 145.0), 1);
        }

        var bar = plt.AddBar(values, positions);
        bar.FillColor = Color.FromArgb(16, 152, 124);
        bar.BorderColor = Color.FromArgb(15, 23, 42);
        bar.ShowValuesAboveBars = true;

        plt.XTicks(positions, labels);
        plt.SetAxisLimits(yMin: 0, yMax: 160);
        plt.Title("ScottPlot 4 - Dynamic Quarterly Throughput");
        plt.XLabel("Quarter");
        plt.YLabel("Requests / sec (k)");
    }

    private static void ConfigureScatterChart(Plot plt, double phase, double noiseScale, int seed)
    {
        double noise = Math.Clamp(noiseScale, 0.2, 3.0);
        var rng = new Random(seed);
        const int Count = 45;
        double[] xs = new double[Count];
        double[] ysA = new double[Count];
        double[] ysB = new double[Count];

        for (int i = 0; i < Count; i++)
        {
            double x = i * 0.25;
            xs[i] = x;
            double driftA = Math.Sin(phase + (i * 0.25)) * 1.4 * noise;
            double driftB = Math.Cos(phase + (i * 0.20)) * 1.2 * noise;
            ysA[i] = 10.0 + (x * 1.8) + ((rng.NextDouble() - 0.5) * 3.5 * noise) + driftA;
            ysB[i] = 14.0 + (x * 1.1) + ((rng.NextDouble() - 0.5) * 3.0 * noise) + driftB;
        }

        plt.AddScatter(xs, ysA, Color.FromArgb(124, 58, 237), lineWidth: 1.5f, markerSize: 6f, label: "Series A");
        plt.AddScatter(xs, ysB, Color.FromArgb(234, 88, 12), lineWidth: 1.5f, markerSize: 6f, label: "Series B");
        plt.SetAxisLimits(xMin: 0, xMax: 11.5, yMin: 0, yMax: 42);
        plt.Title($"ScottPlot 4 - Live Telemetry Scatter (Noise {noise:F1}x)");
        plt.XLabel("Load Factor");
        plt.YLabel("Latency (ms)");
        plt.Legend(location: Alignment.UpperLeft);
    }

    private static void ConfigureCandlestickChart(Plot plt, double phase, double volatility, int seed)
    {
        double vol = Math.Clamp(volatility, 0.4, 3.0);
        var rng = new Random(seed);
        const int Count = 28;
        OHLC[] ohlcs = new OHLC[Count];
        double[] maX = new double[Count];
        double[] maY = new double[Count];
        DateTime start = new(2026, 1, 5);
        double price = 140.0;

        for (int i = 0; i < Count; i++)
        {
            double open = price;
            double delta = ((rng.NextDouble() - 0.47) * 7.5 * vol) + (Math.Sin(phase + (i * 0.45)) * 1.8 * vol);
            double close = Math.Max(40.0, open + delta);
            double high = Math.Max(open, close) + (rng.NextDouble() * 4.2 * vol);
            double low = Math.Max(20.0, Math.Min(open, close) - (rng.NextDouble() * 4.2 * vol));
            DateTime dt = start.AddDays(i);
            ohlcs[i] = new OHLC(open, high, low, close, dt, TimeSpan.FromDays(1));
            maX[i] = dt.ToOADate();
            maY[i] = (open + close) * 0.5;
            price = close;
        }

        plt.AddCandlesticks(ohlcs);
        plt.AddScatterLines(maX, maY, Color.FromArgb(37, 99, 235), lineWidth: 2f, label: "Midpoint");
        plt.XAxis.DateTimeFormat(true);
        plt.Title($"ScottPlot 4 - Financial Candlesticks (Volatility {vol:F1}x)");
        plt.YLabel("Price ($)");
        plt.Legend(location: Alignment.UpperLeft);
    }

    private static void ConfigureDonutChart(Plot plt, double phase, double donutFraction, int seed)
    {
        double hole = Math.Clamp(donutFraction, 0.0, 0.75);
        var rng = new Random(seed);
        double[] baseValues = [34, 24, 19, 14, 9];
        double[] values = new double[baseValues.Length];
        for (int i = 0; i < baseValues.Length; i++)
        {
            double jitter = seed == 42 ? 0.0 : (rng.NextDouble() - 0.5) * 10.0;
            double pulse = Math.Sin(phase + (i * 1.1)) * 2.5;
            values[i] = Math.Max(4.0, baseValues[i] + jitter + pulse);
        }

        var pie = plt.AddPie(values);
        pie.SliceLabels = ["Windows", "Linux", "macOS", "Android", "WebAssembly"];
        pie.SliceFillColors =
        [
            Color.FromArgb(37, 99, 235),
            Color.FromArgb(16, 152, 124),
            Color.FromArgb(124, 58, 237),
            Color.FromArgb(234, 88, 12),
            Color.FromArgb(219, 39, 119),
        ];
        pie.DonutSize = hole;
        pie.DonutLabel = hole >= 0.25 ? "Platforms" : string.Empty;
        pie.Explode = true;
        pie.ShowPercentages = true;
        pie.ShowValues = false;
        pie.ShowLabels = false;

        plt.Legend();
        plt.Frameless();
        plt.Title($"ScottPlot 4 - Donut / Pie Chart (Hole {hole:P0})");
    }

    private static void ConfigureRadarChart(Plot plt, double phase, double boost, int seed)
    {
        double mult = Math.Clamp(boost, 0.5, 1.5);
        var rng = new Random(seed);
        double[,] values = new double[2, 6];
        double[] baseA = [88, 92, 84, 95, 79, 90];
        double[] baseB = [72, 68, 90, 74, 86, 70];

        for (int i = 0; i < 6; i++)
        {
            double jitterA = seed == 42 ? 0.0 : (rng.NextDouble() - 0.5) * 14.0;
            double jitterB = seed == 42 ? 0.0 : (rng.NextDouble() - 0.5) * 14.0;
            values[0, i] = Math.Clamp((baseA[i] + jitterA + (Math.Sin(phase + i) * 5.0)) * mult, 15.0, 100.0);
            values[1, i] = Math.Clamp((baseB[i] + jitterB + (Math.Cos(phase + i) * 5.0)) * mult, 15.0, 100.0);
        }

        var radar = plt.AddRadar(values);
        radar.CategoryLabels = ["Vector", "Text", "Imaging", "Speed", "Memory", "Parity"];
        radar.GroupLabels = ["System.Drawing.Skia", "Baseline"];
        radar.FillColors =
        [
            Color.FromArgb(90, 37, 99, 235),
            Color.FromArgb(80, 234, 88, 12),
        ];
        radar.LineColors =
        [
            Color.FromArgb(255, 37, 99, 235),
            Color.FromArgb(255, 234, 88, 12),
        ];

        plt.Legend(location: Alignment.UpperRight);
        plt.Title("ScottPlot 4 - Multi-Axis Radar Chart");
    }

    private static void ConfigureHeatmapChart(Plot plt, double phase, double waveScale)
    {
        double scale = Math.Clamp(waveScale, 0.5, 3.0);
        const int Rows = 48;
        const int Cols = 64;
        double[,] intensities = new double[Rows, Cols];

        for (int y = 0; y < Rows; y++)
        {
            double ny = ((double)y / Rows - 0.5) * 4.0 * scale;
            for (int x = 0; x < Cols; x++)
            {
                double nx = ((double)x / Cols - 0.5) * 4.0 * scale;
                double r = Math.Sqrt((nx * nx) + (ny * ny));
                intensities[y, x] = Math.Sin(r * 2.2 - phase) + (0.4 * Math.Cos((nx - ny) * 1.5 + phase * 0.5));
            }
        }

        var hm = plt.AddHeatmap(intensities, ScottPlot.Drawing.Colormap.Viridis, lockScales: false);
        plt.AddColorbar(hm);
        plt.Title($"ScottPlot 4 - 2D Interference Heatmap ({scale:F1}x)");
        plt.XLabel("X Grid");
        plt.YLabel("Y Grid");
    }

    private static void ConfigureRadialGaugeChart(Plot plt, double phase, double targetScale, int seed)
    {
        double mult = Math.Clamp(targetScale, 0.4, 1.3);
        var rng = new Random(seed);
        double[] baseVals = [92, 78, 64, 85];
        double[] values = new double[baseVals.Length];
        for (int i = 0; i < baseVals.Length; i++)
        {
            double jitter = seed == 42 ? 0.0 : (rng.NextDouble() - 0.5) * 16.0;
            double pulse = Math.Sin(phase + (i * 0.8)) * 6.0;
            values[i] = Math.Round(Math.Clamp((baseVals[i] + jitter + pulse) * mult, 10.0, 100.0), 1);
        }

        var gauges = plt.AddRadialGauge(values);
        gauges.Labels = ["CPU", "GPU", "Memory", "Parity"];
        gauges.Colors =
        [
            Color.FromArgb(37, 99, 235),
            Color.FromArgb(16, 152, 124),
            Color.FromArgb(234, 88, 12),
            Color.FromArgb(124, 58, 237),
        ];
        gauges.SpaceFraction = 0.25;
        gauges.StartingAngle = -90;
        gauges.MaximumAngle = 270;

        plt.Legend(location: Alignment.LowerRight);
        plt.Frameless();
        plt.Title("ScottPlot 4 - Radial KPI Gauges");
    }
}
