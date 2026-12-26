using SkiaSharp;

namespace System.Drawing.Internals;

/// <summary>
/// Pixel-identical replacement for <see cref="SKBitmap.Copy()"/> and <see cref="SKBitmap.CopyTo(SKBitmap, SKColorType)"/>.
/// SkiaSharp's implementation assigns <c>ToShader()</c> to a paint without disposing the shader wrapper, so every
/// copy leaks one finalizer-only <see cref="SKShader"/>. This helper performs the same operations
/// (allocate with the source info and target color type, draw the source shader with <see cref="SKBlendMode.Src"/>)
/// directly into the destination and disposes the shader deterministically.
/// </summary>
internal static class SkiaBitmapCopy
{
    public static SKBitmap Copy(SKBitmap source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return Copy(source, source.ColorType)!;
    }

    public static SKBitmap? Copy(SKBitmap source, SKColorType colorType)
    {
        ArgumentNullException.ThrowIfNull(source);
        var destination = new SKBitmap();
        if (!CopyTo(source, destination, colorType))
        {
            destination.Dispose();
            return null;
        }

        return destination;
    }

    public static bool CopyTo(SKBitmap source, SKBitmap destination, SKColorType colorType)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(destination);
        if (colorType == SKColorType.Unknown)
        {
            return false;
        }

        using SKPixmap? pixmap = source.PeekPixels();
        if (pixmap is null)
        {
            return false;
        }

        SKImageInfo info = pixmap.Info.WithColorType(colorType);
        if (!destination.TryAllocPixels(info))
        {
            return false;
        }

        using var canvas = new SKCanvas(destination);
        using SKShader shader = source.ToShader();
        using var paint = new SKPaint { Shader = shader, BlendMode = SKBlendMode.Src };
        canvas.DrawPaint(paint);
        return true;
    }
}
