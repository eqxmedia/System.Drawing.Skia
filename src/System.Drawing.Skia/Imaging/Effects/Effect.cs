using SkiaSharp;

namespace System.Drawing.Imaging.Effects;

/// <summary>
/// Base class for GDI+ bitmap effects.
/// </summary>
public abstract class Effect : IDisposable
{
    private bool _disposed;

    private protected Effect()
    {
    }

    internal virtual bool UsesSpatialFilter => false;

    internal virtual SKShaderTileMode EdgeTileMode => SKShaderTileMode.Mirror;

    internal virtual SKImageFilter? CreateImageFilter() => null;

    internal virtual SKImageFilter? CreateImageFilter(SKImageFilter? input) => CreateImageFilter();

    internal virtual SKColorFilter? CreateColorFilter() => null;

    internal void ApplyTo(SKBitmap bitmap, Rectangle area)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        SKRectI targetRect = area.IsEmpty
            ? new SKRectI(0, 0, bitmap.Width, bitmap.Height)
            : SKRectI.Intersect(
                new SKRectI(area.Left, area.Top, area.Right, area.Bottom),
                new SKRectI(0, 0, bitmap.Width, bitmap.Height));

        if (targetRect.Width <= 0 || targetRect.Height <= 0)
        {
            return;
        }

        if (UsesSpatialFilter)
        {
            ApplySpatialFilterTo(bitmap, targetRect);
            return;
        }

        using SKColorFilter? colorFilter = CreateColorFilter();
        if (colorFilter is null)
        {
            return;
        }

        using SKBitmap sourceRegion = ExtractRegion(bitmap, targetRect);
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint
        {
            BlendMode = SKBlendMode.Src,
            ColorFilter = colorFilter,
        };

        canvas.Save();
        canvas.ClipRect(new SKRect(targetRect.Left, targetRect.Top, targetRect.Right, targetRect.Bottom));
        canvas.DrawBitmap(sourceRegion, targetRect.Left, targetRect.Top, paint);
        canvas.Restore();
    }

    private void ApplySpatialFilterTo(SKBitmap bitmap, SKRectI targetRect)
    {
        using SKBitmap sourceRegion = ExtractRegion(bitmap, targetRect);
        using var sourceImage = SKImage.FromBitmap(sourceRegion);
        SKShaderTileMode tileMode = EdgeTileMode;
        using var shader = SKShader.CreateImage(
            sourceImage,
            tileMode,
            tileMode,
            SKMatrix.CreateTranslation(targetRect.Left, targetRect.Top));
        using var inputFilter = SKImageFilter.CreateShader(shader);
        using SKImageFilter? imageFilter = CreateImageFilter(inputFilter);
        using SKColorFilter? colorFilter = CreateColorFilter();
        if (imageFilter is null && colorFilter is null)
        {
            return;
        }

        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint
        {
            BlendMode = SKBlendMode.Src,
            ImageFilter = imageFilter,
            ColorFilter = colorFilter,
        };

        canvas.Save();
        canvas.ClipRect(new SKRect(targetRect.Left, targetRect.Top, targetRect.Right, targetRect.Bottom));
        canvas.DrawPaint(paint);
        canvas.Restore();
    }

    private static SKBitmap ExtractRegion(SKBitmap bitmap, SKRectI targetRect)
    {
        var region = new SKBitmap(targetRect.Width, targetRect.Height, bitmap.ColorType, bitmap.AlphaType);
        using var copyCanvas = new SKCanvas(region);
        using var copyPaint = new SKPaint { BlendMode = SKBlendMode.Src };
        copyCanvas.DrawBitmap(
            bitmap,
            new SKRect(targetRect.Left, targetRect.Top, targetRect.Right, targetRect.Bottom),
            new SKRect(0, 0, targetRect.Width, targetRect.Height),
            copyPaint);
        return region;
    }

    /// <summary>Releases all resources used by this <see cref="Effect"/>.</summary>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Releases the unmanaged resources used by the <see cref="Effect"/> and optionally releases the managed resources.</summary>
    protected virtual void Dispose(bool disposing)
    {
        _disposed = true;
    }

    /// <summary>Allows an object to try to free resources before it is reclaimed by garbage collection.</summary>
    ~Effect() => Dispose(false);
}
