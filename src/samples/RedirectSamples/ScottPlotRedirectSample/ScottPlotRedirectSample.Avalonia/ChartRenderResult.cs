namespace ScottPlotRedirectSample.Avalonia;

internal sealed record ChartRenderResult(byte[] PngBytes, string DrawingAssemblyName, double ElapsedMs);
