using System.Drawing.Imaging;
using SkiaSharp;

namespace System.Drawing.Internals;

internal sealed class DecodedImageResult
{
    public required SKBitmap PrimaryBitmap { get; init; }

    public SKBitmap[]? Frames { get; init; }

    public int[]? FrameDurationsMs { get; init; }

    public required Guid FrameDimensionGuid { get; init; }

    public required ImageFormat RawFormat { get; init; }

    public short LoopCount { get; init; }

    public float? DpiX { get; init; }

    public float? DpiY { get; init; }
}
