namespace TypographyStudio.Core;

public sealed record RenderedTypographyFrame(
    byte[] BgraPixels,
    int Width,
    int Height,
    double ElapsedMs,
    string EngineName,
    string? Metadata);
