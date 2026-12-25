namespace ScottPlotRedirectSample.WinForms;

internal sealed record ChartRenderResult(byte[] PngBytes, string DrawingAssemblyName, double ElapsedMs);
