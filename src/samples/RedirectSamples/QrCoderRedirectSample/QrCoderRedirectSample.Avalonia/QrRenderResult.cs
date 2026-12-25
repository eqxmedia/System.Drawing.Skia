namespace QrCoderRedirectSample.Avalonia;

internal sealed record QrRenderResult(byte[] PngBytes, string DrawingAssemblyName, double ElapsedMs);
