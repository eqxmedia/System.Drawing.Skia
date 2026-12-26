using System.Drawing.Text;
using SkiaSharp;

namespace System.Drawing.Internals;

/// <summary>
/// Pre-fetched managed state passed from <see cref="Graphics"/> and <see cref="TextLayoutEngine"/> into
/// <see cref="ClearTypeTextBlender"/> to avoid redundant native getter P/Invokes per text run.
/// </summary>
internal readonly struct TextDrawFastContext
{
    public TextRenderingHint TextRenderingHint { get; init; }
    public float DpiY { get; init; }
    public string? OriginalString { get; init; }
    public SKSurface? Surface { get; init; }
    public SKBitmap? TargetBitmap { get; init; }
    public bool HasTargetBitmapInfo { get; init; }
    public int TargetWidth { get; init; }
    public int TargetHeight { get; init; }
    public int TargetRowBytes { get; init; }
    public SKColorType TargetColorType { get; init; }
    public bool IsKnownUnclipped { get; init; }
    public bool IsKnownSolidSrcOver { get; init; }
    public SKColor KnownSolidColor { get; init; }
    public bool PaintHasNoEffects { get; init; }
    public bool EffectWrappersAreUnshared { get; init; }
    public int TextContrast { get; init; }
    public bool HasCanvasMatrix { get; init; }
    public SKMatrix CanvasMatrix { get; init; }
    public bool HasResolvedEdging { get; init; }
    public SKFontEdging ResolvedEdging { get; init; }
}
