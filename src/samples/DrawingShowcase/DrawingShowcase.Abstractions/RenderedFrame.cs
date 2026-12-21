namespace DrawingShowcase.Abstractions;

public sealed record RenderedFrame(
    byte[] BgraPixels,
    int Width,
    int Height,
    double ElapsedMs,
    string EngineName,
    string? Metadata = null,
    string? Error = null)
{
    public bool Succeeded => Error is null && BgraPixels.Length == Width * Height * 4;
}
