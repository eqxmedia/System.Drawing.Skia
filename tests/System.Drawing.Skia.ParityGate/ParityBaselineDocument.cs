namespace System.Drawing.Skia.ParityGate;

internal sealed class ParityBaselineDocument
{
    public int ToleranceRgb { get; set; } = 12;

    public double ParityMarginPercent { get; set; } = 1.5;

    public double SuiteAvgParityMarginPercent { get; set; } = 1.0;

    public double SpeedRatioMarginFactor { get; set; } = 1.6;

    public Dictionary<string, SuiteBaseline> Suites { get; set; } = new(StringComparer.Ordinal);
}
