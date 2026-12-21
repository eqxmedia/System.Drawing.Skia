using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Imaging.Effects;
using System.Drawing.Internals;
using System.Drawing.Text;
using System.Numerics;
using SkiaSharp;

namespace System.Drawing;

/// <summary>
/// Encapsulates a Skia-backed drawing surface.
/// </summary>
public sealed class Graphics : MarshalByRefObject, IDisposable, IDeviceContext
{
    /// <summary>Provides a callback method for deciding when the DrawImage method should prematurely cancel execution.</summary>
    public delegate bool DrawImageAbort(IntPtr callbackdata);

    /// <summary>Provides a callback method for the EnumerateMetafile method.</summary>
    public delegate bool EnumerateMetafileProc(
        EmfPlusRecordType recordType,
        int flags,
        int dataSize,
        IntPtr data,
        PlayRecordCallback? callbackData);

    private static readonly SKSurfaceProperties s_defaultSurfaceProperties = new(SKPixelGeometry.RgbHorizontal);
    private static readonly SKPaint s_sourceCopyPaint = new() { BlendMode = SKBlendMode.Src };

    private readonly SKSurface? _ownedSurface;
    private readonly Image? _targetImage;
    private readonly SKCanvas _canvas;
    private readonly bool _ownsCanvas;
    private readonly SKMatrix _baseMatrix;
    private readonly float _dpiX;
    private readonly float _dpiY;
    private SKPaint? _reusableFillPaint;
    private SKColor _reusableFillColor;
    private bool _reusableFillAntialias;
    private SKPaint? _reusableStrokePaint;
    private SKColor _reusableStrokeColor;
    private float _reusableStrokeWidth;
    private bool _reusableStrokeAntialias;
    private SKStrokeCap _reusableStrokeCap;
    private SKStrokeJoin _reusableStrokeJoin;
    private float _reusableStrokeMiter;
    private SKPathEffect? _reusableStrokePathEffect;
    private bool _matrixDirty;
    private bool _isPureTranslation;
    private float _cachedDeviceScale;
    private bool _disposed;

    private Graphics(
        SKCanvas canvas,
        bool ownsCanvas,
        SKSurface? ownedSurface = null,
        float dpiX = SkiaExtensions.DefaultDpi,
        float dpiY = SkiaExtensions.DefaultDpi,
        Image? targetImage = null)
    {
        _ownedSurface = ownedSurface;
        _targetImage = targetImage;
        _canvas = canvas;
        _ownsCanvas = ownsCanvas;
        _baseMatrix = canvas.TotalMatrix;
        UpdateMatrixMetrics(_baseMatrix);
        _dpiX = dpiX > 0f ? dpiX : SkiaExtensions.DefaultDpi;
        _dpiY = dpiY > 0f ? dpiY : SkiaExtensions.DefaultDpi;
    }

    /// <summary>Gets the horizontal resolution of this <see cref="Graphics"/>.</summary>
    public float DpiX => _dpiX;

    /// <summary>Gets the vertical resolution of this <see cref="Graphics"/>.</summary>
    public float DpiY => _dpiY;

    /// <summary>Gets or sets the rendering quality for this <see cref="Graphics"/>.</summary>
    public SmoothingMode SmoothingMode { get; set; } = SmoothingMode.Default;

    public CompositingMode CompositingMode { get; set; } = CompositingMode.SourceOver;
    public CompositingQuality CompositingQuality { get; set; } = CompositingQuality.Default;
    public InterpolationMode InterpolationMode { get; set; } = InterpolationMode.Default;
    public PixelOffsetMode PixelOffsetMode { get; set; } = PixelOffsetMode.Default;
    public TextRenderingHint TextRenderingHint { get; set; } = TextRenderingHint.SystemDefault;
    public GraphicsUnit PageUnit { get; set; } = GraphicsUnit.Display;
    public float PageScale { get; set; } = 1f;
    public Point RenderingOrigin { get; set; }
    public int TextContrast { get; set; } = 4;

