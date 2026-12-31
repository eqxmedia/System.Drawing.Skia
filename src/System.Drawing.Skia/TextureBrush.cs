using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Internals;
using SkiaSharp;

namespace System.Drawing;

/// <summary>
/// Each property of the <see cref="TextureBrush"/> class is a <see cref="Brush"/> object that uses an image to fill the interior of a shape. This class cannot be inherited.
/// </summary>
public sealed class TextureBrush : Brush
{
    private readonly Image _image;
    private readonly RectangleF _dstRect;
    private readonly ImageAttributes? _imageAttributes;
    private Matrix _transform = new();

    public TextureBrush(Image bitmap)
        : this(bitmap, WrapMode.Tile)
    {
    }

    public TextureBrush(Image image, WrapMode wrapMode)
        : this(image, wrapMode, new RectangleF(0, 0, image?.Width ?? 0, image?.Height ?? 0))
    {
    }

    public TextureBrush(Image image, WrapMode wrapMode, RectangleF dstRect)
    {
        ArgumentNullException.ThrowIfNull(image);
        _image = (Image)image.Clone();
        WrapMode = wrapMode;
        _dstRect = dstRect;
    }

    public TextureBrush(Image image, WrapMode wrapMode, Rectangle dstRect)
        : this(image, wrapMode, (RectangleF)dstRect)
    {
    }

    public TextureBrush(Image image, RectangleF dstRect)
        : this(image, dstRect, null)
    {
    }

    public TextureBrush(Image image, RectangleF dstRect, ImageAttributes? imageAttr)
    {
        ArgumentNullException.ThrowIfNull(image);
        _image = (Image)image.Clone();
        _dstRect = dstRect;
        _imageAttributes = imageAttr?.Clone() as ImageAttributes;
        WrapMode = imageAttr?.WrapMode ?? WrapMode.Tile;
    }

    public TextureBrush(Image image, Rectangle dstRect)
        : this(image, (RectangleF)dstRect, null)
    {
    }

    public TextureBrush(Image image, Rectangle dstRect, ImageAttributes? imageAttr)
        : this(image, (RectangleF)dstRect, imageAttr)
    {
    }

    /// <summary>Gets or sets a copy of the <see cref="Matrix"/> object that defines a local geometric transformation for the image associated with this <see cref="TextureBrush"/> object.</summary>
    public Matrix Transform
    {
        get => _transform.Clone();
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _transform.Dispose();
            _transform = value.Clone();
        }
    }

    /// <summary>Gets or sets a <see cref="Drawing2D.WrapMode"/> enumeration that indicates the wrap mode for this <see cref="TextureBrush"/> object.</summary>
    public WrapMode WrapMode { get; set; }

    /// <summary>Gets the <see cref="Drawing.Image"/> object associated with this <see cref="TextureBrush"/> object.</summary>
    public Image Image => (Image)_image.Clone();

    public void ResetTransform() => _transform.Reset();
    public void MultiplyTransform(Matrix matrix) => _transform.Multiply(matrix);
    public void MultiplyTransform(Matrix matrix, MatrixOrder order) => _transform.Multiply(matrix, order);
    public void TranslateTransform(float dx, float dy) => _transform.Translate(dx, dy);
    public void TranslateTransform(float dx, float dy, MatrixOrder order) => _transform.Translate(dx, dy, order);
    public void ScaleTransform(float sx, float sy) => _transform.Scale(sx, sy);
    public void ScaleTransform(float sx, float sy, MatrixOrder order) => _transform.Scale(sx, sy, order);
    public void RotateTransform(float angle) => _transform.Rotate(angle);
    public void RotateTransform(float angle, MatrixOrder order) => _transform.Rotate(angle, order);

    /// <inheritdoc/>
    public override object Clone()
    {
        var clone = new TextureBrush(_image, _dstRect, _imageAttributes)
        {
            WrapMode = WrapMode,
            Transform = _transform,
        };
        return clone;
    }

    internal override bool HasTranslucentColors
        => WrapMode == WrapMode.Clamp
            || (_imageAttributes is not null && _imageAttributes.CanReduceAlpha(ColorAdjustType.Brush))
            || !_image.IsBitmapGuaranteedOpaque();

    internal override SKPaint CreateSKPaint() => CreateSKPaint(compensateHalfPixel: false);

    internal SKPaint CreateSKPaint(bool compensateHalfPixel)
        => CreateSKPaint(compensateHalfPixel, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None));

    internal SKPaint CreateSKPaint(bool compensateHalfPixel, SKSamplingOptions sampling)
    {
        // The paint takes its own native references; dispose managed wrappers so they never reach the finalizer.
        using SKColorFilter? colorFilter = _imageAttributes?.CreateSKColorFilter(ColorAdjustType.Brush);
        var paint = new SKPaint
        {
            Style = SKPaintStyle.Fill,
            IsAntialias = true,
            ColorFilter = colorFilter,
        };

        if (_image.NativeBitmap is { } bmp)
        {
            (SKShaderTileMode tileX, SKShaderTileMode tileY) = GradientShaderHelper.ToSKShaderTileModes(WrapMode, SKShaderTileMode.Decal);
            var shaderMatrix = _transform.ToSKMatrix();
            if (compensateHalfPixel)
            {
                shaderMatrix = shaderMatrix.PreConcat(SKMatrix.CreateTranslation(-0.5f, -0.5f));
            }

            var cropRect = new SKRectI(
                (int)MathF.Round(_dstRect.Left),
                (int)MathF.Round(_dstRect.Top),
                (int)MathF.Round(_dstRect.Right),
                (int)MathF.Round(_dstRect.Bottom));

            if (cropRect.Left > 0 || cropRect.Top > 0 || cropRect.Right < bmp.Width || cropRect.Bottom < bmp.Height)
            {
                using var subset = new SKBitmap();
                if (bmp.ExtractSubset(subset, cropRect))
                {
                    using var subsetImage = SKImage.FromBitmap(subset);
                    using SKShader subsetShader = subsetImage.ToShader(tileX, tileY, sampling, shaderMatrix);
                    paint.Shader = subsetShader;
                }
            }
            else if (_image.GetCachedSKImage() is { } cachedImg)
            {
                using SKShader imageShader = cachedImg.ToShader(tileX, tileY, sampling, shaderMatrix);
                paint.Shader = imageShader;
            }
        }

        return paint;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _image.Dispose();
            _imageAttributes?.Dispose();
            _transform.Dispose();
        }

        base.Dispose(disposing);
    }
}
