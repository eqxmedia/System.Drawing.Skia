using System.Drawing.Drawing2D;
using SkiaSharp;

namespace System.Drawing.Internals;

internal readonly record struct FillPaintContext(
    bool IsAntialias,
    bool CompensateHalfPixel,
    SKSamplingOptions Sampling,
    CompositingMode CompositingMode,
    bool GammaCompositingEnabled,
    bool AllowGammaCompositing);
