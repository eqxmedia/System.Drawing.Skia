using SkiaSharp;

namespace System.Drawing.Internals;

internal readonly struct GammaBlitRequest
{
    public required SKBitmap Source { get; init; }
    public required SKBitmap Target { get; init; }
    public required SKRect SrcRect { get; init; }
    public required SKRect DevDstRect { get; init; }
    public required SKRectI ClipBounds { get; init; }
    public required SKBitmap? ClipAlphaMask { get; init; }
    public required byte OpacityByte { get; init; }
    public required bool NearestNeighbor { get; init; }
}
