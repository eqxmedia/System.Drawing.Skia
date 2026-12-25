namespace SvgRedirectSample.Avalonia;

internal sealed record SvgRenderResult(byte[] PngBytes, string DrawingAssemblyName, double ElapsedMs);
