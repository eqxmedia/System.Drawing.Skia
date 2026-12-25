namespace System.Drawing.Skia.ParityGate;

internal sealed class SuiteBaseline
{
    public double AvgParityPercent { get; set; }

    public double MedianSpeedRatio { get; set; }

    public Dictionary<string, SceneBaseline> Scenes { get; set; } = new(StringComparer.Ordinal);
}
