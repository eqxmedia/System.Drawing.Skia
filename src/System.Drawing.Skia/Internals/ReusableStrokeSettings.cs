using SkiaSharp;

namespace System.Drawing.Internals;

internal readonly record struct ReusableStrokeSettings(
    SKColor Color,
    float StrokeWidth,
    SKStrokeCap Cap,
    SKStrokeJoin Join,
    float MiterLimit,
    SKPathEffect? PathEffect);