    public Matrix Transform
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_baseMatrix.TryInvert(out SKMatrix invBase))
            {
                return Matrix.FromSKMatrix(invBase.PreConcat(_canvas.TotalMatrix));
            }

            return Matrix.FromSKMatrix(_canvas.TotalMatrix);
        }
        set
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ArgumentNullException.ThrowIfNull(value);
            SKMatrix combined = _baseMatrix.PreConcat(value.ToSKMatrix());
            _canvas.SetMatrix(combined);
            UpdateMatrixMetrics(combined);
        }
    }

    public void ResetTransform()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _canvas.SetMatrix(_baseMatrix);
        UpdateMatrixMetrics(_baseMatrix);
    }

    public void MultiplyTransform(Matrix matrix) => MultiplyTransform(matrix, MatrixOrder.Prepend);

    public void MultiplyTransform(Matrix matrix, MatrixOrder order)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(matrix);
        using Matrix current = Transform;
        current.Multiply(matrix, order);
        Transform = current;
    }

    public void TranslateTransform(float dx, float dy) => TranslateTransform(dx, dy, MatrixOrder.Prepend);

    public void TranslateTransform(float dx, float dy, MatrixOrder order)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (order == MatrixOrder.Prepend)
        {
            _canvas.Translate(dx, dy);
            return;
        }

        using Matrix current = Transform;
        current.Translate(dx, dy, order);
        Transform = current;
    }

    public void ScaleTransform(float sx, float sy) => ScaleTransform(sx, sy, MatrixOrder.Prepend);

    public void ScaleTransform(float sx, float sy, MatrixOrder order)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (order == MatrixOrder.Prepend)
        {
            _canvas.Scale(sx, sy);
            _matrixDirty = true;
            return;
        }

        using Matrix current = Transform;
        current.Scale(sx, sy, order);
        Transform = current;
    }

    public void RotateTransform(float angle) => RotateTransform(angle, MatrixOrder.Prepend);

    public void RotateTransform(float angle, MatrixOrder order)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (order == MatrixOrder.Prepend)
        {
            _canvas.RotateDegrees(angle);
            _matrixDirty = true;
            return;
        }

        using Matrix current = Transform;
        current.Rotate(angle, order);
        Transform = current;
    }

    public Matrix3x2 TransformElements
    {
        get
        {
            using Matrix m = Transform;
            return m.MatrixElements;
        }
        set
        {
            using var m = new Matrix(value);
            Transform = m;
        }
    }

    public Region Clip
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            SKRect b = _canvas.LocalClipBounds;
            return new Region(new RectangleF(b.Left, b.Top, b.Width, b.Height));
        }
        set
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ArgumentNullException.ThrowIfNull(value);
            SetClip(value, CombineMode.Replace);
        }
    }

    public RectangleF ClipBounds
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            SKRect b = _canvas.LocalClipBounds;
            return new RectangleF(b.Left, b.Top, b.Width, b.Height);
        }
    }

    public RectangleF VisibleClipBounds => ClipBounds;
    public bool IsClipEmpty => _canvas.IsClipEmpty;
    public bool IsVisibleClipEmpty => _canvas.IsClipEmpty;

    public IntPtr GetHdc() => IntPtr.Zero;
    public void ReleaseHdc() { }
    public void ReleaseHdc(IntPtr hdc) { }
    public void Flush() => _canvas.Flush();
    public void Flush(FlushIntention intention) => _canvas.Flush();

    public GraphicsState Save() => new(_canvas.Save());
    public void Restore(GraphicsState gstate)
    {
        ArgumentNullException.ThrowIfNull(gstate);
        _canvas.RestoreToCount(gstate.NativeState);
        _matrixDirty = true;
    }

    public GraphicsContainer BeginContainer() => new(_canvas.Save());
    public GraphicsContainer BeginContainer(RectangleF dstrect, RectangleF srcrect, GraphicsUnit unit) => new(_canvas.Save());
    public GraphicsContainer BeginContainer(Rectangle dstrect, Rectangle srcrect, GraphicsUnit unit) => new(_canvas.Save());
    public void EndContainer(GraphicsContainer container)
    {
        ArgumentNullException.ThrowIfNull(container);
        _canvas.RestoreToCount(container.NativeGraphicsContainer);
        _matrixDirty = true;
    }

    public void SetClip(Region region, CombineMode combineMode)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(region);
        if (!region.IsInfiniteRegion)
        {
            SKClipOperation op = combineMode == CombineMode.Exclude ? SKClipOperation.Difference : SKClipOperation.Intersect;
            _canvas.ClipRegion(region.NativeRegion, op);
        }
    }

    public void SetClip(Rectangle rect) => _canvas.ClipRect(rect.ToSKRect());
    public void SetClip(RectangleF rect) => _canvas.ClipRect(rect.ToSKRect());
    public void SetClip(GraphicsPath path) => SetClip(path, CombineMode.Replace);

    public void SetClip(GraphicsPath path, CombineMode combineMode)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(path);
        SKClipOperation op = combineMode == CombineMode.Exclude ? SKClipOperation.Difference : SKClipOperation.Intersect;
        _canvas.ClipPath(path.GetSKPath(), op, IsAntialiasEnabled());
    }

    public void DrawPath(Pen pen, GraphicsPath path)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(pen);
        ArgumentNullException.ThrowIfNull(path);
        SKPaint paint = AcquireStrokePaint(pen, out bool ownsPaint);
        bool shifted = BeginStrokeTransform();
        try
        {
            _canvas.DrawPath(path.GetSKPath(), paint);
        }
        finally
        {
            if (shifted)
            {
                _canvas.Restore();
            }

            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void FillPath(Brush brush, GraphicsPath path)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(brush);
        ArgumentNullException.ThrowIfNull(path);
        bool shifted = BeginStrokeTransform();
        SKPaint paint = AcquireFillPaint(brush, IsAntialiasEnabled(), shifted, out bool ownsPaint);
        try
        {
            _canvas.DrawPath(path.GetSKPath(), paint);
        }
        finally
        {
            if (shifted)
            {
                _canvas.Restore();
            }

            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void FillRegion(Brush brush, Region region)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(brush);
        ArgumentNullException.ThrowIfNull(region);
        SKPaint paint = AcquireFillPaint(brush, IsAntialiasEnabled(), out bool ownsPaint);
        try
        {
            if (region.IsInfiniteRegion)
            {
                _canvas.DrawPaint(paint);
            }
            else
            {
                _canvas.DrawRegion(region.NativeRegion, paint);
            }
        }
        finally
        {
            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void DrawImage(Image image, float x, float y)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(image);
        if (image.NativePicture is { } pic)
        {
            _canvas.Save();
            _canvas.Translate(x, y);
            _canvas.DrawPicture(pic);
            _canvas.Restore();
            return;
        }

        if (image.GetCachedSKImage() is { } skImg)
        {
            SKSamplingOptions sampling = GetSamplingOptions();
            if (CompositingMode == CompositingMode.SourceCopy)
            {
                _canvas.DrawImage(skImg, x, y, sampling, s_sourceCopyPaint);
            }
            else
            {
                _canvas.DrawImage(skImg, x, y, sampling);
            }
        }
    }

    public void DrawImage(Image image, int x, int y) => DrawImage(image, (float)x, y);
    public void DrawImage(Image image, Point point) => DrawImage(image, (float)point.X, point.Y);
    public void DrawImage(Image image, PointF point) => DrawImage(image, point.X, point.Y);

    public void DrawImage(Image image, RectangleF rect)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(image);
        if (image.NativePicture is { } pic)
        {
            int pw = Math.Max(1, image.Width);
            int ph = Math.Max(1, image.Height);
            _canvas.Save();
            _canvas.ClipRect(rect.ToSKRect());
            _canvas.Translate(rect.X, rect.Y);
            _canvas.Scale(rect.Width / pw, rect.Height / ph);
            _canvas.DrawPicture(pic);
            _canvas.Restore();
            return;
        }

        if (image.GetCachedSKImage() is { } skImg)
        {
            var dest = rect.ToSKRect();
            SKPaint? blitPaint = CompositingMode == CompositingMode.SourceCopy ? s_sourceCopyPaint : null;
            EnsureMatrixMetrics();
            if (_isPureTranslation
                && MathF.Abs(dest.Width - skImg.Width) < 0.01f
                && MathF.Abs(dest.Height - skImg.Height) < 0.01f
                && (InterpolationMode == InterpolationMode.NearestNeighbor
                    || (MathF.Abs(dest.Left - MathF.Round(dest.Left)) < 0.001f && MathF.Abs(dest.Top - MathF.Round(dest.Top)) < 0.001f)))
            {
                _canvas.DrawImage(skImg, dest.Left, dest.Top, blitPaint);
            }
            else
            {
                _canvas.DrawImage(skImg, dest, GetSamplingOptions(), blitPaint);
            }
        }
    }

    private SKSamplingOptions GetSamplingOptions() => InterpolationMode switch
    {
        InterpolationMode.NearestNeighbor => new SKSamplingOptions(SKFilterMode.Nearest),
        InterpolationMode.Bicubic or InterpolationMode.HighQualityBicubic or InterpolationMode.High => new SKSamplingOptions(SKCubicResampler.CatmullRom),
        InterpolationMode.HighQualityBilinear => new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear),
        _ => new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None),
    };

    public void DrawImage(Image image, Rectangle rect) => DrawImage(image, (RectangleF)rect);
    public void DrawImage(Image image, float x, float y, float width, float height) => DrawImage(image, new RectangleF(x, y, width, height));
    public void DrawImage(Image image, int x, int y, int width, int height) => DrawImage(image, new RectangleF(x, y, width, height));

    public void DrawImage(Image image, Effect effect) => DrawImage(image, effect, default, null, GraphicsUnit.Pixel, null);

    public void DrawImage(
        Image image,
        Effect effect,
        RectangleF srcRect = default,
        Matrix? transform = null,
        GraphicsUnit srcUnit = GraphicsUnit.Pixel,
        ImageAttributes? imageAttr = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(effect);
        if (image.NativeBitmap is not { } bmp)
        {
            return;
        }

        _canvas.Save();
        if (transform is not null)
        {
            _canvas.Concat(transform.ToSKMatrix());
        }

        SKRect srcBounds = srcRect.IsEmpty
            ? new SKRect(0, 0, bmp.Width, bmp.Height)
            : srcRect.ToSKRect();
        var dstBounds = new SKRect(0, 0, srcBounds.Width, srcBounds.Height);

        if (effect.UsesSpatialFilter)
        {
            using var srcImage = SKImage.FromBitmap(bmp);
            using SKImage? croppedImage = srcRect.IsEmpty
                ? null
                : srcImage.Subset(SKRectI.Round(srcBounds));
            SKImage activeImage = croppedImage ?? srcImage;
            SKShaderTileMode tileMode = effect.EdgeTileMode;
            using var shader = SKShader.CreateImage(activeImage, tileMode, tileMode);
            using var inputFilter = SKImageFilter.CreateShader(shader);
            using SKImageFilter? imageFilter = effect.CreateImageFilter(inputFilter);
            using SKColorFilter? effectColorFilter = effect.CreateColorFilter();
            using SKColorFilter? attrColorFilter = effectColorFilter is null ? imageAttr?.CreateSKColorFilter() : null;
            using var paint = new SKPaint
            {
                ImageFilter = imageFilter,
                ColorFilter = effectColorFilter ?? attrColorFilter,
            };
            _canvas.ClipRect(dstBounds);
            _canvas.DrawPaint(paint);
        }
        else
        {
            using SKColorFilter? effectColorFilter = effect.CreateColorFilter();
            using SKColorFilter? attrColorFilter = effectColorFilter is null ? imageAttr?.CreateSKColorFilter() : null;
            using var paint = new SKPaint
            {
                ColorFilter = effectColorFilter ?? attrColorFilter,
            };

            if (srcRect.IsEmpty)
            {
                _canvas.DrawBitmap(bmp, 0, 0, paint);
            }
            else
            {
                _canvas.DrawBitmap(bmp, srcBounds, dstBounds, paint);
            }
        }

        _canvas.Restore();
    }

    public void DrawCachedBitmap(CachedBitmap cachedBitmap, int x, int y)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(cachedBitmap);
        if (cachedBitmap.NativeImage is { } img)
        {
            _canvas.DrawImage(img, x, y);
        }
    }

    public void DrawIcon(Icon icon, int x, int y)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(icon);
        _canvas.DrawBitmap(icon.NativeBitmap, x, y);
    }

    public void DrawIcon(Icon icon, Rectangle targetRect)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(icon);
        _canvas.DrawBitmap(icon.NativeBitmap, targetRect.ToSKRect());
    }

    /// <summary>Creates a new <see cref="Graphics"/> from the specified <see cref="Image"/>.</summary>
    public static Graphics FromImage(Image image) => FromImage(image, 0f, 0f);

    internal static Graphics FromImage(Image image, float originOffsetX, float originOffsetY)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (image.NativeBitmap is not { } bmp)
        {
            throw new ArgumentException("Image has no backing bitmap.", nameof(image));
        }

        image.InvalidateCachedImage();
        var pixels = bmp.GetPixels();
        if (pixels != IntPtr.Zero && bmp.RowBytes > 0)
        {
            var surface = SKSurface.Create(bmp.Info, pixels, bmp.RowBytes, s_defaultSurfaceProperties);
            if (surface is not null)
            {
                if (originOffsetX != 0f || originOffsetY != 0f)
                {
                    surface.Canvas.Translate(originOffsetX, originOffsetY);
                }

                return new Graphics(
                    surface.Canvas,
                    ownsCanvas: false,
                    ownedSurface: surface,
                    dpiX: image.HorizontalResolution,
                    dpiY: image.VerticalResolution,
                    targetImage: image);
            }
        }

        var fallbackCanvas = new SKCanvas(bmp);
        if (originOffsetX != 0f || originOffsetY != 0f)
        {
            fallbackCanvas.Translate(originOffsetX, originOffsetY);
        }

        return new Graphics(
            fallbackCanvas,
            ownsCanvas: true,
            dpiX: image.HorizontalResolution,
            dpiY: image.VerticalResolution,
            targetImage: image);
    }

    internal static Graphics FromSKCanvas(SKCanvas canvas)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        return new Graphics(canvas, ownsCanvas: false);
    }

    internal static Graphics FromSKCanvas(SKCanvas canvas, float dpiX, float dpiY)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        return new Graphics(canvas, ownsCanvas: false, ownedSurface: null, dpiX: dpiX, dpiY: dpiY);
    }

    internal SKCanvas GetSKCanvas()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _matrixDirty = true;
        return _canvas;
    }

    /// <summary>Clears the entire drawing surface and fills it with the specified background color.</summary>
    public void Clear(Color color)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _canvas.Clear(color.ToSKColor());
    }

    /// <summary>Draws a line connecting the two points specified by the coordinate pairs.</summary>
    public void DrawLine(Pen pen, int x1, int y1, int x2, int y2)
        => DrawLine(pen, (float)x1, y1, x2, y2);

    /// <summary>Draws a line connecting the two points specified by the coordinate pairs.</summary>
    public void DrawLine(Pen pen, float x1, float y1, float x2, float y2)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(pen);
        SKPaint paint = AcquireStrokePaint(pen, out bool ownsPaint);
        if (CanInlineHalfPixelShift(ownsPaint))
        {
            try
            {
                _canvas.DrawLine(x1 + 0.5f, y1 + 0.5f, x2 + 0.5f, y2 + 0.5f, paint);
            }
            finally
            {
                if (ownsPaint)
                {
                    paint.Dispose();
                }
            }
            return;
        }

        bool shifted = BeginStrokeTransform();
        try
        {
            _canvas.DrawLine(x1, y1, x2, y2, paint);
        }
        finally
        {
            if (shifted)
            {
                _canvas.Restore();
            }

            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    /// <summary>Draws a line connecting two <see cref="Point"/> structures.</summary>
    public void DrawLine(Pen pen, Point pt1, Point pt2)
        => DrawLine(pen, pt1.X, pt1.Y, pt2.X, pt2.Y);

    /// <summary>Draws a line connecting two <see cref="PointF"/> structures.</summary>
    public void DrawLine(Pen pen, PointF pt1, PointF pt2)
        => DrawLine(pen, pt1.X, pt1.Y, pt2.X, pt2.Y);

    /// <summary>Draws a rectangle specified by a coordinate pair, a width, and a height.</summary>
    public void DrawRectangle(Pen pen, int x, int y, int width, int height)
        => DrawRectangle(pen, (float)x, y, width, height);

    /// <summary>Draws a rectangle specified by a coordinate pair, a width, and a height.</summary>
    public void DrawRectangle(Pen pen, float x, float y, float width, float height)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(pen);
        SKPaint paint = AcquireStrokePaint(pen, out bool ownsPaint);
        if (CanInlineHalfPixelShift(ownsPaint))
        {
            try
            {
                _canvas.DrawRect(x + 0.5f, y + 0.5f, width, height, paint);
            }
            finally
            {
                if (ownsPaint)
                {
                    paint.Dispose();
                }
            }
            return;
        }

        bool shifted = BeginStrokeTransform();
        try
        {
            _canvas.DrawRect(x, y, width, height, paint);
        }
        finally
        {
            if (shifted)
            {
                _canvas.Restore();
            }

            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    /// <summary>Draws a rectangle specified by a <see cref="Rectangle"/> structure.</summary>
    public void DrawRectangle(Pen pen, Rectangle rect)
        => DrawRectangle(pen, rect.X, rect.Y, rect.Width, rect.Height);

    /// <summary>Fills the interior of a rectangle specified by a pair of coordinates, a width, and a height.</summary>
    public void FillRectangle(Brush brush, int x, int y, int width, int height)
        => FillRectangle(brush, (float)x, y, width, height);

    /// <summary>Fills the interior of a rectangle specified by a pair of coordinates, a width, and a height.</summary>
    public void FillRectangle(Brush brush, float x, float y, float width, float height)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(brush);
        if (brush is SolidBrush && ShouldApplyHalfPixelShift())
        {
            EnsureMatrixMetrics();
            if (_isPureTranslation)
            {
                SKPaint solidPaint = AcquireFillPaint(brush, IsAntialiasEnabled(), compensateHalfPixel: false, out _);
                _canvas.DrawRect(x + 0.5f, y + 0.5f, width, height, solidPaint);
                return;
            }
        }

        bool shifted = BeginStrokeTransform();
        SKPaint paint = AcquireFillPaint(brush, IsAntialiasEnabled(), shifted, out bool ownsPaint);
        try
        {
            _canvas.DrawRect(x, y, width, height, paint);
        }
        finally
        {
            if (shifted)
            {
                _canvas.Restore();
            }

            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    /// <summary>Fills the interior of a rectangle specified by a <see cref="Rectangle"/> structure.</summary>
    public void FillRectangle(Brush brush, Rectangle rect)
        => FillRectangle(brush, rect.X, rect.Y, rect.Width, rect.Height);

    /// <summary>Fills the interior of a rectangle specified by a <see cref="RectangleF"/> structure.</summary>
    public void FillRectangle(Brush brush, RectangleF rect)
        => FillRectangle(brush, rect.X, rect.Y, rect.Width, rect.Height);

    /// <summary>Draws an ellipse defined by a bounding rectangle.</summary>
    public void DrawEllipse(Pen pen, float x, float y, float width, float height)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(pen);
        SKPaint paint = AcquireStrokePaint(pen, out bool ownsPaint);
        if (CanInlineHalfPixelShift(ownsPaint))
        {
            try
            {
                _canvas.DrawOval(SKRect.Create(x + 0.5f, y + 0.5f, width, height), paint);
            }
            finally
            {
                if (ownsPaint)
                {
                    paint.Dispose();
                }
            }
            return;
        }

        bool shifted = BeginStrokeTransform();
        try
        {
            _canvas.DrawOval(SKRect.Create(x, y, width, height), paint);
        }
        finally
        {
            if (shifted)
            {
                _canvas.Restore();
            }

            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    /// <summary>Draws an ellipse defined by a bounding rectangle.</summary>
    public void DrawEllipse(Pen pen, int x, int y, int width, int height)
        => DrawEllipse(pen, (float)x, y, width, height);

    /// <summary>Draws an ellipse defined by a bounding rectangle.</summary>
    public void DrawEllipse(Pen pen, Rectangle rect)
        => DrawEllipse(pen, (float)rect.X, rect.Y, rect.Width, rect.Height);

    /// <summary>Draws an ellipse defined by a bounding rectangle.</summary>
    public void DrawEllipse(Pen pen, RectangleF rect)
        => DrawEllipse(pen, rect.X, rect.Y, rect.Width, rect.Height);

    /// <summary>Fills the interior of an ellipse defined by a bounding rectangle.</summary>
    public void FillEllipse(Brush brush, float x, float y, float width, float height)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(brush);
        if (brush is SolidBrush && ShouldApplyHalfPixelShift())
        {
            EnsureMatrixMetrics();
            if (_isPureTranslation)
            {
                SKPaint solidPaint = AcquireFillPaint(brush, IsAntialiasEnabled(), compensateHalfPixel: false, out _);
                _canvas.DrawOval(SKRect.Create(x + 0.5f, y + 0.5f, width, height), solidPaint);
                return;
            }
        }

        bool shifted = BeginStrokeTransform();
        SKPaint paint = AcquireFillPaint(brush, IsAntialiasEnabled(), shifted, out bool ownsPaint);
        try
        {
            _canvas.DrawOval(SKRect.Create(x, y, width, height), paint);
        }
        finally
        {
            if (shifted)
            {
                _canvas.Restore();
            }

            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    /// <summary>Fills the interior of an ellipse defined by a bounding rectangle.</summary>
    public void FillEllipse(Brush brush, int x, int y, int width, int height)
        => FillEllipse(brush, (float)x, y, width, height);

    /// <summary>Fills the interior of an ellipse defined by a bounding rectangle.</summary>
    public void FillEllipse(Brush brush, Rectangle rect)
        => FillEllipse(brush, (float)rect.X, rect.Y, rect.Width, rect.Height);

    /// <summary>Fills the interior of an ellipse defined by a bounding rectangle.</summary>
    public void FillEllipse(Brush brush, RectangleF rect)
        => FillEllipse(brush, rect.X, rect.Y, rect.Width, rect.Height);

    public void DrawArc(Pen pen, float x, float y, float width, float height, float startAngle, float sweepAngle)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(pen);
        SKPaint paint = AcquireStrokePaint(pen, out bool ownsPaint);
        bool shifted = BeginStrokeTransform();
        try
        {
            using var path = new SKPath();
            var rect = SKRect.Create(x, y, width, height);
            if (MathF.Abs(sweepAngle) >= 360f)
            {
                path.AddOval(rect);
            }
            else
            {
                path.AddArc(rect, startAngle, sweepAngle);
            }
            _canvas.DrawPath(path, paint);
        }
        finally
        {
            if (shifted)
            {
                _canvas.Restore();
            }

            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void DrawArc(Pen pen, int x, int y, int width, int height, int startAngle, int sweepAngle)
        => DrawArc(pen, (float)x, y, width, height, startAngle, sweepAngle);

    public void DrawArc(Pen pen, Rectangle rect, float startAngle, float sweepAngle)
        => DrawArc(pen, rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);

    public void DrawArc(Pen pen, RectangleF rect, float startAngle, float sweepAngle)
        => DrawArc(pen, rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);

    public void DrawPie(Pen pen, float x, float y, float width, float height, float startAngle, float sweepAngle)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(pen);
        SKPaint paint = AcquireStrokePaint(pen, out bool ownsPaint);
        bool shifted = BeginStrokeTransform();
        try
        {
            using SKPath path = BuildPiePath(x, y, width, height, startAngle, sweepAngle);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
            if (shifted)
            {
                _canvas.Restore();
            }

            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void DrawPie(Pen pen, int x, int y, int width, int height, int startAngle, int sweepAngle)
        => DrawPie(pen, (float)x, y, width, height, startAngle, sweepAngle);

    public void DrawPie(Pen pen, Rectangle rect, float startAngle, float sweepAngle)
        => DrawPie(pen, rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);

    public void DrawPie(Pen pen, RectangleF rect, float startAngle, float sweepAngle)
        => DrawPie(pen, rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);

    public void FillPie(Brush brush, float x, float y, float width, float height, float startAngle, float sweepAngle)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(brush);
        bool shifted = BeginStrokeTransform();
        SKPaint paint = AcquireFillPaint(brush, IsAntialiasEnabled(), shifted, out bool ownsPaint);
        try
        {
            using SKPath path = BuildPiePath(x, y, width, height, startAngle, sweepAngle);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
            if (shifted)
            {
                _canvas.Restore();
            }

            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void FillPie(Brush brush, int x, int y, int width, int height, int startAngle, int sweepAngle)
        => FillPie(brush, (float)x, y, width, height, startAngle, sweepAngle);

    public void FillPie(Brush brush, Rectangle rect, float startAngle, float sweepAngle)
        => FillPie(brush, rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);

    public void FillPie(Brush brush, RectangleF rect, float startAngle, float sweepAngle)
        => FillPie(brush, rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);

    public void DrawBezier(Pen pen, float x1, float y1, float x2, float y2, float x3, float y3, float x4, float y4)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(pen);
        SKPaint paint = AcquireStrokePaint(pen, out bool ownsPaint);
        bool shifted = BeginStrokeTransform();
        try
        {
            using var path = new SKPath();
            path.MoveTo(x1, y1);
            path.CubicTo(x2, y2, x3, y3, x4, y4);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
            if (shifted)
            {
                _canvas.Restore();
            }

            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void DrawBezier(Pen pen, Point pt1, Point pt2, Point pt3, Point pt4)
        => DrawBezier(pen, pt1.X, pt1.Y, pt2.X, pt2.Y, pt3.X, pt3.Y, pt4.X, pt4.Y);

    public void DrawBezier(Pen pen, PointF pt1, PointF pt2, PointF pt3, PointF pt4)
        => DrawBezier(pen, pt1.X, pt1.Y, pt2.X, pt2.Y, pt3.X, pt3.Y, pt4.X, pt4.Y);

    public void DrawLines(Pen pen, Point[] points)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(pen);
        ArgumentNullException.ThrowIfNull(points);
        if (points.Length < 2)
        {
            return;
        }

        SKPaint paint = AcquireStrokePaint(pen, out bool ownsPaint);
        bool shifted = BeginStrokeTransform();
        try
        {
            using SKPath path = BuildPolyPath(points, close: false);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
            if (shifted)
            {
                _canvas.Restore();
            }

            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void DrawLines(Pen pen, PointF[] points)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(pen);
        ArgumentNullException.ThrowIfNull(points);
        if (points.Length < 2)
        {
            return;
        }

        SKPaint paint = AcquireStrokePaint(pen, out bool ownsPaint);
        bool shifted = BeginStrokeTransform();
        try
        {
            using SKPath path = BuildPolyPath(points, close: false);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
            if (shifted)
            {
                _canvas.Restore();
            }

            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void DrawPolygon(Pen pen, Point[] points)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(pen);
        ArgumentNullException.ThrowIfNull(points);
        if (points.Length < 2)
        {
            return;
        }

        SKPaint paint = AcquireStrokePaint(pen, out bool ownsPaint);
        bool shifted = BeginStrokeTransform();
        try
        {
            using SKPath path = BuildPolyPath(points, close: true);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
            if (shifted)
            {
                _canvas.Restore();
            }

            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void DrawPolygon(Pen pen, PointF[] points)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(pen);
        ArgumentNullException.ThrowIfNull(points);
        if (points.Length < 2)
        {
            return;
        }

        SKPaint paint = AcquireStrokePaint(pen, out bool ownsPaint);
        bool shifted = BeginStrokeTransform();
        try
        {
            using SKPath path = BuildPolyPath(points, close: true);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
            if (shifted)
            {
                _canvas.Restore();
            }

            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void FillPolygon(Brush brush, Point[] points)
        => FillPolygon(brush, points, FillMode.Alternate);

    public void FillPolygon(Brush brush, ReadOnlySpan<Point> points)
        => FillPolygon(brush, points, FillMode.Alternate);

    public void FillPolygon(Brush brush, Point[] points, FillMode fillMode)
    {
        ArgumentNullException.ThrowIfNull(points);
        FillPolygon(brush, points.AsSpan(), fillMode);
    }

    public void FillPolygon(Brush brush, ReadOnlySpan<Point> points, FillMode fillMode)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(brush);
        if (points.Length < 2)
        {
            return;
        }

        bool shifted = BeginStrokeTransform();
        SKPaint paint = AcquireFillPaint(brush, IsAntialiasEnabled(), shifted, out bool ownsPaint);
        try
        {
            using SKPath path = BuildPolyPath(points, close: true, fillMode);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
            if (shifted)
            {
                _canvas.Restore();
            }

            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void FillPolygon(Brush brush, PointF[] points)
        => FillPolygon(brush, points, FillMode.Alternate);

    public void FillPolygon(Brush brush, ReadOnlySpan<PointF> points)
        => FillPolygon(brush, points, FillMode.Alternate);

    public void FillPolygon(Brush brush, PointF[] points, FillMode fillMode)
    {
        ArgumentNullException.ThrowIfNull(points);
        FillPolygon(brush, points.AsSpan(), fillMode);
    }

    public void FillPolygon(Brush brush, ReadOnlySpan<PointF> points, FillMode fillMode)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(brush);
        if (points.Length < 2)
        {
            return;
        }

        bool shifted = BeginStrokeTransform();
        SKPaint paint = AcquireFillPaint(brush, IsAntialiasEnabled(), shifted, out bool ownsPaint);
        try
        {
            using SKPath path = BuildPolyPath(points, close: true, fillMode);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
            if (shifted)
            {
                _canvas.Restore();
            }

            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void DrawCurve(Pen pen, Point[] points)
        => DrawCurve(pen, points, PathGeometryHelper.DefaultCurveTension);

    public void DrawCurve(Pen pen, ReadOnlySpan<Point> points)
        => DrawCurve(pen, points, PathGeometryHelper.DefaultCurveTension);

    public void DrawCurve(Pen pen, Point[] points, float tension)
    {
        ArgumentNullException.ThrowIfNull(points);
        DrawCurve(pen, points.AsSpan(), tension);
    }

    public void DrawCurve(Pen pen, ReadOnlySpan<Point> points, float tension)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(pen);
        if (points.Length < 2)
        {
            throw new ArgumentException("At least 2 points are required.", nameof(points));
        }

        DrawCurve(pen, points, 0, points.Length - 1, tension);
    }

    public void DrawCurve(Pen pen, Point[] points, int offset, int numberOfSegments, float tension)
    {
        ArgumentNullException.ThrowIfNull(points);
        DrawCurve(pen, points.AsSpan(), offset, numberOfSegments, tension);
    }

    public void DrawCurve(Pen pen, ReadOnlySpan<Point> points, int offset, int numberOfSegments, float tension)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(pen);
        ValidateCurveSegments(points.Length, offset, numberOfSegments);
        SKPaint paint = AcquireStrokePaint(pen, out bool ownsPaint);
        bool shifted = BeginStrokeTransform();
        try
        {
            using SKPath path = PathGeometryHelper.BuildCardinalSplineSKPath(points, offset, numberOfSegments, tension, closed: false);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
            if (shifted)
            {
                _canvas.Restore();
            }

            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void DrawCurve(Pen pen, PointF[] points)
        => DrawCurve(pen, points, PathGeometryHelper.DefaultCurveTension);

    public void DrawCurve(Pen pen, ReadOnlySpan<PointF> points)
        => DrawCurve(pen, points, PathGeometryHelper.DefaultCurveTension);

    public void DrawCurve(Pen pen, PointF[] points, float tension)
    {
        ArgumentNullException.ThrowIfNull(points);
        DrawCurve(pen, points.AsSpan(), tension);
    }

    public void DrawCurve(Pen pen, ReadOnlySpan<PointF> points, float tension)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(pen);
        if (points.Length < 2)
        {
            throw new ArgumentException("At least 2 points are required.", nameof(points));
        }

        DrawCurve(pen, points, 0, points.Length - 1, tension);
    }

    public void DrawCurve(Pen pen, PointF[] points, int offset, int numberOfSegments)
        => DrawCurve(pen, points, offset, numberOfSegments, PathGeometryHelper.DefaultCurveTension);

    public void DrawCurve(Pen pen, ReadOnlySpan<PointF> points, int offset, int numberOfSegments)
        => DrawCurve(pen, points, offset, numberOfSegments, PathGeometryHelper.DefaultCurveTension);

    public void DrawCurve(Pen pen, PointF[] points, int offset, int numberOfSegments, float tension)
    {
        ArgumentNullException.ThrowIfNull(points);
        DrawCurve(pen, points.AsSpan(), offset, numberOfSegments, tension);
    }

    public void DrawCurve(Pen pen, ReadOnlySpan<PointF> points, int offset, int numberOfSegments, float tension)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(pen);
        ValidateCurveSegments(points.Length, offset, numberOfSegments);
        SKPaint paint = AcquireStrokePaint(pen, out bool ownsPaint);
        bool shifted = BeginStrokeTransform();
        try
        {
            using SKPath path = PathGeometryHelper.BuildCardinalSplineSKPath(points, offset, numberOfSegments, tension, closed: false);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
            if (shifted)
            {
                _canvas.Restore();
            }

            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void DrawClosedCurve(Pen pen, Point[] points)
        => DrawClosedCurve(pen, points, PathGeometryHelper.DefaultCurveTension, FillMode.Alternate);

    public void DrawClosedCurve(Pen pen, ReadOnlySpan<Point> points)
        => DrawClosedCurve(pen, points, PathGeometryHelper.DefaultCurveTension, FillMode.Alternate);

    public void DrawClosedCurve(Pen pen, Point[] points, float tension, FillMode fillmode)
    {
        ArgumentNullException.ThrowIfNull(points);
        DrawClosedCurve(pen, points.AsSpan(), tension, fillmode);
    }

    public void DrawClosedCurve(Pen pen, ReadOnlySpan<Point> points, float tension, FillMode fillmode)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(pen);
        if (points.Length < 3)
        {
            throw new ArgumentException("At least 3 points are required.", nameof(points));
        }

        SKPaint paint = AcquireStrokePaint(pen, out bool ownsPaint);
        bool shifted = BeginStrokeTransform();
        try
        {
            using SKPath path = PathGeometryHelper.BuildCardinalSplineSKPath(points, 0, points.Length, tension, closed: true, fillmode);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
            if (shifted)
            {
                _canvas.Restore();
            }

            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void DrawClosedCurve(Pen pen, PointF[] points)
        => DrawClosedCurve(pen, points, PathGeometryHelper.DefaultCurveTension, FillMode.Alternate);

    public void DrawClosedCurve(Pen pen, ReadOnlySpan<PointF> points)
        => DrawClosedCurve(pen, points, PathGeometryHelper.DefaultCurveTension, FillMode.Alternate);

    public void DrawClosedCurve(Pen pen, PointF[] points, float tension, FillMode fillmode)
    {
        ArgumentNullException.ThrowIfNull(points);
        DrawClosedCurve(pen, points.AsSpan(), tension, fillmode);
    }

    public void DrawClosedCurve(Pen pen, ReadOnlySpan<PointF> points, float tension, FillMode fillmode)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(pen);
        if (points.Length < 3)
        {
            throw new ArgumentException("At least 3 points are required.", nameof(points));
        }

        SKPaint paint = AcquireStrokePaint(pen, out bool ownsPaint);
        bool shifted = BeginStrokeTransform();
        try
        {
            using SKPath path = PathGeometryHelper.BuildCardinalSplineSKPath(points, 0, points.Length, tension, closed: true, fillmode);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
            if (shifted)
            {
                _canvas.Restore();
            }

            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void FillClosedCurve(Brush brush, Point[] points)
        => FillClosedCurve(brush, points, FillMode.Alternate, PathGeometryHelper.DefaultCurveTension);

    public void FillClosedCurve(Brush brush, ReadOnlySpan<Point> points)
        => FillClosedCurve(brush, points, FillMode.Alternate, PathGeometryHelper.DefaultCurveTension);

    public void FillClosedCurve(Brush brush, Point[] points, FillMode fillmode)
        => FillClosedCurve(brush, points, fillmode, PathGeometryHelper.DefaultCurveTension);

    public void FillClosedCurve(Brush brush, ReadOnlySpan<Point> points, FillMode fillmode)
        => FillClosedCurve(brush, points, fillmode, PathGeometryHelper.DefaultCurveTension);

    public void FillClosedCurve(Brush brush, Point[] points, FillMode fillmode, float tension)
    {
        ArgumentNullException.ThrowIfNull(points);
        FillClosedCurve(brush, points.AsSpan(), fillmode, tension);
    }

    public void FillClosedCurve(Brush brush, ReadOnlySpan<Point> points, FillMode fillmode, float tension)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(brush);
        if (points.Length < 3)
        {
            throw new ArgumentException("At least 3 points are required.", nameof(points));
        }

        bool shifted = BeginStrokeTransform();
        SKPaint paint = AcquireFillPaint(brush, IsAntialiasEnabled(), shifted, out bool ownsPaint);
        try
        {
            using SKPath path = PathGeometryHelper.BuildCardinalSplineSKPath(points, 0, points.Length, tension, closed: true, fillmode);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
            if (shifted)
            {
                _canvas.Restore();
            }

            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void FillClosedCurve(Brush brush, PointF[] points)
        => FillClosedCurve(brush, points, FillMode.Alternate, PathGeometryHelper.DefaultCurveTension);

    public void FillClosedCurve(Brush brush, ReadOnlySpan<PointF> points)
        => FillClosedCurve(brush, points, FillMode.Alternate, PathGeometryHelper.DefaultCurveTension);

    public void FillClosedCurve(Brush brush, PointF[] points, FillMode fillmode)
        => FillClosedCurve(brush, points, fillmode, PathGeometryHelper.DefaultCurveTension);

    public void FillClosedCurve(Brush brush, ReadOnlySpan<PointF> points, FillMode fillmode)
        => FillClosedCurve(brush, points, fillmode, PathGeometryHelper.DefaultCurveTension);

    public void FillClosedCurve(Brush brush, PointF[] points, FillMode fillmode, float tension)
    {
        ArgumentNullException.ThrowIfNull(points);
        FillClosedCurve(brush, points.AsSpan(), fillmode, tension);
    }

    public void FillClosedCurve(Brush brush, ReadOnlySpan<PointF> points, FillMode fillmode, float tension)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(brush);
        if (points.Length < 3)
        {
            throw new ArgumentException("At least 3 points are required.", nameof(points));
        }

        bool shifted = BeginStrokeTransform();
        SKPaint paint = AcquireFillPaint(brush, IsAntialiasEnabled(), shifted, out bool ownsPaint);
        try
        {
            using SKPath path = PathGeometryHelper.BuildCardinalSplineSKPath(points, 0, points.Length, tension, closed: true, fillmode);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
            if (shifted)
            {
                _canvas.Restore();
            }

            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void DrawRectangles(Pen pen, Rectangle[] rects)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(pen);
        ArgumentNullException.ThrowIfNull(rects);
        if (rects.Length == 0)
        {
            return;
        }

        SKPaint paint = AcquireStrokePaint(pen, out bool ownsPaint);
        bool shifted = BeginStrokeTransform();
        try
        {
            foreach (Rectangle r in rects)
            {
                _canvas.DrawRect(r.X, r.Y, r.Width, r.Height, paint);
            }
        }
        finally
        {
            if (shifted)
            {
                _canvas.Restore();
            }

            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void DrawRectangles(Pen pen, RectangleF[] rects)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(pen);
        ArgumentNullException.ThrowIfNull(rects);
        if (rects.Length == 0)
        {
            return;
        }

        SKPaint paint = AcquireStrokePaint(pen, out bool ownsPaint);
        bool shifted = BeginStrokeTransform();
        try
        {
            foreach (RectangleF r in rects)
            {
                _canvas.DrawRect(r.X, r.Y, r.Width, r.Height, paint);
            }
        }
        finally
        {
            if (shifted)
            {
                _canvas.Restore();
            }

            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void FillRectangles(Brush brush, Rectangle[] rects)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(brush);
        ArgumentNullException.ThrowIfNull(rects);
        if (rects.Length == 0)
        {
            return;
        }

        bool shifted = BeginStrokeTransform();
        SKPaint paint = AcquireFillPaint(brush, IsAntialiasEnabled(), shifted, out bool ownsPaint);
        try
        {
            foreach (Rectangle r in rects)
            {
                _canvas.DrawRect(r.X, r.Y, r.Width, r.Height, paint);
            }
        }
        finally
        {
            if (shifted)
            {
                _canvas.Restore();
            }

            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void FillRectangles(Brush brush, RectangleF[] rects)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(brush);
        ArgumentNullException.ThrowIfNull(rects);
        if (rects.Length == 0)
        {
            return;
        }

        bool shifted = BeginStrokeTransform();
        SKPaint paint = AcquireFillPaint(brush, IsAntialiasEnabled(), shifted, out bool ownsPaint);
        try
        {
            foreach (RectangleF r in rects)
            {
                _canvas.DrawRect(r.X, r.Y, r.Width, r.Height, paint);
            }
        }
        finally
        {
            if (shifted)
            {
                _canvas.Restore();
            }

            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void TransformPoints(CoordinateSpace destSpace, CoordinateSpace srcSpace, PointF[] pts)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(pts);
        if (destSpace == srcSpace)
        {
            return;
        }
        using Matrix m = Transform;
        if (srcSpace == CoordinateSpace.World)
        {
            m.TransformPoints(pts);
        }
        else if (m.IsInvertible)
        {
            m.Invert();
            m.TransformPoints(pts);
        }
    }

    public Region[] MeasureCharacterRanges(string? text, Font font, RectangleF layoutRect, StringFormat? stringFormat)
        => MeasureCharacterRanges(text.AsSpan(), font, layoutRect, stringFormat);

    public Region[] MeasureCharacterRanges(ReadOnlySpan<char> text, Font font, RectangleF layoutRect, StringFormat? stringFormat)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(font);
        if (text.IsEmpty)
        {
            return [];
        }

        return TextLayoutEngine.MeasureCharacterRanges(text, font, layoutRect, stringFormat, TextRenderingHint, _dpiY);
    }

    /// <summary>Draws the specified text string at the specified location with the specified formatting.</summary>
    public void DrawString(string? s, Font font, Brush brush, float x, float y, StringFormat? format)
        => DrawString(s.AsSpan(), font, brush, new RectangleF(x, y, 0f, 0f), format);

    /// <summary>Draws the specified text span at the specified location with the specified formatting.</summary>
    public void DrawString(ReadOnlySpan<char> s, Font font, Brush brush, float x, float y, StringFormat? format)
        => DrawString(s, font, brush, new RectangleF(x, y, 0f, 0f), format);

    /// <summary>Draws the specified text string at the specified location.</summary>
    public void DrawString(string? s, Font font, Brush brush, float x, float y)
        => DrawString(s.AsSpan(), font, brush, new RectangleF(x, y, 0f, 0f), null);

    /// <summary>Draws the specified text span at the specified location.</summary>
    public void DrawString(ReadOnlySpan<char> s, Font font, Brush brush, float x, float y)
        => DrawString(s, font, brush, new RectangleF(x, y, 0f, 0f), null);

    /// <summary>Draws the specified text string at the specified location.</summary>
    public void DrawString(string? s, Font font, Brush brush, PointF point)
        => DrawString(s.AsSpan(), font, brush, new RectangleF(point.X, point.Y, 0f, 0f), null);

    /// <summary>Draws the specified text span at the specified location.</summary>
    public void DrawString(ReadOnlySpan<char> s, Font font, Brush brush, PointF point)
        => DrawString(s, font, brush, new RectangleF(point.X, point.Y, 0f, 0f), null);

    /// <summary>Draws the specified text string at the specified location with the specified formatting.</summary>
    public void DrawString(string? s, Font font, Brush brush, PointF point, StringFormat? format)
        => DrawString(s.AsSpan(), font, brush, new RectangleF(point.X, point.Y, 0f, 0f), format);

    /// <summary>Draws the specified text span at the specified location with the specified formatting.</summary>
    public void DrawString(ReadOnlySpan<char> s, Font font, Brush brush, PointF point, StringFormat? format)
        => DrawString(s, font, brush, new RectangleF(point.X, point.Y, 0f, 0f), format);

    /// <summary>Draws the specified text string in the specified rectangle.</summary>
    public void DrawString(string? s, Font font, Brush brush, RectangleF layoutRectangle)
        => DrawString(s.AsSpan(), font, brush, layoutRectangle, null);

    /// <summary>Draws the specified text span in the specified rectangle.</summary>
    public void DrawString(ReadOnlySpan<char> s, Font font, Brush brush, RectangleF layoutRectangle)
        => DrawString(s, font, brush, layoutRectangle, null);

    /// <summary>Draws the specified text string in the specified rectangle with the specified formatting.</summary>
    public void DrawString(string? s, Font font, Brush brush, RectangleF layoutRectangle, StringFormat? format)
        => DrawString(s.AsSpan(), font, brush, layoutRectangle, format);

    /// <summary>Draws the specified text span in the specified rectangle with the specified formatting.</summary>
    public void DrawString(ReadOnlySpan<char> s, Font font, Brush brush, RectangleF layoutRectangle, StringFormat? format)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(brush);
        if (s.IsEmpty)
        {
            return;
        }

        SKPaint paint = AcquireFillPaint(brush, isAntialias: true, out bool ownsPaint);
        try
        {
            TextLayoutEngine.Draw(_canvas, s, font, paint, layoutRectangle, format, TextRenderingHint, _dpiY, _ownedSurface, TextContrast);
        }
        finally
        {
            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    /// <summary>Measures the specified string when drawn with the specified <see cref="Font"/>.</summary>
    public SizeF MeasureString(string? text, Font font)
        => MeasureString(text.AsSpan(), font, SizeF.Empty, null, out _, out _);

    /// <summary>Measures the specified text span when drawn with the specified <see cref="Font"/>.</summary>
    public SizeF MeasureString(ReadOnlySpan<char> text, Font font)
        => MeasureString(text, font, SizeF.Empty, null, out _, out _);

    /// <summary>Measures the specified string when drawn with the specified <see cref="Font"/> and maximum width.</summary>
    public SizeF MeasureString(string? text, Font font, int width)
        => MeasureString(text.AsSpan(), font, new SizeF(width, 999999f), null, out _, out _);

    /// <summary>Measures the specified text span when drawn with the specified <see cref="Font"/> and maximum width.</summary>
    public SizeF MeasureString(ReadOnlySpan<char> text, Font font, int width)
        => MeasureString(text, font, new SizeF(width, 999999f), null, out _, out _);

    /// <summary>Measures the specified string when drawn with the specified <see cref="Font"/> in the specified layout area.</summary>
    public SizeF MeasureString(string? text, Font font, SizeF layoutArea)
        => MeasureString(text.AsSpan(), font, layoutArea, null, out _, out _);

    /// <summary>Measures the specified text span when drawn with the specified <see cref="Font"/> in the specified layout area.</summary>
    public SizeF MeasureString(ReadOnlySpan<char> text, Font font, SizeF layoutArea)
        => MeasureString(text, font, layoutArea, null, out _, out _);

    /// <summary>Measures the specified string when drawn with the specified <see cref="Font"/> and formatting at the specified origin.</summary>
    public SizeF MeasureString(string? text, Font font, PointF origin, StringFormat? stringFormat)
        => MeasureString(text.AsSpan(), font, SizeF.Empty, stringFormat, out _, out _);

    /// <summary>Measures the specified text span when drawn with the specified <see cref="Font"/> and formatting at the specified origin.</summary>
    public SizeF MeasureString(ReadOnlySpan<char> text, Font font, PointF origin, StringFormat? stringFormat)
        => MeasureString(text, font, SizeF.Empty, stringFormat, out _, out _);

    /// <summary>Measures the specified string when drawn with the specified <see cref="Font"/>, maximum width, and formatting.</summary>
    public SizeF MeasureString(string? text, Font font, int width, StringFormat? format)
        => MeasureString(text.AsSpan(), font, new SizeF(width, 999999f), format, out _, out _);

    /// <summary>Measures the specified text span when drawn with the specified <see cref="Font"/>, maximum width, and formatting.</summary>
    public SizeF MeasureString(ReadOnlySpan<char> text, Font font, int width, StringFormat? format)
        => MeasureString(text, font, new SizeF(width, 999999f), format, out _, out _);

    /// <summary>Measures the specified string when drawn with the specified <see cref="Font"/> in the specified layout area with the specified formatting.</summary>
    public SizeF MeasureString(string? text, Font font, SizeF layoutArea, StringFormat? stringFormat)
        => MeasureString(text.AsSpan(), font, layoutArea, stringFormat, out _, out _);

    /// <summary>Measures the specified text span when drawn with the specified <see cref="Font"/> in the specified layout area with the specified formatting.</summary>
    public SizeF MeasureString(ReadOnlySpan<char> text, Font font, SizeF layoutArea, StringFormat? stringFormat)
        => MeasureString(text, font, layoutArea, stringFormat, out _, out _);

    /// <summary>Measures the specified string when drawn with the specified <see cref="Font"/> and returns the number of characters and lines fitted.</summary>
    public SizeF MeasureString(string? text, Font font, SizeF layoutArea, StringFormat? stringFormat, out int charactersFitted, out int linesFilled)
        => MeasureString(text.AsSpan(), font, layoutArea, stringFormat, out charactersFitted, out linesFilled);

    /// <summary>Measures the specified text span when drawn with the specified <see cref="Font"/> and returns the number of characters and lines fitted.</summary>
    public SizeF MeasureString(ReadOnlySpan<char> text, Font font, SizeF layoutArea, StringFormat? stringFormat, out int charactersFitted, out int linesFilled)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(font);
        if (text.IsEmpty)
        {
            charactersFitted = 0;
            linesFilled = 0;
            return SizeF.Empty;
        }

        TextLayoutEngine.LayoutResult result = TextLayoutEngine.Layout(text, font, layoutArea, stringFormat, _dpiY);
        charactersFitted = result.CharactersFitted;
        linesFilled = result.LinesFilled;
        return result.MeasuredSize;
    }

    private static void ValidateCurveSegments(int pointCount, int offset, int numberOfSegments)
    {
        if (pointCount < 2 || offset < 0 || numberOfSegments < 1 || offset + numberOfSegments >= pointCount)
        {
            throw new ArgumentException("Invalid curve offset or number of segments.");
        }
    }

    private static SKPath BuildPiePath(float x, float y, float width, float height, float startAngle, float sweepAngle)
    {
        var rect = SKRect.Create(x, y, width, height);
        var path = new SKPath();
        if (MathF.Abs(sweepAngle) >= 360f)
        {
            path.AddOval(rect);
            return path;
        }
        path.MoveTo(rect.MidX, rect.MidY);
        path.ArcTo(rect, startAngle, sweepAngle, false);
        path.Close();
        return path;
    }

    private static SKPath BuildPolyPath(ReadOnlySpan<Point> points, bool close, FillMode fillMode = FillMode.Alternate)
    {
        var path = new SKPath
        {
            FillType = fillMode == FillMode.Winding ? SKPathFillType.Winding : SKPathFillType.EvenOdd,
        };
        path.MoveTo(points[0].X, points[0].Y);
        for (int i = 1; i < points.Length; i++)
        {
            path.LineTo(points[i].X, points[i].Y);
        }
        if (close)
        {
            path.Close();
        }
        return path;
    }

    private static SKPath BuildPolyPath(ReadOnlySpan<PointF> points, bool close, FillMode fillMode = FillMode.Alternate)
    {
        var path = new SKPath
        {
            FillType = fillMode == FillMode.Winding ? SKPathFillType.Winding : SKPathFillType.EvenOdd,
        };
        path.MoveTo(points[0].X, points[0].Y);
        for (int i = 1; i < points.Length; i++)
        {
            path.LineTo(points[i].X, points[i].Y);
        }
        if (close)
        {
            path.Close();
        }
        return path;
    }

    private bool IsAntialiasEnabled()
        => SmoothingMode is SmoothingMode.AntiAlias or SmoothingMode.HighQuality;

    private bool ShouldApplyHalfPixelShift()
        => IsAntialiasEnabled() && PixelOffsetMode is not (PixelOffsetMode.Half or PixelOffsetMode.HighQuality);

    private bool CanInlineHalfPixelShift(bool ownsPaint)
    {
        if (ownsPaint || !ShouldApplyHalfPixelShift())
        {
            return false;
        }

        EnsureMatrixMetrics();
        return _isPureTranslation;
    }

    private void UpdateMatrixMetrics(SKMatrix m)
    {
        _isPureTranslation = m.ScaleX == 1f && m.ScaleY == 1f && m.SkewX == 0f && m.SkewY == 0f
            && m.Persp0 == 0f && m.Persp1 == 0f && m.Persp2 == 1f;
        _cachedDeviceScale = _isPureTranslation
            ? 1f
            : MathF.Max(
                MathF.Sqrt((m.ScaleX * m.ScaleX) + (m.SkewY * m.SkewY)),
                MathF.Sqrt((m.SkewX * m.SkewX) + (m.ScaleY * m.ScaleY)));
        _matrixDirty = false;
    }

    private void EnsureMatrixMetrics()
    {
        if (_matrixDirty)
        {
            UpdateMatrixMetrics(_canvas.TotalMatrix);
        }
    }

    private bool BeginStrokeTransform()
    {
        if (!ShouldApplyHalfPixelShift())
        {
            return false;
        }

        EnsureMatrixMetrics();
        _canvas.Save();
        if (_isPureTranslation)
        {
            _canvas.Translate(0.5f, 0.5f);
        }
        else
        {
            _canvas.SetMatrix(SKMatrix.CreateTranslation(0.5f, 0.5f).PreConcat(_canvas.TotalMatrix));
        }

        return true;
    }

    private SKPaint AcquireFillPaint(Brush brush, bool isAntialias, out bool ownsPaint)
        => AcquireFillPaint(brush, isAntialias, compensateHalfPixel: false, out ownsPaint);

    private SKPaint AcquireFillPaint(Brush brush, bool isAntialias, bool compensateHalfPixel, out bool ownsPaint)
    {
        if (brush is SolidBrush solidBrush)
        {
            SKColor color = solidBrush.Color.ToSKColor();
            SKPaint? paint = _reusableFillPaint;
            if (paint is null)
            {
                paint = new SKPaint
                {
                    Style = SKPaintStyle.Fill,
                    Color = color,
                    IsAntialias = isAntialias,
                };
                _reusableFillPaint = paint;
                _reusableFillColor = color;
                _reusableFillAntialias = isAntialias;
            }
            else
            {
                if (_reusableFillColor != color)
                {
                    paint.Color = color;
                    _reusableFillColor = color;
                }
                if (_reusableFillAntialias != isAntialias)
                {
                    paint.IsAntialias = isAntialias;
                    _reusableFillAntialias = isAntialias;
                }
            }

            ownsPaint = false;
            return paint;
        }

        SKPaint created = brush switch
        {
            HatchBrush hatchBrush => hatchBrush.CreateSKPaint(compensateHalfPixel),
            TextureBrush textureBrush => textureBrush.CreateSKPaint(compensateHalfPixel),
            _ => brush.CreateSKPaint(),
        };
        created.IsAntialias = isAntialias;
        ownsPaint = true;
        return created;
    }

    private SKPaint AcquireStrokePaint(Pen pen, out bool ownsPaint)
    {
        bool antialias = IsAntialiasEnabled();
        EnsureMatrixMetrics();
        float deviceScale = _cachedDeviceScale;

        if (pen.TryGetReusableStrokeSettings(
                antialias,
                deviceScale,
                out SKColor color,
                out float strokeWidth,
                out SKStrokeCap cap,
                out SKStrokeJoin join,
                out float miterLimit,
                out SKPathEffect? pathEffect))
        {
            SKPaint? paint = _reusableStrokePaint;
            if (paint is null)
            {
                paint = new SKPaint
                {
                    Style = SKPaintStyle.Stroke,
                    Color = color,
                    StrokeWidth = strokeWidth,
                    IsAntialias = antialias,
                    StrokeCap = cap,
                    StrokeJoin = join,
                    StrokeMiter = miterLimit,
                    PathEffect = pathEffect,
                };
                _reusableStrokePaint = paint;
                _reusableStrokeColor = color;
                _reusableStrokeWidth = strokeWidth;
                _reusableStrokeAntialias = antialias;
                _reusableStrokeCap = cap;
                _reusableStrokeJoin = join;
                _reusableStrokeMiter = miterLimit;
                _reusableStrokePathEffect = pathEffect;
            }
            else
            {
                if (_reusableStrokeColor != color)
                {
                    paint.Color = color;
                    _reusableStrokeColor = color;
                }
                if (_reusableStrokeWidth != strokeWidth)
                {
                    paint.StrokeWidth = strokeWidth;
                    _reusableStrokeWidth = strokeWidth;
                }
                if (_reusableStrokeAntialias != antialias)
                {
                    paint.IsAntialias = antialias;
                    _reusableStrokeAntialias = antialias;
                }
                if (_reusableStrokeCap != cap)
                {
                    paint.StrokeCap = cap;
                    _reusableStrokeCap = cap;
                }
                if (_reusableStrokeJoin != join)
                {
                    paint.StrokeJoin = join;
                    _reusableStrokeJoin = join;
                }
                if (_reusableStrokeMiter != miterLimit)
                {
                    paint.StrokeMiter = miterLimit;
                    _reusableStrokeMiter = miterLimit;
                }
                if (!ReferenceEquals(_reusableStrokePathEffect, pathEffect))
                {
                    paint.PathEffect = pathEffect;
                    _reusableStrokePathEffect = pathEffect;
                }
            }

            ownsPaint = false;
            return paint;
        }

        ownsPaint = true;
        return pen.CreateSKPaint(antialias, deviceScale);
    }

    /// <summary>Releases all resources used by this <see cref="Graphics"/>.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _targetImage?.InvalidateCachedImage();
        _reusableFillPaint?.Dispose();
        _reusableFillPaint = null;
        _reusableStrokePaint?.Dispose();
        _reusableStrokePaint = null;
        _reusableStrokePathEffect = null;
        if (_ownsCanvas)
        {
            _canvas.Dispose();
        }
        _ownedSurface?.Dispose();
        GC.SuppressFinalize(this);
    }
}
