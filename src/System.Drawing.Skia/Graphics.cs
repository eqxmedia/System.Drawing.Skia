using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Imaging.Effects;
using System.Drawing.Internals;
using System.Drawing.Text;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing;

/// <summary>
/// Encapsulates a Skia-backed drawing surface.
/// </summary>
public sealed class Graphics : MarshalByRefObject, IDeviceContext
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
    private const float DeviceInfiniteClipBound = 65_536f;
    private const string MinThreePointsMessage = "At least 3 points are required.";

    private struct SavedGraphicsFrame
    {
        public required int StateId { get; init; }
        public required bool IsContainer { get; init; }
        public required bool ClipsMaterialized { get; set; }
        public required SKMatrix TotalMatrix { get; init; }
        public required SKMatrix ContainerRootMatrix { get; init; }
        public required SKMatrix ContainerBaseMatrix { get; init; }
        public required SKPath? ContainerClipPath { get; set; }
        public required SKPath? OwnDeviceClipPath { get; set; }
        public required SmoothingMode SmoothingMode { get; init; }
        public required CompositingMode CompositingMode { get; init; }
        public required CompositingQuality CompositingQuality { get; init; }
        public required InterpolationMode InterpolationMode { get; init; }
        public required PixelOffsetMode PixelOffsetMode { get; init; }
        public required TextRenderingHint TextRenderingHint { get; init; }
        public required int TextContrast { get; init; }
        public required GraphicsUnit PageUnit { get; init; }
        public required float PageScale { get; init; }
        public required Point RenderingOrigin { get; init; }

        public readonly void DisposePaths()
        {
            ContainerClipPath?.Dispose();
            OwnDeviceClipPath?.Dispose();
        }
    }

    private readonly SKSurface? _ownedSurface;
    private readonly Image? _targetImage;
    private readonly SKBitmap? _cachedTargetBitmap;
    private readonly int _cachedTargetWidth;
    private readonly int _cachedTargetHeight;
    private readonly int _cachedTargetRowBytes;
    private readonly SKColorType _cachedTargetColorType;
    private readonly nint _externalHdc;
    private readonly SKCanvas _canvas;
    private readonly bool _ownsCanvas;
    private readonly int _baseSaveCount;
    private readonly float _dpiX;
    private readonly float _dpiY;
    private SKMatrix _containerRootMatrix;
    private SKMatrix _containerBaseMatrix;
    private GraphicsUnit _pageUnit = GraphicsUnit.Display;
    private float _pageScale = 1f;
    private SKPath? _containerClipPath;
    private SKPath? _ownDeviceClipPath;
    private SKRect? _knownOwnDeviceClipRect;
    private SKBitmap? _cachedClipAlphaMask;
    private SKRectI _cachedClipMaskBounds;
    private bool _clipMaskValid;
    private bool _clipMaskAntialias;
    private List<SavedGraphicsFrame>? _stateStack;
    private int _nextStateId;
    private readonly GraphicsPaintCache _paintCache = new();
    private bool _matrixDirty;
    private bool _isPureTranslation;
    private float _cachedDeviceScale;
    private bool _halfPixelShiftActive;
    private bool _rawCanvasExposed;
    private nint _activeHdc;
    private bool _disposed;

    private Graphics(
        SKCanvas canvas,
        bool ownsCanvas,
        SKSurface? ownedSurface = null,
        float dpiX = SkiaExtensions.DefaultDpi,
        float dpiY = SkiaExtensions.DefaultDpi,
        Image? targetImage = null,
        nint externalHdc = 0)
    {
        _ownedSurface = ownedSurface;
        _targetImage = targetImage;
        if (ownedSurface is not null && targetImage?.NativeBitmap is { } tb)
        {
            SKColorType ct = tb.ColorType;
            if (ct is SKColorType.Bgra8888 or SKColorType.Rgba8888 && tb.GetPixels() != IntPtr.Zero)
            {
                _cachedTargetBitmap = tb;
                _cachedTargetWidth = tb.Width;
                _cachedTargetHeight = tb.Height;
                _cachedTargetRowBytes = tb.RowBytes;
                _cachedTargetColorType = ct;
            }
        }

        _externalHdc = externalHdc;
        _canvas = canvas;
        _ownsCanvas = ownsCanvas;
        _baseSaveCount = canvas.SaveCount;
        SKMatrix baseMatrix = canvas.TotalMatrix;
        _containerRootMatrix = baseMatrix;
        _containerBaseMatrix = baseMatrix;
        UpdateMatrixMetrics(baseMatrix);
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

    public GraphicsUnit PageUnit
    {
        get => _pageUnit;
        set
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (value == GraphicsUnit.World)
            {
                throw new ArgumentException("PageUnit cannot be set to GraphicsUnit.World.", nameof(value));
            }

            if (_pageUnit == value)
            {
                return;
            }

            using Matrix world = Transform;
            _pageUnit = value;
            _containerBaseMatrix = ComputeEffectiveContainerBase();
            Transform = world;
        }
    }

    public float PageScale
    {
        get => _pageScale;
        set
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (value <= 0f || float.IsNaN(value) || float.IsInfinity(value))
            {
                throw new ArgumentException("PageScale must be a positive finite number.", nameof(value));
            }

            if (MathF.Abs(_pageScale - value) < 1e-6f)
            {
                return;
            }

            using Matrix world = Transform;
            _pageScale = value;
            _containerBaseMatrix = ComputeEffectiveContainerBase();
            Transform = world;
        }
    }

    public Point RenderingOrigin { get; set; }
    public int TextContrast { get; set; } = 4;

    public Matrix Transform
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ExitHalfPixelShift();
            if (_containerBaseMatrix.TryInvert(out SKMatrix invBase))
            {
                return Matrix.FromSKMatrix(invBase.PreConcat(_canvas.TotalMatrix));
            }

            return Matrix.FromSKMatrix(_canvas.TotalMatrix);
        }
        set
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ArgumentNullException.ThrowIfNull(value);
            ExitHalfPixelShift();
            SKMatrix combined = _containerBaseMatrix.PreConcat(value.ToSKMatrix());
            _canvas.SetMatrix(combined);
            UpdateMatrixMetrics(combined);
        }
    }

    public void ResetTransform()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ExitHalfPixelShift();
        _canvas.SetMatrix(_containerBaseMatrix);
        UpdateMatrixMetrics(_containerBaseMatrix);
    }

    public void MultiplyTransform(Matrix matrix) => MultiplyTransform(matrix, MatrixOrder.Prepend);

    public void MultiplyTransform(Matrix matrix, MatrixOrder order)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(matrix);
        ExitHalfPixelShift();
        if (order == MatrixOrder.Prepend)
        {
            _canvas.Concat(matrix.ToSKMatrix());
            _matrixDirty = true;
            return;
        }

        using Matrix current = Transform;
        current.Multiply(matrix, order);
        Transform = current;
    }

    public void TranslateTransform(float dx, float dy) => TranslateTransform(dx, dy, MatrixOrder.Prepend);

    public void TranslateTransform(float dx, float dy, MatrixOrder order)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ExitHalfPixelShift();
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
        ExitHalfPixelShift();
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
        ExitHalfPixelShift();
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
            ObjectDisposedException.ThrowIf(_disposed, this);
            ExitHalfPixelShift();
            SKMatrix world = _containerBaseMatrix.TryInvert(out SKMatrix invBase)
                ? invBase.PreConcat(_canvas.TotalMatrix)
                : _canvas.TotalMatrix;
            return new Matrix3x2(world.ScaleX, world.SkewY, world.SkewX, world.ScaleY, world.TransX, world.TransY);
        }
        set
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ExitHalfPixelShift();
            var skWorld = new SKMatrix(value.M11, value.M21, value.M31, value.M12, value.M22, value.M32, 0f, 0f, 1f);
            SKMatrix combined = _containerBaseMatrix.PreConcat(skWorld);
            _canvas.SetMatrix(combined);
            UpdateMatrixMetrics(combined);
        }
    }

    public Region Clip
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_ownDeviceClipPath is null)
            {
                return new Region();
            }

            if (_ownDeviceClipPath.IsEmpty)
            {
                return Region.FromSKPath(path: null, takeOwnership: false);
            }

            ExitHalfPixelShift();
            var worldPath = new SKPath(_ownDeviceClipPath);
            SKMatrix total = _canvas.TotalMatrix;
            if (!total.IsIdentity && total.TryInvert(out SKMatrix invTotal))
            {
                worldPath.Transform(invTotal);
            }

            return Region.FromSKPath(worldPath, takeOwnership: true);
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
            if (_ownDeviceClipPath is null)
            {
                return new RectangleF(-Region.InfiniteBound, -Region.InfiniteBound, Region.InfiniteBound * 2f, Region.InfiniteBound * 2f);
            }

            if (_ownDeviceClipPath.IsEmpty)
            {
                return RectangleF.Empty;
            }

            using Region clip = Clip;
            return clip.GetBounds(this);
        }
    }

    public RectangleF VisibleClipBounds
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ExitHalfPixelShift();
            if (_canvas.IsClipEmpty)
            {
                return RectangleF.Empty;
            }

            SKRect b = _canvas.LocalClipBounds;
            return new RectangleF(b.Left, b.Top, b.Width, b.Height);
        }
    }

    public bool IsClipEmpty
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _ownDeviceClipPath is not null && _ownDeviceClipPath.IsEmpty;
        }
    }

    public bool IsVisibleClipEmpty
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ExitHalfPixelShift();
            return _canvas.IsClipEmpty;
        }
    }

    public IntPtr GetHdc()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_activeHdc != 0)
        {
            throw new InvalidOperationException("Device context handle is already in use; call ReleaseHdc before calling GetHdc again.");
        }

        ExitHalfPixelShift();
        _canvas.Flush();
        _activeHdc = GdiHandleInterop.AcquireHdc(_canvas, _ownedSurface, _targetImage, _dpiX, _dpiY);
        return _activeHdc;
    }

    public void ReleaseHdc()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_activeHdc == 0)
        {
            throw new InvalidOperationException("No active device context handle to release.");
        }

        nint hdc = _activeHdc;
        _activeHdc = 0;
        GdiHandleInterop.ReleaseHdc(hdc);
    }

    public void ReleaseHdc(IntPtr hdc)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ReleaseHdcInternal(hdc);
    }

    public void Flush()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ExitHalfPixelShift();
        _canvas.Flush();
        if (_externalHdc != 0 && _ownedSurface is not null)
        {
            GdiHandleInterop.BlitSurfaceToHdc(_ownedSurface, _externalHdc);
        }

        if (_targetImage is Metafile mf)
        {
            mf.FlushRecordingIfNeeded();
        }
    }

    public void Flush(FlushIntention intention) => Flush();

    public GraphicsState Save()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        int id = PushStateFrame(isContainer: false);
        return new GraphicsState(id);
    }

    public void Restore(GraphicsState gstate)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(gstate);
        PopStateFrame(gstate.NativeState, expectContainer: false);
    }

    public GraphicsContainer BeginContainer()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        int id = PushContainerFrame(SKMatrix.Identity);
        return new GraphicsContainer(id);
    }

    public GraphicsContainer BeginContainer(RectangleF dstrect, RectangleF srcrect, GraphicsUnit unit)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SKMatrix containerMapping = SKMatrix.Identity;
        if (srcrect.Width != 0f && srcrect.Height != 0f)
        {
            float unitScaleX = GetUnitToDeviceScale(unit, _dpiX);
            float unitScaleY = GetUnitToDeviceScale(unit, _dpiY);
            float sx = (dstrect.Width / srcrect.Width) * unitScaleX;
            float sy = (dstrect.Height / srcrect.Height) * unitScaleY;
            containerMapping = SKMatrix.CreateTranslation(dstrect.X, dstrect.Y)
                .PreConcat(SKMatrix.CreateScale(sx, sy))
                .PreConcat(SKMatrix.CreateTranslation(-srcrect.X, -srcrect.Y));
        }

        int id = PushContainerFrame(containerMapping);
        return new GraphicsContainer(id);
    }

    public GraphicsContainer BeginContainer(Rectangle dstrect, Rectangle srcrect, GraphicsUnit unit)
        => BeginContainer((RectangleF)dstrect, (RectangleF)srcrect, unit);

    public void EndContainer(GraphicsContainer container)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(container);
        PopStateFrame(container.NativeGraphicsContainer, expectContainer: true);
    }

    public void SetClip(Region region, CombineMode combineMode)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(region);
        if (region.IsInfiniteRegion)
        {
            ApplyDeviceClipPath(devNew: null, isNewInfinite: true, combineMode);
            return;
        }

        if (region.IsEmptyRegion || region.InternalPath is null)
        {
            ApplyDeviceClipPath(devNew: null, isNewInfinite: false, combineMode);
            return;
        }

        if (region.KnownAxisAlignedRect is { } fastRect && combineMode is CombineMode.Replace or CombineMode.Intersect)
        {
            SetClip(new RectangleF(fastRect.Left, fastRect.Top, fastRect.Width, fastRect.Height), combineMode);
            return;
        }

        SKPath devPath = TransformWorldPathToDevice(region.InternalPath);
        ApplyDeviceClipPath(devPath, isNewInfinite: false, combineMode);
    }

    public void SetClip(Rectangle rect) => SetClip((RectangleF)rect, CombineMode.Replace);

    public void SetClip(RectangleF rect) => SetClip(rect, CombineMode.Replace);

    public void SetClip(GraphicsPath path) => SetClip(path, CombineMode.Replace);

    public void SetClip(GraphicsPath path, CombineMode combineMode)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(path);
        SKPath skPath = path.GetSKPath();
        if (skPath.IsEmpty)
        {
            ApplyDeviceClipPath(devNew: null, isNewInfinite: false, combineMode);
            return;
        }

        SKPath devPath = TransformWorldPathToDevice(skPath);
        ApplyDeviceClipPath(devPath, isNewInfinite: false, combineMode);
    }

    public void SetClip(Graphics g) => SetClip(g, CombineMode.Replace);

    public void SetClip(Graphics g, CombineMode combineMode)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(g);
        using Region clip = g.Clip;
        SetClip(clip, combineMode);
    }

    public void SetClip(Rectangle rect, CombineMode combineMode)
        => SetClip((RectangleF)rect, combineMode);

    public void SetClip(RectangleF rect, CombineMode combineMode)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ExitHalfPixelShift();
        if (rect.Width <= 0f || rect.Height <= 0f)
        {
            ApplyDeviceClipPath(devNew: null, isNewInfinite: false, combineMode);
            return;
        }

        SKMatrix total = _canvas.TotalMatrix;
        if (combineMode is CombineMode.Replace or CombineMode.Intersect
            && TryMapAxisAlignedRect(rect.ToSKRect(), total, out SKRect devRect)
            && TryApplyFastDeviceRectClip(devRect, combineMode, total))
        {
            return;
        }

        var worldRectPath = new SKPath { FillType = SKPathFillType.EvenOdd };
        worldRectPath.AddRect(rect.ToSKRect());
        if (!total.IsIdentity)
        {
            worldRectPath.Transform(total);
        }

        ApplyDeviceClipPath(worldRectPath, isNewInfinite: false, combineMode);
    }

    private static bool TryMapAxisAlignedRect(SKRect rect, SKMatrix m, out SKRect mapped)
    {
        const float Eps = 1e-6f;
        if (MathF.Abs(m.SkewX) >= Eps || MathF.Abs(m.SkewY) >= Eps
            || MathF.Abs(m.Persp0) >= Eps || MathF.Abs(m.Persp1) >= Eps || MathF.Abs(m.Persp2 - 1f) >= Eps)
        {
            mapped = default;
            return false;
        }

        float x0 = (rect.Left * m.ScaleX) + m.TransX;
        float x1 = (rect.Right * m.ScaleX) + m.TransX;
        float y0 = (rect.Top * m.ScaleY) + m.TransY;
        float y1 = (rect.Bottom * m.ScaleY) + m.TransY;
        mapped = new SKRect(MathF.Min(x0, x1), MathF.Min(y0, y1), MathF.Max(x0, x1), MathF.Max(y0, y1));
        return true;
    }

    private bool TryApplyFastDeviceRectClip(SKRect devRect, CombineMode combineMode, SKMatrix totalMatrix)
    {
        if (combineMode == CombineMode.Intersect && _ownDeviceClipPath is not null)
        {
            if (_ownDeviceClipPath.IsEmpty)
            {
                return true;
            }

            if (_knownOwnDeviceClipRect is not { } curRect)
            {
                return false;
            }

            var intersected = SKRect.Intersect(curRect, devRect);
            AssignOwnDeviceRectClip(intersected, totalMatrix);
            return true;
        }

        AssignOwnDeviceRectClip(devRect, totalMatrix);
        return true;
    }

    private void AssignOwnDeviceRectClip(SKRect devRect, SKMatrix totalMatrix)
    {
        EnsureStackClipsDetached();
        if (devRect.Width <= 0f || devRect.Height <= 0f)
        {
            SetOwnClipEmpty();
            _knownOwnDeviceClipRect = null;
        }
        else
        {
            if (_ownDeviceClipPath is null)
            {
                _ownDeviceClipPath = new SKPath { FillType = SKPathFillType.EvenOdd };
            }
            else
            {
                _ownDeviceClipPath.Reset();
            }

            _ownDeviceClipPath.AddRect(devRect);
            _knownOwnDeviceClipRect = devRect;
        }

        SyncCanvasClipAndMatrix(totalMatrix);
    }

    /// <summary>Resets the clip region of this <see cref="Graphics"/> to an infinite region.</summary>
    public void ResetClip()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_ownDeviceClipPath is null)
        {
            return;
        }

        ExitHalfPixelShift();
        EnsureStackClipsDetached();
        _ownDeviceClipPath.Dispose();
        _ownDeviceClipPath = null;
        _knownOwnDeviceClipRect = null;
        SyncCanvasClipAndMatrix(_canvas.TotalMatrix);
    }

    /// <summary>Updates the clip region of this <see cref="Graphics"/> to exclude the area specified by a <see cref="Rectangle"/>.</summary>
    public void ExcludeClip(Rectangle rect) => SetClip((RectangleF)rect, CombineMode.Exclude);

    /// <summary>Updates the clip region of this <see cref="Graphics"/> to exclude the area specified by a <see cref="Region"/>.</summary>
    public void ExcludeClip(Region region) => SetClip(region, CombineMode.Exclude);

    /// <summary>Updates the clip region of this <see cref="Graphics"/> to the intersection of the current clip region and the specified <see cref="Rectangle"/>.</summary>
    public void IntersectClip(Rectangle rect) => SetClip((RectangleF)rect, CombineMode.Intersect);

    /// <summary>Updates the clip region of this <see cref="Graphics"/> to the intersection of the current clip region and the specified <see cref="RectangleF"/>.</summary>
    public void IntersectClip(RectangleF rect) => SetClip(rect, CombineMode.Intersect);

    /// <summary>Updates the clip region of this <see cref="Graphics"/> to the intersection of the current clip region and the specified <see cref="Region"/>.</summary>
    public void IntersectClip(Region region) => SetClip(region, CombineMode.Intersect);

    /// <summary>Translates the clipping region of this <see cref="Graphics"/> by the specified amounts.</summary>
    public void TranslateClip(float dx, float dy)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_ownDeviceClipPath is null || _ownDeviceClipPath.IsEmpty || (dx == 0f && dy == 0f))
        {
            return;
        }

        ExitHalfPixelShift();
        EnsureStackClipsDetached();
        SKMatrix m = _canvas.TotalMatrix;
        float devDx = (m.ScaleX * dx) + (m.SkewX * dy);
        float devDy = (m.SkewY * dx) + (m.ScaleY * dy);
        _ownDeviceClipPath.Offset(devDx, devDy);
        if (_knownOwnDeviceClipRect is { } r)
        {
            _knownOwnDeviceClipRect = new SKRect(r.Left + devDx, r.Top + devDy, r.Right + devDx, r.Bottom + devDy);
        }

        SyncCanvasClipAndMatrix(m);
    }

    /// <summary>Translates the clipping region of this <see cref="Graphics"/> by the specified amounts.</summary>
    public void TranslateClip(int dx, int dy) => TranslateClip((float)dx, dy);

    public bool IsVisible(int x, int y) => IsVisible((float)x, y);

    public bool IsVisible(Point point) => IsVisible((float)point.X, point.Y);

    public bool IsVisible(float x, float y)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ExitHalfPixelShift();
        return !_canvas.IsClipEmpty && _canvas.LocalClipBounds.Contains(x, y);
    }

    public bool IsVisible(PointF point) => IsVisible(point.X, point.Y);

    public bool IsVisible(int x, int y, int width, int height) => IsVisible(new RectangleF(x, y, width, height));

    public bool IsVisible(Rectangle rect) => IsVisible((RectangleF)rect);

    public bool IsVisible(float x, float y, float width, float height) => IsVisible(new RectangleF(x, y, width, height));

    public bool IsVisible(RectangleF rect)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ExitHalfPixelShift();
        return !_canvas.IsClipEmpty && _canvas.LocalClipBounds.IntersectsWith(rect.ToSKRect());
    }

    /// <summary>Gets the nearest color to the specified <see cref="Color"/> structure.</summary>
    public Color GetNearestColor(Color color)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return color;
    }

    /// <summary>Performs a bit-block transfer of color data, corresponding to a rectangle of pixels, from the screen to the drawing surface of the <see cref="Graphics"/>.</summary>
    public void CopyFromScreen(Point upperLeftSource, Point upperLeftDestination, Size blockRegionSize)
        => CopyFromScreen(upperLeftSource.X, upperLeftSource.Y, upperLeftDestination.X, upperLeftDestination.Y, blockRegionSize, CopyPixelOperation.SourceCopy);

    /// <summary>Performs a bit-block transfer of color data, corresponding to a rectangle of pixels, from the screen to the drawing surface of the <see cref="Graphics"/>.</summary>
    public void CopyFromScreen(int sourceX, int sourceY, int destinationX, int destinationY, Size blockRegionSize)
        => CopyFromScreen(sourceX, sourceY, destinationX, destinationY, blockRegionSize, CopyPixelOperation.SourceCopy);

    /// <summary>Performs a bit-block transfer of color data, corresponding to a rectangle of pixels, from the screen to the drawing surface of the <see cref="Graphics"/>.</summary>
    public void CopyFromScreen(Point upperLeftSource, Point upperLeftDestination, Size blockRegionSize, CopyPixelOperation copyPixelOperation)
        => CopyFromScreen(upperLeftSource.X, upperLeftSource.Y, upperLeftDestination.X, upperLeftDestination.Y, blockRegionSize, copyPixelOperation);

    /// <summary>Performs a bit-block transfer of color data, corresponding to a rectangle of pixels, from the screen to the drawing surface of the <see cref="Graphics"/>.</summary>
    public void CopyFromScreen(int sourceX, int sourceY, int destinationX, int destinationY, Size blockRegionSize, CopyPixelOperation copyPixelOperation)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (blockRegionSize.Width <= 0 || blockRegionSize.Height <= 0)
        {
            return;
        }

        ExitHalfPixelShift();
        using SKBitmap captured = ScreenCapture.Capture(sourceX, sourceY, blockRegionSize.Width, blockRegionSize.Height, copyPixelOperation);
        _canvas.DrawBitmap(captured, destinationX, destinationY);
    }

    /// <summary>Gets the cumulative world transform and clipping region for this <see cref="Graphics"/>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [Obsolete("Use the Graphics.GetContextInfo overloads that accept arguments for better performance and fewer allocations.")]
    public object GetContextInfo()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return new object[] { Clip, Transform };
    }

    /// <summary>Gets the cumulative world transform offset for this <see cref="Graphics"/>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void GetContextInfo(out PointF offset)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ExitHalfPixelShift();
        SKMatrix m = _canvas.TotalMatrix;
        offset = new PointF(m.TransX, m.TransY);
    }

    /// <summary>Gets the cumulative world transform offset and clipping region for this <see cref="Graphics"/>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void GetContextInfo(out PointF offset, out Region? clip)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ExitHalfPixelShift();
        SKMatrix m = _canvas.TotalMatrix;
        offset = new PointF(m.TransX, m.TransY);
        clip = _canvas.IsClipEmpty ? null : Clip;
    }

    private static float GetUnitToDeviceScale(GraphicsUnit unit, float dpi) => unit switch
    {
        GraphicsUnit.Point => dpi / 72f,
        GraphicsUnit.Inch => dpi,
        GraphicsUnit.Document => dpi / 300f,
        GraphicsUnit.Millimeter => dpi / 25.4f,
        _ => 1f,
    };

    private static SKPath CreateDeviceInfinitePath()
    {
        var path = new SKPath { FillType = SKPathFillType.EvenOdd };
        path.AddRect(new SKRect(-DeviceInfiniteClipBound, -DeviceInfiniteClipBound, DeviceInfiniteClipBound, DeviceInfiniteClipBound));
        return path;
    }

    private SKPath TransformWorldPathToDevice(SKPath worldPath)
    {
        ExitHalfPixelShift();
        var devPath = new SKPath(worldPath);
        SKMatrix total = _canvas.TotalMatrix;
        if (!total.IsIdentity)
        {
            devPath.Transform(total);
        }

        return devPath;
    }

    private void SetOwnClipEmpty()
    {
        if (_ownDeviceClipPath is null)
        {
            _ownDeviceClipPath = new SKPath();
        }
        else
        {
            _ownDeviceClipPath.Reset();
        }
    }

    private void CombineOwnClipWith(SKPath other, SKPathOp op)
    {
        SKPath? combined = _ownDeviceClipPath!.Op(other, op);
        if (combined is null)
        {
            return;
        }

        _ownDeviceClipPath.Dispose();
        _ownDeviceClipPath = combined;
    }

    private void ApplyDeviceClipPath(SKPath? devNew, bool isNewInfinite, CombineMode combineMode)
    {
        ExitHalfPixelShift();
        EnsureStackClipsDetached();
        _knownOwnDeviceClipRect = null;
        bool isNewEmpty = !isNewInfinite && (devNew is null || devNew.IsEmpty);
        bool isCurInfinite = _ownDeviceClipPath is null;
        bool isCurEmpty = !isCurInfinite && _ownDeviceClipPath!.IsEmpty;

        bool changed = combineMode switch
        {
            CombineMode.Replace => ApplyClipReplace(devNew, isNewInfinite, isNewEmpty),
            CombineMode.Intersect => ApplyClipIntersect(devNew, isNewInfinite, isNewEmpty, isCurInfinite, isCurEmpty),
            CombineMode.Union => ApplyClipUnion(devNew, isNewInfinite, isNewEmpty, isCurInfinite, isCurEmpty),
            CombineMode.Exclude => ApplyClipExclude(devNew, isNewInfinite, isNewEmpty, isCurInfinite, isCurEmpty),
            CombineMode.Complement => ApplyClipComplement(devNew, isNewInfinite, isNewEmpty, isCurInfinite, isCurEmpty),
            CombineMode.Xor => ApplyClipXor(devNew, isNewInfinite, isNewEmpty, isCurInfinite, isCurEmpty),
            _ => true,
        };

        if (changed)
        {
            SyncCanvasClipAndMatrix(_canvas.TotalMatrix);
        }
    }

    private bool ApplyClipReplace(SKPath? devNew, bool isNewInfinite, bool isNewEmpty)
    {
        if (isNewInfinite)
        {
            devNew?.Dispose();
            if (_ownDeviceClipPath is null)
            {
                return false;
            }

            _ownDeviceClipPath.Dispose();
            _ownDeviceClipPath = null;
            return true;
        }

        if (isNewEmpty)
        {
            devNew?.Dispose();
            SetOwnClipEmpty();
            return true;
        }

        _ownDeviceClipPath?.Dispose();
        _ownDeviceClipPath = devNew;
        return true;
    }

    private bool ApplyClipIntersect(SKPath? devNew, bool isNewInfinite, bool isNewEmpty, bool isCurInfinite, bool isCurEmpty)
    {
        if (isNewInfinite)
        {
            devNew?.Dispose();
            return false;
        }

        if (isNewEmpty)
        {
            devNew?.Dispose();
            SetOwnClipEmpty();
            return true;
        }

        if (isCurInfinite)
        {
            _ownDeviceClipPath = devNew;
            return true;
        }

        if (isCurEmpty)
        {
            devNew!.Dispose();
            return false;
        }

        CombineOwnClipWith(devNew!, SKPathOp.Intersect);
        devNew!.Dispose();
        return true;
    }

    private bool ApplyClipUnion(SKPath? devNew, bool isNewInfinite, bool isNewEmpty, bool isCurInfinite, bool isCurEmpty)
    {
        if (isCurInfinite || isNewEmpty)
        {
            devNew?.Dispose();
            return false;
        }

        if (isNewInfinite)
        {
            devNew?.Dispose();
            _ownDeviceClipPath!.Dispose();
            _ownDeviceClipPath = null;
            return true;
        }

        if (isCurEmpty)
        {
            _ownDeviceClipPath!.Dispose();
            _ownDeviceClipPath = devNew;
            return true;
        }

        CombineOwnClipWith(devNew!, SKPathOp.Union);
        devNew!.Dispose();
        return true;
    }

    private bool ApplyClipExclude(SKPath? devNew, bool isNewInfinite, bool isNewEmpty, bool isCurInfinite, bool isCurEmpty)
    {
        if (isNewEmpty || isCurEmpty)
        {
            devNew?.Dispose();
            return false;
        }

        if (isNewInfinite)
        {
            devNew?.Dispose();
            SetOwnClipEmpty();
            return true;
        }

        if (isCurInfinite)
        {
            _ownDeviceClipPath = CreateDeviceInfinitePath();
        }

        CombineOwnClipWith(devNew!, SKPathOp.Difference);
        devNew!.Dispose();
        return true;
    }

    private bool ApplyClipComplement(SKPath? devNew, bool isNewInfinite, bool isNewEmpty, bool isCurInfinite, bool isCurEmpty)
    {
        if (isCurInfinite || isNewEmpty)
        {
            devNew?.Dispose();
            SetOwnClipEmpty();
            return true;
        }

        if (isCurEmpty)
        {
            ReplaceEmptyOwnClip(devNew, isNewInfinite);
            return true;
        }

        if (isNewInfinite)
        {
            devNew?.Dispose();
            using SKPath infDev = CreateDeviceInfinitePath();
            CombineOwnClipWith(infDev, SKPathOp.ReverseDifference);
            return true;
        }

        CombineOwnClipWith(devNew!, SKPathOp.ReverseDifference);
        devNew!.Dispose();
        return true;
    }

    private bool ApplyClipXor(SKPath? devNew, bool isNewInfinite, bool isNewEmpty, bool isCurInfinite, bool isCurEmpty)
    {
        if (isNewEmpty)
        {
            devNew?.Dispose();
            return false;
        }

        if (isCurEmpty)
        {
            ReplaceEmptyOwnClip(devNew, isNewInfinite);
            return true;
        }

        if (isCurInfinite && isNewInfinite)
        {
            devNew?.Dispose();
            SetOwnClipEmpty();
            return true;
        }

        if (isCurInfinite)
        {
            _ownDeviceClipPath = CreateDeviceInfinitePath();
        }

        if (isNewInfinite)
        {
            devNew?.Dispose();
            using SKPath infDev = CreateDeviceInfinitePath();
            CombineOwnClipWith(infDev, SKPathOp.Xor);
            return true;
        }

        CombineOwnClipWith(devNew!, SKPathOp.Xor);
        devNew!.Dispose();
        return true;
    }

    private void ReplaceEmptyOwnClip(SKPath? devNew, bool isNewInfinite)
    {
        _ownDeviceClipPath!.Dispose();
        if (isNewInfinite)
        {
            devNew?.Dispose();
            _ownDeviceClipPath = null;
        }
        else
        {
            _ownDeviceClipPath = devNew;
        }
    }

    private SKPath? CloneEffectiveDeviceClipPath()
    {
        if (_containerClipPath is null && _ownDeviceClipPath is null)
        {
            return null;
        }

        if (_containerClipPath is null)
        {
            return new SKPath(_ownDeviceClipPath!);
        }

        if (_ownDeviceClipPath is null)
        {
            return new SKPath(_containerClipPath);
        }

        if (_containerClipPath.IsEmpty || _ownDeviceClipPath.IsEmpty)
        {
            return new SKPath();
        }

        return _containerClipPath.Op(_ownDeviceClipPath, SKPathOp.Intersect) ?? new SKPath(_ownDeviceClipPath);
    }

    private void SyncCanvasClipAndMatrix(SKMatrix targetTotalMatrix)
    {
        _halfPixelShiftActive = false;
        _clipMaskValid = false;
        if (_canvas.SaveCount > _baseSaveCount)
        {
            _canvas.RestoreToCount(_baseSaveCount);
        }

        if (_containerClipPath is not null || _ownDeviceClipPath is not null)
        {
            _canvas.Save();
            _canvas.ResetMatrix();
            ApplySingleDeviceClipToCanvas(_containerClipPath, knownRect: null);
            ApplySingleDeviceClipToCanvas(_ownDeviceClipPath, _knownOwnDeviceClipRect);
        }

        _canvas.SetMatrix(targetTotalMatrix);
        UpdateMatrixMetrics(targetTotalMatrix);
    }

    private void ApplySingleDeviceClipToCanvas(SKPath? deviceClip, SKRect? knownRect)
    {
        if (deviceClip is null)
        {
            return;
        }

        if (knownRect is { } fastRect)
        {
            _canvas.ClipRect(fastRect, SKClipOperation.Intersect, antialias: false);
            return;
        }

        if (deviceClip.IsEmpty)
        {
            _canvas.ClipRect(SKRect.Empty, SKClipOperation.Intersect, antialias: false);
            return;
        }

        if (Region.TryExtractAxisAlignedRect(deviceClip, out SKRect rect))
        {
            _canvas.ClipRect(rect, SKClipOperation.Intersect, antialias: false);
            return;
        }

        _canvas.ClipPath(deviceClip, SKClipOperation.Intersect, antialias: IsAntialiasEnabled());
    }

    private void EnsureStackClipsDetached()
    {
        if (_stateStack is not { Count: > 0 } stack)
        {
            return;
        }

        for (int i = 0; i < stack.Count; i++)
        {
            SavedGraphicsFrame frame = stack[i];
            if (!frame.ClipsMaterialized)
            {
                frame.ContainerClipPath = _containerClipPath is not null ? new SKPath(_containerClipPath) : null;
                frame.OwnDeviceClipPath = _ownDeviceClipPath is not null ? new SKPath(_ownDeviceClipPath) : null;
                frame.ClipsMaterialized = true;
                stack[i] = frame;
            }
        }
    }

    private int PushStateFrame(bool isContainer)
    {
        ExitHalfPixelShift();
        int id = ++_nextStateId;
        (_stateStack ??= []).Add(new SavedGraphicsFrame
        {
            StateId = id,
            IsContainer = isContainer,
            ClipsMaterialized = isContainer,
            TotalMatrix = _canvas.TotalMatrix,
            ContainerRootMatrix = _containerRootMatrix,
            ContainerBaseMatrix = _containerBaseMatrix,
            ContainerClipPath = isContainer && _containerClipPath is not null ? new SKPath(_containerClipPath) : null,
            OwnDeviceClipPath = isContainer && _ownDeviceClipPath is not null ? new SKPath(_ownDeviceClipPath) : null,
            SmoothingMode = SmoothingMode,
            CompositingMode = CompositingMode,
            CompositingQuality = CompositingQuality,
            InterpolationMode = InterpolationMode,
            PixelOffsetMode = PixelOffsetMode,
            TextRenderingHint = TextRenderingHint,
            TextContrast = TextContrast,
            PageUnit = _pageUnit,
            PageScale = _pageScale,
            RenderingOrigin = RenderingOrigin,
        });
        return id;
    }

    private int PushContainerFrame(SKMatrix relativeMapping)
    {
        ExitHalfPixelShift();
        EnsureStackClipsDetached();
        int id = PushStateFrame(isContainer: true);
        SKPath? effectiveClip = CloneEffectiveDeviceClipPath();
        _containerClipPath?.Dispose();
        _containerClipPath = effectiveClip;
        _ownDeviceClipPath?.Dispose();
        _ownDeviceClipPath = null;
        _knownOwnDeviceClipRect = null;

        SKMatrix newBase = _canvas.TotalMatrix.PreConcat(relativeMapping);
        _containerRootMatrix = newBase;
        _pageUnit = GraphicsUnit.Display;
        _pageScale = 1f;
        _containerBaseMatrix = newBase;
        SyncCanvasClipAndMatrix(newBase);
        return id;
    }

    private void PopStateFrame(int targetStateId, bool expectContainer)
    {
        ExitHalfPixelShift();
        if (_stateStack is not { Count: > 0 } stack)
        {
            return;
        }

        int targetIndex = -1;
        for (int i = stack.Count - 1; i >= 0; i--)
        {
            if (stack[i].StateId == targetStateId && stack[i].IsContainer == expectContainer)
            {
                targetIndex = i;
                break;
            }
        }

        if (targetIndex < 0)
        {
            return;
        }

        for (int i = stack.Count - 1; i > targetIndex; i--)
        {
            stack[i].DisposePaths();
        }

        SavedGraphicsFrame restored = stack[targetIndex];
        stack.RemoveRange(targetIndex, stack.Count - targetIndex);

        _containerRootMatrix = restored.ContainerRootMatrix;
        _containerBaseMatrix = restored.ContainerBaseMatrix;
        SmoothingMode = restored.SmoothingMode;
        CompositingMode = restored.CompositingMode;
        CompositingQuality = restored.CompositingQuality;
        InterpolationMode = restored.InterpolationMode;
        PixelOffsetMode = restored.PixelOffsetMode;
        TextRenderingHint = restored.TextRenderingHint;
        TextContrast = restored.TextContrast;
        _pageUnit = restored.PageUnit;
        _pageScale = restored.PageScale;
        RenderingOrigin = restored.RenderingOrigin;

        if (!restored.ClipsMaterialized)
        {
            _canvas.SetMatrix(restored.TotalMatrix);
            UpdateMatrixMetrics(restored.TotalMatrix);
            return;
        }

        EnsureStackClipsDetached();
        _containerClipPath?.Dispose();
        _containerClipPath = restored.ContainerClipPath;
        _ownDeviceClipPath?.Dispose();
        _ownDeviceClipPath = restored.OwnDeviceClipPath;
        _knownOwnDeviceClipRect = null;
        SyncCanvasClipAndMatrix(restored.TotalMatrix);
    }

    private (float ScaleX, float ScaleY) GetPageToDeviceScale()
    {
        if (_pageUnit is GraphicsUnit.Display or GraphicsUnit.World)
        {
            return (1f, 1f);
        }

        return (GetUnitToDeviceScale(_pageUnit, _dpiX) * _pageScale, GetUnitToDeviceScale(_pageUnit, _dpiY) * _pageScale);
    }

    private SizeF GetPhysicalImageWorldSize(Image image, float srcPixelWidth, float srcPixelHeight)
    {
        float imgDpiX = image.HorizontalResolution > 0f ? image.HorizontalResolution : _dpiX;
        float imgDpiY = image.VerticalResolution > 0f ? image.VerticalResolution : _dpiY;
        (float pageScaleX, float pageScaleY) = GetPageToDeviceScale();
        return new SizeF(
            srcPixelWidth * (_dpiX / imgDpiX) / pageScaleX,
            srcPixelHeight * (_dpiY / imgDpiY) / pageScaleY);
    }

    private SKMatrix ComputeEffectiveContainerBase()
    {
        (float sx, float sy) = GetPageToDeviceScale();
        if (MathF.Abs(sx - 1f) < 1e-6f && MathF.Abs(sy - 1f) < 1e-6f)
        {
            return _containerRootMatrix;
        }

        return _containerRootMatrix.PreConcat(SKMatrix.CreateScale(sx, sy));
    }

    public void DrawPath(Pen pen, GraphicsPath path)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(pen);
        ArgumentNullException.ThrowIfNull(path);
        EnsureHalfPixelShift();
        SKPaint paint = AcquireStrokePaint(pen, out bool ownsPaint);
        try
        {
            _canvas.DrawPath(path.GetSKPath(), paint);
        }
        finally
        {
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
        bool shifted = EnsureHalfPixelShift();
        SKPaint paint = AcquireFillPaint(brush, IsAntialiasEnabled(), shifted, out bool ownsPaint);
        try
        {
            _canvas.DrawPath(path.GetSKPath(), paint);
        }
        finally
        {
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
        if (region.IsEmptyRegion)
        {
            return;
        }

        ExitHalfPixelShift();
        SKPaint paint = AcquireFillPaint(brush, isAntialias: false, out bool ownsPaint);
        try
        {
            if (region.IsInfiniteRegion)
            {
                _canvas.DrawPaint(paint);
            }
            else if (region.InternalPath is { } regionPath)
            {
                _canvas.DrawPath(regionPath, paint);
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
        SizeF destSize = GetPhysicalImageWorldSize(image, image.Width, image.Height);
        DrawImage(image, new RectangleF(x, y, destSize.Width, destSize.Height));
    }

    public void DrawImage(Image image, int x, int y) => DrawImage(image, (float)x, y);
    public void DrawImage(Image image, Point point) => DrawImage(image, (float)point.X, point.Y);
    public void DrawImage(Image image, PointF point) => DrawImage(image, point.X, point.Y);

    public void DrawImage(Image image, RectangleF rect)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(image);
        ExitHalfPixelShift();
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

        var dest = rect.ToSKRect();
        if (CompositingMode == CompositingMode.SourceOver
            && IsGammaCompositingEnabled()
            && image.NativeBitmap is { } fastBmp
            && !image.IsBitmapGuaranteedOpaque()
            && TryFastGammaBlitRect(fastBmp, new SKRect(0f, 0f, fastBmp.Width, fastBmp.Height), dest, opacityByte: 255))
        {
            return;
        }

        if (image.GetCachedSKImage() is { } skImg)
        {
            SKPaint? blitPaint = GetSimpleBlitPaint(image, skImg);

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

    public void DrawImage(Image image, Rectangle rect) => DrawImage(image, (RectangleF)rect);
    public void DrawImage(Image image, float x, float y, float width, float height) => DrawImage(image, new RectangleF(x, y, width, height));
    public void DrawImage(Image image, int x, int y, int width, int height) => DrawImage(image, new RectangleF(x, y, width, height));

    public void DrawImage(Image image, Rectangle destRect, Rectangle srcRect, GraphicsUnit srcUnit)
        => DrawImage(image, destRect, (float)srcRect.X, srcRect.Y, srcRect.Width, srcRect.Height, srcUnit, null);

    public void DrawImage(Image image, RectangleF destRect, RectangleF srcRect, GraphicsUnit srcUnit)
        => DrawImage(image, destRect, srcRect.X, srcRect.Y, srcRect.Width, srcRect.Height, srcUnit, null);

    public void DrawImage(Image image, Rectangle destRect, int srcX, int srcY, int srcWidth, int srcHeight, GraphicsUnit srcUnit)
        => DrawImage(image, destRect, (float)srcX, srcY, srcWidth, srcHeight, srcUnit, null);

    public void DrawImage(
        Image image,
        Rectangle destRect,
        int srcX,
        int srcY,
        int srcWidth,
        int srcHeight,
        GraphicsUnit srcUnit,
        ImageAttributes? imageAttr)
        => DrawImage(image, (RectangleF)destRect, srcX, srcY, srcWidth, srcHeight, srcUnit, imageAttr);

    public void DrawImage(
        Image image,
        Rectangle destRect,
        float srcX,
        float srcY,
        float srcWidth,
        float srcHeight,
        GraphicsUnit srcUnit,
        ImageAttributes? imageAttr)
        => DrawImage(image, (RectangleF)destRect, srcX, srcY, srcWidth, srcHeight, srcUnit, imageAttr);

    private readonly struct ImageBlitOptions
    {
        public required SKRect SrcRect { get; init; }
        public required SKRect DstRect { get; init; }
        public required SKSamplingOptions Sampling { get; init; }
        public required SKColorFilter? ColorFilter { get; init; }
        public required bool IsSourceCopy { get; init; }
        public required SKBlender? GammaBlender { get; init; }
    }

    private SKPaint? GetSimpleBlitPaint(Image image, SKImage skImg)
    {
        if (CompositingMode == CompositingMode.SourceCopy)
        {
            return s_sourceCopyPaint;
        }

        return skImg.AlphaType != SKAlphaType.Opaque && !image.IsCachedImageOpaque && IsGammaCompositingEnabled()
            ? GammaCompositingHelper.BlitPaint
            : null;
    }

    public void DrawImage(
        Image image,
        RectangleF destRect,
        float srcX,
        float srcY,
        float srcWidth,
        float srcHeight,
        GraphicsUnit srcUnit,
        ImageAttributes? imageAttr)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(image);
        ExitHalfPixelShift();
        if (image.NativePicture is { } pic && image.NativeBitmap is null)
        {
            DrawPictureSubRect(pic, destRect, srcX, srcY, srcWidth, srcHeight);
            return;
        }

        if (image.NativeBitmap is not { } bmp)
        {
            return;
        }

        float unitScaleX = GetUnitToDeviceScale(srcUnit, image.HorizontalResolution);
        float unitScaleY = GetUnitToDeviceScale(srcUnit, image.VerticalResolution);
        var srcRect = new SKRect(
            srcX * unitScaleX,
            srcY * unitScaleY,
            (srcX + srcWidth) * unitScaleX,
            (srcY + srcHeight) * unitScaleY);
        SKRect dstRect = destRect.ToSKRect();

        bool preFilterTexels = imageAttr is not null && imageAttr.RequiresPreSamplingFilter();
        bool preFilteredAllOpaque = false;
        using SKBitmap? preFilteredBmp = preFilterTexels ? imageAttr!.PreFilterBitmapCpu(bmp, out preFilteredAllOpaque) : null;

        SKBitmap sourceBmp = preFilteredBmp ?? bmp;
        bool useCachedImage = preFilteredBmp is null;
        bool isTiled = CanUseTiledWrap(imageAttr, srcRect, dstRect);
        bool isGuaranteedOpaque = IsBlitGuaranteedOpaque(
            image,
            sourceBmp,
            imageAttr,
            dstRect,
            isTiled,
            useCachedImage,
            preFilteredAllOpaque);
        bool isSourceCopy = CompositingMode == CompositingMode.SourceCopy;
        SKBlender? gammaBlender = ResolveBlitGammaBlender(isSourceCopy, isGuaranteedOpaque, imageAttr, sourceBmp);
        if (!isTiled && gammaBlender is not null && !isSourceCopy && TryFastGammaBlit(sourceBmp, imageAttr, srcRect, dstRect))
        {
            return;
        }

        SKColorFilter? colorFilter = preFilterTexels ? null : imageAttr?.GetCachedBitmapColorFilter();
        var options = new ImageBlitOptions
        {
            SrcRect = srcRect,
            DstRect = dstRect,
            Sampling = GetSamplingOptions(),
            ColorFilter = colorFilter,
            IsSourceCopy = isSourceCopy,
            GammaBlender = gammaBlender,
        };

        if (isTiled)
        {
            DrawTiledImage(image, sourceBmp, useCachedImage, imageAttr!.WrapMode, in options);
            return;
        }

        DrawStandardImage(image, sourceBmp, useCachedImage, in options);
    }

    private bool IsBlitGuaranteedOpaque(
        Image image,
        SKBitmap sourceBmp,
        ImageAttributes? imageAttr,
        SKRect dstRect,
        bool isTiled,
        bool useCachedImage,
        bool preFilteredAllOpaque)
    {
        if (isTiled && (!EnsureMatrixIsPureTranslation() || !IsIntegerAlignedRect(dstRect)))
        {
            return false;
        }

        if (imageAttr is not null && imageAttr.CanReduceAlpha())
        {
            return false;
        }

        if (sourceBmp.AlphaType == SKAlphaType.Opaque || preFilteredAllOpaque)
        {
            return true;
        }

        return useCachedImage && image.IsBitmapGuaranteedOpaque();
    }

    private SKBlender? ResolveBlitGammaBlender(bool isSourceCopy, bool isGuaranteedOpaque, ImageAttributes? imageAttr, SKBitmap sourceBmp)
    {
        if (isSourceCopy || isGuaranteedOpaque || !IsGammaCompositingEnabled())
        {
            return null;
        }

        return imageAttr is not null || sourceBmp.AlphaType != SKAlphaType.Opaque
            ? GammaCompositingHelper.SrcOverBlender
            : null;
    }

    private bool EnsureMatrixIsPureTranslation()
    {
        EnsureMatrixMetrics();
        return _isPureTranslation;
    }

    private static bool IsIntegerAlignedRect(SKRect rect)
        => MathF.Abs(rect.Left - MathF.Round(rect.Left)) < 0.001f
            && MathF.Abs(rect.Top - MathF.Round(rect.Top)) < 0.001f
            && MathF.Abs(rect.Right - MathF.Round(rect.Right)) < 0.001f
            && MathF.Abs(rect.Bottom - MathF.Round(rect.Bottom)) < 0.001f;

    private void DrawPictureSubRect(SKPicture pic, RectangleF destRect, float srcX, float srcY, float srcWidth, float srcHeight)
    {
        if (srcWidth <= 0f || srcHeight <= 0f || destRect.Width <= 0f || destRect.Height <= 0f)
        {
            return;
        }

        _canvas.Save();
        _canvas.ClipRect(destRect.ToSKRect());
        _canvas.Translate(destRect.X, destRect.Y);
        _canvas.Scale(destRect.Width / srcWidth, destRect.Height / srcHeight);
        _canvas.Translate(-srcX, -srcY);
        _canvas.DrawPicture(pic);
        _canvas.Restore();
    }

    private static bool CanUseTiledWrap(ImageAttributes? imageAttr, SKRect srcRect, SKRect dstRect)
        => imageAttr is not null
            && imageAttr.WrapMode != WrapMode.Clamp
            && srcRect.Width > 0f
            && srcRect.Height > 0f
            && dstRect.Width > 0f
            && dstRect.Height > 0f;

    private void DrawTiledImage(
        Image image,
        SKBitmap sourceBmp,
        bool useCachedImage,
        WrapMode wrapMode,
        in ImageBlitOptions options)
    {
        SKImage? tileImg = useCachedImage ? image.GetCachedSKImage() : null;
        using SKImage? tempImg = tileImg is null ? SKImage.FromBitmap(sourceBmp) : null;
        SKImage activeImg = tileImg ?? tempImg!;
        (SKShaderTileMode tileX, SKShaderTileMode tileY) = GradientShaderHelper.ToSKShaderTileModes(wrapMode);
        SKMatrix shaderMatrix = SKMatrix.CreateTranslation(options.DstRect.Left, options.DstRect.Top)
            .PreConcat(SKMatrix.CreateScale(options.DstRect.Width / options.SrcRect.Width, options.DstRect.Height / options.SrcRect.Height))
            .PreConcat(SKMatrix.CreateTranslation(-options.SrcRect.Left, -options.SrcRect.Top));
        using SKShader shader = activeImg.ToShader(tileX, tileY, options.Sampling, shaderMatrix);
        using var shaderPaint = new SKPaint
        {
            Shader = shader,
            ColorFilter = options.ColorFilter,
            IsAntialias = IsAntialiasEnabled(),
        };
        ApplyBlendOrGamma(shaderPaint, options.IsSourceCopy, options.GammaBlender);
        _canvas.DrawRect(options.DstRect, shaderPaint);
    }

    private void DrawStandardImage(
        Image image,
        SKBitmap sourceBmp,
        bool useCachedImage,
        in ImageBlitOptions options)
    {
        SKPaint? paint = AcquireImageBlitPaint(in options, out bool ownsPaint);
        try
        {
            if (useCachedImage && image.GetCachedSKImage() is { } cachedImg)
            {
                _canvas.DrawImage(cachedImg, options.SrcRect, options.DstRect, options.Sampling, paint);
            }
            else
            {
                using var skImg = SKImage.FromBitmap(sourceBmp);
                _canvas.DrawImage(skImg, options.SrcRect, options.DstRect, options.Sampling, paint);
            }
        }
        finally
        {
            if (ownsPaint)
            {
                paint?.Dispose();
            }
        }
    }

    private bool TryFastGammaBlit(SKBitmap sourceBmp, ImageAttributes? imageAttr, SKRect srcRect, SKRect dstRect)
    {
        float opacity = 1f;
        if (imageAttr is not null && !imageAttr.TryGetPureOpacity(out opacity))
        {
            return false;
        }

        byte opacityByte = (byte)Math.Clamp((int)MathF.Round(opacity * 255f), 0, 255);
        return TryFastGammaBlitRect(sourceBmp, srcRect, dstRect, opacityByte);
    }

    private bool TryFastGammaBlitRect(SKBitmap sourceBmp, SKRect srcRect, SKRect dstRect, byte opacityByte)
    {
        if (_rawCanvasExposed
            || _cachedTargetBitmap is not { ColorType: SKColorType.Bgra8888, AlphaType: SKAlphaType.Premul } targetBmp
            || ReferenceEquals(sourceBmp, targetBmp)
            || srcRect.Width <= 0f || srcRect.Height <= 0f
            || dstRect.Width <= 0f || dstRect.Height <= 0f)
        {
            return false;
        }

        SKMatrix m = _canvas.TotalMatrix;
        if (m.ScaleX <= 0f || m.ScaleY <= 0f || !TryMapAxisAlignedRect(dstRect, m, out SKRect devDst))
        {
            return false;
        }

        if (!TryClampSrcAndDevDstToBitmap(sourceBmp.Width, sourceBmp.Height, ref srcRect, ref devDst))
        {
            return true;
        }

        bool is1To1 = MathF.Abs(srcRect.Width - devDst.Width) < 0.01f && MathF.Abs(srcRect.Height - devDst.Height) < 0.01f;
        if (!is1To1 && InterpolationMode is InterpolationMode.Bicubic or InterpolationMode.HighQualityBicubic or InterpolationMode.High)
        {
            return false;
        }

        if (!TryResolveGammaBlitClip(out SKRectI clipBounds, out SKBitmap? clipMask))
        {
            return false;
        }

        var req = new GammaBlitRequest
        {
            Source = sourceBmp,
            Target = targetBmp,
            SrcRect = srcRect,
            DevDstRect = devDst,
            ClipBounds = clipBounds,
            ClipAlphaMask = clipMask,
            OpacityByte = opacityByte,
            NearestNeighbor = InterpolationMode == InterpolationMode.NearestNeighbor,
        };

        if (!GammaBitmapBlitter.TryBlit(in req))
        {
            return false;
        }

        _targetImage?.InvalidateCachedImage();
        targetBmp.NotifyPixelsChanged();
        return true;
    }

    private static bool TryClampSrcAndDevDstToBitmap(int bmpWidth, int bmpHeight, ref SKRect srcRect, ref SKRect devDst)
    {
        float scaleX = devDst.Width / srcRect.Width;
        float scaleY = devDst.Height / srcRect.Height;
        if (srcRect.Left < 0f)
        {
            devDst.Left -= srcRect.Left * scaleX;
            srcRect.Left = 0f;
        }

        if (srcRect.Top < 0f)
        {
            devDst.Top -= srcRect.Top * scaleY;
            srcRect.Top = 0f;
        }

        if (srcRect.Right > bmpWidth)
        {
            devDst.Right -= (srcRect.Right - bmpWidth) * scaleX;
            srcRect.Right = bmpWidth;
        }

        if (srcRect.Bottom > bmpHeight)
        {
            devDst.Bottom -= (srcRect.Bottom - bmpHeight) * scaleY;
            srcRect.Bottom = bmpHeight;
        }

        return srcRect.Width > 0f && srcRect.Height > 0f && devDst.Width > 0f && devDst.Height > 0f;
    }

    private bool TryResolveGammaBlitClip(out SKRectI clipBounds, out SKBitmap? clipMask)
    {
        var targetRect = new SKRectI(0, 0, _cachedTargetWidth, _cachedTargetHeight);
        clipMask = null;

        if (_containerClipPath is null && _ownDeviceClipPath is null)
        {
            clipBounds = targetRect;
            return true;
        }

        if (_containerClipPath is null && _knownOwnDeviceClipRect is { } fastRect)
        {
            var ri = new SKRectI(
                (int)MathF.Round(fastRect.Left),
                (int)MathF.Round(fastRect.Top),
                (int)MathF.Round(fastRect.Right),
                (int)MathF.Round(fastRect.Bottom));
            clipBounds = SKRectI.Intersect(targetRect, ri);
            return true;
        }

        if ((_ownDeviceClipPath is not null && _ownDeviceClipPath.IsEmpty)
            || (_containerClipPath is not null && _containerClipPath.IsEmpty))
        {
            clipBounds = SKRectI.Empty;
            return true;
        }

        clipMask = EnsureClipAlphaMask();
        clipBounds = _cachedClipMaskBounds;
        return clipMask is not null;
    }

    private SKBitmap? EnsureClipAlphaMask()
    {
        bool antialias = IsAntialiasEnabled();
        if (_clipMaskValid && _cachedClipAlphaMask is not null && _clipMaskAntialias == antialias)
        {
            return _cachedClipAlphaMask;
        }

        using SKPath? effective = CloneEffectiveDeviceClipPath();
        if (effective is null)
        {
            return null;
        }

        _cachedClipAlphaMask ??= new SKBitmap(_cachedTargetWidth, _cachedTargetHeight, SKColorType.Alpha8, SKAlphaType.Premul);
        _cachedClipAlphaMask.Erase(SKColors.Transparent);

        using (var maskCanvas = new SKCanvas(_cachedClipAlphaMask))
        using (var maskPaint = new SKPaint { Color = SKColors.White, Style = SKPaintStyle.Fill, IsAntialias = antialias })
        {
            maskCanvas.DrawPath(effective, maskPaint);
        }

        SKRect pathBounds = effective.Bounds;
        var pathRectI = new SKRectI(
            (int)MathF.Floor(pathBounds.Left),
            (int)MathF.Floor(pathBounds.Top),
            (int)MathF.Ceiling(pathBounds.Right),
            (int)MathF.Ceiling(pathBounds.Bottom));
        _cachedClipMaskBounds = SKRectI.Intersect(new SKRectI(0, 0, _cachedTargetWidth, _cachedTargetHeight), pathRectI);
        _clipMaskAntialias = antialias;
        _clipMaskValid = true;
        return _cachedClipAlphaMask;
    }

    private static SKPaint? AcquireImageBlitPaint(in ImageBlitOptions options, out bool ownsPaint)
    {
        if (options.ColorFilter is not null)
        {
            var paint = new SKPaint { ColorFilter = options.ColorFilter };
            ApplyBlendOrGamma(paint, options.IsSourceCopy, options.GammaBlender);
            ownsPaint = true;
            return paint;
        }

        ownsPaint = false;
        if (options.IsSourceCopy)
        {
            return s_sourceCopyPaint;
        }

        return options.GammaBlender is not null ? GammaCompositingHelper.BlitPaint : null;
    }

    private static void ApplyBlendOrGamma(SKPaint paint, bool isSourceCopy, SKBlender? gammaBlender)
    {
        if (isSourceCopy)
        {
            paint.BlendMode = SKBlendMode.Src;
        }
        else if (gammaBlender is not null)
        {
            paint.Blender = gammaBlender;
        }
    }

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

        ExitHalfPixelShift();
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
            SKColorFilter? attrColorFilter = effectColorFilter is null ? imageAttr?.GetCachedBitmapColorFilter() : null;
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
            SKColorFilter? attrColorFilter = effectColorFilter is null ? imageAttr?.GetCachedBitmapColorFilter() : null;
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

    public void DrawImage(Image image, float x, float y, RectangleF srcRect, GraphicsUnit srcUnit)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(image);
        float srcPixelW = srcRect.Width * GetUnitToDeviceScale(srcUnit, image.HorizontalResolution);
        float srcPixelH = srcRect.Height * GetUnitToDeviceScale(srcUnit, image.VerticalResolution);
        SizeF destSize = GetPhysicalImageWorldSize(image, srcPixelW, srcPixelH);
        DrawImage(image, new RectangleF(x, y, destSize.Width, destSize.Height), srcRect.X, srcRect.Y, srcRect.Width, srcRect.Height, srcUnit, null);
    }

    public void DrawImage(Image image, int x, int y, Rectangle srcRect, GraphicsUnit srcUnit)
        => DrawImage(image, (float)x, y, (RectangleF)srcRect, srcUnit);

    public void DrawImage(Image image, Rectangle destRect, float srcX, float srcY, float srcWidth, float srcHeight, GraphicsUnit srcUnit)
        => DrawImage(image, (RectangleF)destRect, srcX, srcY, srcWidth, srcHeight, srcUnit, null);

    public void DrawImage(Image image, Rectangle destRect, int srcX, int srcY, int srcWidth, int srcHeight, GraphicsUnit srcUnit, ImageAttributes? imageAttr, DrawImageAbort? callback)
        => DrawImage(image, (RectangleF)destRect, srcX, srcY, srcWidth, srcHeight, srcUnit, imageAttr);

    public void DrawImage(Image image, Rectangle destRect, int srcX, int srcY, int srcWidth, int srcHeight, GraphicsUnit srcUnit, ImageAttributes? imageAttrs, DrawImageAbort? callback, IntPtr callbackData)
        => DrawImage(image, (RectangleF)destRect, srcX, srcY, srcWidth, srcHeight, srcUnit, imageAttrs);

    public void DrawImage(Image image, Rectangle destRect, float srcX, float srcY, float srcWidth, float srcHeight, GraphicsUnit srcUnit, ImageAttributes? imageAttrs, DrawImageAbort? callback)
        => DrawImage(image, (RectangleF)destRect, srcX, srcY, srcWidth, srcHeight, srcUnit, imageAttrs);

    public void DrawImage(Image image, Rectangle destRect, float srcX, float srcY, float srcWidth, float srcHeight, GraphicsUnit srcUnit, ImageAttributes? imageAttrs, DrawImageAbort? callback, IntPtr callbackData)
        => DrawImage(image, (RectangleF)destRect, srcX, srcY, srcWidth, srcHeight, srcUnit, imageAttrs);

    public void DrawImage(Image image, Point[] destPoints)
    {
        ArgumentNullException.ThrowIfNull(image);
        DrawImage(image, destPoints, new Rectangle(0, 0, image.Width, image.Height), GraphicsUnit.Pixel, null);
    }

    public void DrawImage(Image image, PointF[] destPoints)
    {
        ArgumentNullException.ThrowIfNull(image);
        DrawImage(image, destPoints, new RectangleF(0, 0, image.Width, image.Height), GraphicsUnit.Pixel, null);
    }

    public void DrawImage(Image image, Point[] destPoints, Rectangle srcRect, GraphicsUnit srcUnit)
        => DrawImage(image, destPoints, srcRect, srcUnit, null);

    public void DrawImage(Image image, PointF[] destPoints, RectangleF srcRect, GraphicsUnit srcUnit)
        => DrawImage(image, destPoints, srcRect, srcUnit, null);

    public void DrawImage(Image image, Point[] destPoints, Rectangle srcRect, GraphicsUnit srcUnit, ImageAttributes? imageAttr)
    {
        ArgumentNullException.ThrowIfNull(destPoints);
        var pts = new PointF[destPoints.Length];
        for (int i = 0; i < destPoints.Length; i++)
        {
            pts[i] = destPoints[i];
        }

        DrawImage(image, pts, (RectangleF)srcRect, srcUnit, imageAttr);
    }

    public void DrawImage(Image image, Point[] destPoints, Rectangle srcRect, GraphicsUnit srcUnit, ImageAttributes? imageAttr, DrawImageAbort? callback)
        => DrawImage(image, destPoints, srcRect, srcUnit, imageAttr);

    public void DrawImage(Image image, Point[] destPoints, Rectangle srcRect, GraphicsUnit srcUnit, ImageAttributes? imageAttr, DrawImageAbort? callback, int callbackData)
        => DrawImage(image, destPoints, srcRect, srcUnit, imageAttr);

    public void DrawImage(Image image, PointF[] destPoints, RectangleF srcRect, GraphicsUnit srcUnit, ImageAttributes? imageAttr, DrawImageAbort? callback)
        => DrawImage(image, destPoints, srcRect, srcUnit, imageAttr);

    public void DrawImage(Image image, PointF[] destPoints, RectangleF srcRect, GraphicsUnit srcUnit, ImageAttributes? imageAttr, DrawImageAbort? callback, int callbackData)
        => DrawImage(image, destPoints, srcRect, srcUnit, imageAttr);

    public void DrawImage(Image image, PointF[] destPoints, RectangleF srcRect, GraphicsUnit srcUnit, ImageAttributes? imageAttr)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(destPoints);
        if (destPoints.Length != 3)
        {
            throw new ArgumentException("destPoints must contain exactly 3 points defining a parallelogram.", nameof(destPoints));
        }

        if (srcRect.Width <= 0f || srcRect.Height <= 0f)
        {
            return;
        }

        ExitHalfPixelShift();
        PointF p0 = destPoints[0];
        PointF p1 = destPoints[1];
        PointF p2 = destPoints[2];
        var affine = new SKMatrix(
            (p1.X - p0.X) / srcRect.Width,
            (p2.X - p0.X) / srcRect.Height,
            p0.X,
            (p1.Y - p0.Y) / srcRect.Width,
            (p2.Y - p0.Y) / srcRect.Height,
            p0.Y,
            0f,
            0f,
            1f);

        _canvas.Save();
        _canvas.Concat(affine);
        DrawImage(image, new RectangleF(0f, 0f, srcRect.Width, srcRect.Height), srcRect.X, srcRect.Y, srcRect.Width, srcRect.Height, srcUnit, imageAttr);
        _canvas.Restore();
    }

    private SKSamplingOptions GetSamplingOptions() => InterpolationMode switch
    {
        InterpolationMode.NearestNeighbor => new SKSamplingOptions(SKFilterMode.Nearest),
        InterpolationMode.Bicubic or InterpolationMode.HighQualityBicubic or InterpolationMode.High => new SKSamplingOptions(SKCubicResampler.CatmullRom),
        InterpolationMode.HighQualityBilinear => new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear),
        _ => new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None),
    };

    public void DrawImageUnscaled(Image image, Point point) => DrawImage(image, (float)point.X, point.Y);

    public void DrawImageUnscaled(Image image, int x, int y) => DrawImage(image, (float)x, y);

    public void DrawImageUnscaled(Image image, Rectangle rect) => DrawImage(image, (float)rect.X, rect.Y);

    public void DrawImageUnscaled(Image image, int x, int y, int width, int height) => DrawImage(image, (float)x, y);

    public void DrawImageUnscaledAndClipped(Image image, Rectangle rect)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(image);
        int width = Math.Min(rect.Width, image.Width);
        int height = Math.Min(rect.Height, image.Height);
        DrawImage(image, rect, 0, 0, width, height, GraphicsUnit.Pixel);
    }

    public void DrawIconUnstretched(Icon icon, Rectangle targetRect)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(icon);
        ExitHalfPixelShift();
        _canvas.Save();
        _canvas.ClipRect(targetRect.ToSKRect());
        _canvas.DrawBitmap(icon.NativeBitmap, targetRect.X, targetRect.Y);
        _canvas.Restore();
    }

    /// <summary>Adds a comment to the current metafile.</summary>
    public void AddMetafileComment(byte[] data)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(data);
        if (_targetImage is Metafile mf)
        {
            mf.AddCommentInternal(data);
        }
    }

    public void EnumerateMetafile(Metafile metafile, Point destPoint, EnumerateMetafileProc callback)
        => EnumerateMetafile(metafile, (PointF)destPoint, callback, IntPtr.Zero, null);

    public void EnumerateMetafile(Metafile metafile, PointF destPoint, EnumerateMetafileProc callback)
        => EnumerateMetafile(metafile, destPoint, callback, IntPtr.Zero, null);

    public void EnumerateMetafile(Metafile metafile, Point destPoint, EnumerateMetafileProc callback, IntPtr callbackData)
        => EnumerateMetafile(metafile, (PointF)destPoint, callback, callbackData, null);

    public void EnumerateMetafile(Metafile metafile, PointF destPoint, EnumerateMetafileProc callback, IntPtr callbackData)
        => EnumerateMetafile(metafile, destPoint, callback, callbackData, null);

    public void EnumerateMetafile(Metafile metafile, Point destPoint, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
        => EnumerateMetafile(metafile, (PointF)destPoint, callback, callbackData, imageAttr);

    public void EnumerateMetafile(Metafile metafile, PointF destPoint, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(metafile);
        ArgumentNullException.ThrowIfNull(callback);
        var destRect = new RectangleF(destPoint.X, destPoint.Y, Math.Max(1, metafile.Width), Math.Max(1, metafile.Height));
        var srcRect = new RectangleF(0f, 0f, Math.Max(1, metafile.Width), Math.Max(1, metafile.Height));
        EnumerateMetafileCore(metafile, destRect, destParallelogram: null, srcRect, GraphicsUnit.Pixel, callback, imageAttr);
    }

    public void EnumerateMetafile(Metafile metafile, Rectangle destRect, EnumerateMetafileProc callback)
        => EnumerateMetafile(metafile, (RectangleF)destRect, callback, IntPtr.Zero, null);

    public void EnumerateMetafile(Metafile metafile, RectangleF destRect, EnumerateMetafileProc callback)
        => EnumerateMetafile(metafile, destRect, callback, IntPtr.Zero, null);

    public void EnumerateMetafile(Metafile metafile, Rectangle destRect, EnumerateMetafileProc callback, IntPtr callbackData)
        => EnumerateMetafile(metafile, (RectangleF)destRect, callback, callbackData, null);

    public void EnumerateMetafile(Metafile metafile, RectangleF destRect, EnumerateMetafileProc callback, IntPtr callbackData)
        => EnumerateMetafile(metafile, destRect, callback, callbackData, null);

    public void EnumerateMetafile(Metafile metafile, Rectangle destRect, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
        => EnumerateMetafile(metafile, (RectangleF)destRect, callback, callbackData, imageAttr);

    public void EnumerateMetafile(Metafile metafile, RectangleF destRect, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(metafile);
        ArgumentNullException.ThrowIfNull(callback);
        var srcRect = new RectangleF(0f, 0f, Math.Max(1, metafile.Width), Math.Max(1, metafile.Height));
        EnumerateMetafileCore(metafile, destRect, destParallelogram: null, srcRect, GraphicsUnit.Pixel, callback, imageAttr);
    }

    public void EnumerateMetafile(Metafile metafile, Point[] destPoints, EnumerateMetafileProc callback)
        => EnumerateMetafile(metafile, destPoints, callback, IntPtr.Zero, null);

    public void EnumerateMetafile(Metafile metafile, PointF[] destPoints, EnumerateMetafileProc callback)
        => EnumerateMetafile(metafile, destPoints, callback, IntPtr.Zero, null);

    public void EnumerateMetafile(Metafile metafile, Point[] destPoints, EnumerateMetafileProc callback, IntPtr callbackData)
        => EnumerateMetafile(metafile, destPoints, callback, callbackData, null);

    public void EnumerateMetafile(Metafile metafile, PointF[] destPoints, EnumerateMetafileProc callback, IntPtr callbackData)
        => EnumerateMetafile(metafile, destPoints, callback, callbackData, null);

    public void EnumerateMetafile(Metafile metafile, Point[] destPoints, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(metafile);
        ArgumentNullException.ThrowIfNull(destPoints);
        ArgumentNullException.ThrowIfNull(callback);
        var srcRect = new Rectangle(0, 0, Math.Max(1, metafile.Width), Math.Max(1, metafile.Height));
        EnumerateMetafile(metafile, destPoints, srcRect, GraphicsUnit.Pixel, callback, callbackData, imageAttr);
    }

    public void EnumerateMetafile(Metafile metafile, PointF[] destPoints, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(metafile);
        ArgumentNullException.ThrowIfNull(destPoints);
        ArgumentNullException.ThrowIfNull(callback);
        var srcRect = new RectangleF(0f, 0f, Math.Max(1, metafile.Width), Math.Max(1, metafile.Height));
        EnumerateMetafile(metafile, destPoints, srcRect, GraphicsUnit.Pixel, callback, callbackData, imageAttr);
    }

    public void EnumerateMetafile(Metafile metafile, Point destPoint, Rectangle srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback)
        => EnumerateMetafile(metafile, (PointF)destPoint, (RectangleF)srcRect, srcUnit, callback, IntPtr.Zero, null);

    public void EnumerateMetafile(Metafile metafile, PointF destPoint, RectangleF srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback)
        => EnumerateMetafile(metafile, destPoint, srcRect, srcUnit, callback, IntPtr.Zero, null);

    public void EnumerateMetafile(Metafile metafile, Point destPoint, Rectangle srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback, IntPtr callbackData)
        => EnumerateMetafile(metafile, (PointF)destPoint, (RectangleF)srcRect, srcUnit, callback, callbackData, null);

    public void EnumerateMetafile(Metafile metafile, PointF destPoint, RectangleF srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback, IntPtr callbackData)
        => EnumerateMetafile(metafile, destPoint, srcRect, srcUnit, callback, callbackData, null);

    public void EnumerateMetafile(Metafile metafile, Point destPoint, Rectangle srcRect, GraphicsUnit unit, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
        => EnumerateMetafile(metafile, (PointF)destPoint, (RectangleF)srcRect, unit, callback, callbackData, imageAttr);

    public void EnumerateMetafile(Metafile metafile, PointF destPoint, RectangleF srcRect, GraphicsUnit unit, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(metafile);
        ArgumentNullException.ThrowIfNull(callback);
        var destRect = new RectangleF(destPoint.X, destPoint.Y, srcRect.Width, srcRect.Height);
        EnumerateMetafileCore(metafile, destRect, destParallelogram: null, srcRect, unit, callback, imageAttr);
    }

    public void EnumerateMetafile(Metafile metafile, Rectangle destRect, Rectangle srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback)
        => EnumerateMetafile(metafile, (RectangleF)destRect, (RectangleF)srcRect, srcUnit, callback, IntPtr.Zero, null);

    public void EnumerateMetafile(Metafile metafile, RectangleF destRect, RectangleF srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback)
        => EnumerateMetafile(metafile, destRect, srcRect, srcUnit, callback, IntPtr.Zero, null);

    public void EnumerateMetafile(Metafile metafile, Rectangle destRect, Rectangle srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback, IntPtr callbackData)
        => EnumerateMetafile(metafile, (RectangleF)destRect, (RectangleF)srcRect, srcUnit, callback, callbackData, null);

    public void EnumerateMetafile(Metafile metafile, RectangleF destRect, RectangleF srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback, IntPtr callbackData)
        => EnumerateMetafile(metafile, destRect, srcRect, srcUnit, callback, callbackData, null);

    public void EnumerateMetafile(Metafile metafile, Rectangle destRect, Rectangle srcRect, GraphicsUnit unit, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
        => EnumerateMetafile(metafile, (RectangleF)destRect, (RectangleF)srcRect, unit, callback, callbackData, imageAttr);

    public void EnumerateMetafile(Metafile metafile, RectangleF destRect, RectangleF srcRect, GraphicsUnit unit, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(metafile);
        ArgumentNullException.ThrowIfNull(callback);
        EnumerateMetafileCore(metafile, destRect, destParallelogram: null, srcRect, unit, callback, imageAttr);
    }

    public void EnumerateMetafile(Metafile metafile, Point[] destPoints, Rectangle srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback)
        => EnumerateMetafile(metafile, destPoints, srcRect, srcUnit, callback, IntPtr.Zero, null);

    public void EnumerateMetafile(Metafile metafile, PointF[] destPoints, RectangleF srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback)
        => EnumerateMetafile(metafile, destPoints, srcRect, srcUnit, callback, IntPtr.Zero, null);

    public void EnumerateMetafile(Metafile metafile, Point[] destPoints, Rectangle srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback, IntPtr callbackData)
        => EnumerateMetafile(metafile, destPoints, srcRect, srcUnit, callback, callbackData, null);

    public void EnumerateMetafile(Metafile metafile, PointF[] destPoints, RectangleF srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback, IntPtr callbackData)
        => EnumerateMetafile(metafile, destPoints, srcRect, srcUnit, callback, callbackData, null);

    public void EnumerateMetafile(Metafile metafile, Point[] destPoints, Rectangle srcRect, GraphicsUnit unit, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(metafile);
        ArgumentNullException.ThrowIfNull(destPoints);
        ArgumentNullException.ThrowIfNull(callback);
        var pts = new PointF[destPoints.Length];
        for (int i = 0; i < destPoints.Length; i++)
        {
            pts[i] = destPoints[i];
        }

        EnumerateMetafile(metafile, pts, (RectangleF)srcRect, unit, callback, callbackData, imageAttr);
    }

    public void EnumerateMetafile(Metafile metafile, PointF[] destPoints, RectangleF srcRect, GraphicsUnit unit, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(metafile);
        ArgumentNullException.ThrowIfNull(destPoints);
        ArgumentNullException.ThrowIfNull(callback);
        if (destPoints.Length != 3)
        {
            throw new ArgumentException("destPoints must contain exactly 3 points defining a parallelogram.", nameof(destPoints));
        }

        EnumerateMetafileCore(metafile, default, destPoints, srcRect, unit, callback, imageAttr);
    }

    private void EnumerateMetafileCore(
        Metafile metafile,
        RectangleF destRect,
        PointF[]? destParallelogram,
        RectangleF srcRect,
        GraphicsUnit srcUnit,
        EnumerateMetafileProc callback,
        ImageAttributes? imageAttr)
    {
        IReadOnlyList<MetafileRecordEntry> records = metafile.EnsureRecords();
        if (records.Count == 0)
        {
            return;
        }

        float unitScaleX = GetUnitToDeviceScale(srcUnit, metafile.HorizontalResolution);
        float unitScaleY = GetUnitToDeviceScale(srcUnit, metafile.VerticalResolution);
        float effSrcX = srcRect.X * unitScaleX;
        float effSrcY = srcRect.Y * unitScaleY;
        float effSrcW = Math.Max(1f, srcRect.Width * unitScaleX);
        float effSrcH = Math.Max(1f, srcRect.Height * unitScaleY);

        SKMatrix mapping;
        if (destParallelogram is { Length: 3 })
        {
            PointF p0 = destParallelogram[0];
            PointF p1 = destParallelogram[1];
            PointF p2 = destParallelogram[2];
            var affine = new SKMatrix(
                (p1.X - p0.X) / effSrcW,
                (p2.X - p0.X) / effSrcH,
                p0.X,
                (p1.Y - p0.Y) / effSrcW,
                (p2.Y - p0.Y) / effSrcH,
                p0.Y,
                0f,
                0f,
                1f);
            mapping = affine.PreConcat(SKMatrix.CreateTranslation(-effSrcX, -effSrcY));
        }
        else
        {
            if (destRect.Width <= 0f || destRect.Height <= 0f)
            {
                return;
            }

            mapping = SKMatrix.CreateTranslation(destRect.X, destRect.Y)
                .PreConcat(SKMatrix.CreateScale(destRect.Width / effSrcW, destRect.Height / effSrcH))
                .PreConcat(SKMatrix.CreateTranslation(-effSrcX, -effSrcY));
        }

        ExitHalfPixelShift();
        SKColorFilter? filter = imageAttr?.GetCachedBitmapColorFilter();
        using SKPaint? layerPaint = filter is not null ? new SKPaint { ColorFilter = filter } : null;

        int savedCount = layerPaint is not null ? _canvas.SaveLayer(layerPaint) : _canvas.Save();
        SKMatrix targetBase = _canvas.TotalMatrix.PreConcat(mapping);
        MetafilePlaybackContext? previousCtx = Metafile.ActivePlaybackContext;
        using var playbackCtx = new MetafilePlaybackContext(_canvas, targetBase, metafile.GetMetafileHeader().Bounds);
        Metafile.ActivePlaybackContext = playbackCtx;
        try
        {
            foreach (MetafileRecordEntry entry in records)
            {
                GCHandle pinned = GCHandle.Alloc(entry.Data, GCHandleType.Pinned);
                try
                {
                    IntPtr dataPtr = entry.Data.Length > 0 ? pinned.AddrOfPinnedObject() : IntPtr.Zero;
                    bool keepGoing = callback(
                        entry.RecordType,
                        entry.Flags,
                        entry.Data.Length,
                        dataPtr,
                        callbackData: null);
                    if (!keepGoing)
                    {
                        break;
                    }
                }
                finally
                {
                    pinned.Free();
                }
            }
        }
        finally
        {
            Metafile.ActivePlaybackContext = previousCtx;
            _canvas.RestoreToCount(savedCount);
            _matrixDirty = true;
        }
    }

    public void DrawCachedBitmap(CachedBitmap cachedBitmap, int x, int y)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(cachedBitmap);
        if (cachedBitmap.NativeImage is { } img)
        {
            ExitHalfPixelShift();
            _canvas.DrawImage(img, x, y);
        }
    }

    public void DrawIcon(Icon icon, int x, int y)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(icon);
        ExitHalfPixelShift();
        _canvas.DrawBitmap(icon.NativeBitmap, x, y);
    }

    public void DrawIcon(Icon icon, Rectangle targetRect)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(icon);
        ExitHalfPixelShift();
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
        ExitHalfPixelShift();
        _rawCanvasExposed = true;
        _matrixDirty = true;
        return _canvas;
    }

    /// <summary>Clears the entire drawing surface and fills it with the specified background color.</summary>
    public void Clear(Color color)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ExitHalfPixelShift();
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
        bool explicitCaps = pen.RequiresExplicitLineCaps;
        if (!_halfPixelShiftActive && !explicitCaps && CanInlineHalfPixelShift(ownsPaint))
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

        EnsureHalfPixelShift();
        SKStrokeCap previousCap = paint.StrokeCap;
        try
        {
            if (explicitCaps)
            {
                paint.StrokeCap = SKStrokeCap.Butt;
            }

            _canvas.DrawLine(x1, y1, x2, y2, paint);

            if (explicitCaps)
            {
                LineCapRenderer.DrawLineEndpointCaps(_canvas, paint, pen, x1, y1, x2, y2);
            }
        }
        finally
        {
            if (explicitCaps)
            {
                paint.StrokeCap = previousCap;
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
        if (!_halfPixelShiftActive && CanInlineHalfPixelShift(ownsPaint))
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

        EnsureHalfPixelShift();
        try
        {
            _canvas.DrawRect(x, y, width, height, paint);
        }
        finally
        {
            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    /// <summary>Draws a rectangle specified by a <see cref="Rectangle"/> structure.</summary>
    public void DrawRectangle(Pen pen, Rectangle rect)
        => DrawRectangle(pen, rect.X, rect.Y, rect.Width, rect.Height);

    public void DrawRectangle(Pen pen, RectangleF rect)
        => DrawRectangle(pen, rect.X, rect.Y, rect.Width, rect.Height);

    public void DrawRoundedRectangle(Pen pen, Rectangle rect, Size radius)
        => DrawRoundedRectangle(pen, (RectangleF)rect, new SizeF(radius.Width, radius.Height));

    public void DrawRoundedRectangle(Pen pen, RectangleF rect, SizeF radius)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(pen);
        EnsureHalfPixelShift();
        SKPaint paint = AcquireStrokePaint(pen, out bool ownsPaint);
        try
        {
            _canvas.DrawRoundRect(rect.ToSKRect(), radius.Width, radius.Height, paint);
        }
        finally
        {
            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void FillRoundedRectangle(Brush brush, Rectangle rect, Size radius)
        => FillRoundedRectangle(brush, (RectangleF)rect, new SizeF(radius.Width, radius.Height));

    public void FillRoundedRectangle(Brush brush, RectangleF rect, SizeF radius)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(brush);
        ExitHalfPixelShift();
        SKPaint paint = AcquireFillPaint(brush, IsAntialiasEnabled(), out bool ownsPaint);
        try
        {
            _canvas.DrawRoundRect(rect.ToSKRect(), radius.Width, radius.Height, paint);
        }
        finally
        {
            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    /// <summary>Fills the interior of a rectangle specified by a pair of coordinates, a width, and a height.</summary>
    public void FillRectangle(Brush brush, int x, int y, int width, int height)
        => FillRectangle(brush, (float)x, y, width, height);

    /// <summary>Fills the interior of a rectangle specified by a pair of coordinates, a width, and a height.</summary>
    public void FillRectangle(Brush brush, float x, float y, float width, float height)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(brush);
        if (!_halfPixelShiftActive && brush is SolidBrush && ShouldApplyHalfPixelShift())
        {
            EnsureMatrixMetrics();
            if (_isPureTranslation)
            {
                SKPaint solidPaint = AcquireFillPaint(brush, IsAntialiasEnabled(), compensateHalfPixel: false, out _);
                _canvas.DrawRect(x + 0.5f, y + 0.5f, width, height, solidPaint);
                return;
            }
        }

        bool shifted = EnsureHalfPixelShift();
        SKPaint paint = AcquireFillPaint(brush, IsAntialiasEnabled(), shifted, out bool ownsPaint);
        try
        {
            _canvas.DrawRect(x, y, width, height, paint);
        }
        finally
        {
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
        if (!_halfPixelShiftActive && CanInlineHalfPixelShift(ownsPaint))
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

        EnsureHalfPixelShift();
        try
        {
            _canvas.DrawOval(SKRect.Create(x, y, width, height), paint);
        }
        finally
        {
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
        if (!_halfPixelShiftActive && brush is SolidBrush && ShouldApplyHalfPixelShift())
        {
            EnsureMatrixMetrics();
            if (_isPureTranslation)
            {
                SKPaint solidPaint = AcquireFillPaint(brush, IsAntialiasEnabled(), compensateHalfPixel: false, out _);
                _canvas.DrawOval(SKRect.Create(x + 0.5f, y + 0.5f, width, height), solidPaint);
                return;
            }
        }

        bool shifted = EnsureHalfPixelShift();
        SKPaint paint = AcquireFillPaint(brush, IsAntialiasEnabled(), shifted, out bool ownsPaint);
        try
        {
            _canvas.DrawOval(SKRect.Create(x, y, width, height), paint);
        }
        finally
        {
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
        EnsureHalfPixelShift();
        bool explicitCaps = MathF.Abs(sweepAngle) < 360f && sweepAngle != 0f && pen.RequiresExplicitLineCaps;
        SKStrokeCap previousCap = paint.StrokeCap;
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

            if (explicitCaps)
            {
                paint.StrokeCap = SKStrokeCap.Butt;
            }

            _canvas.DrawPath(path, paint);

            if (explicitCaps)
            {
                LineCapRenderer.DrawArcEndpointCaps(_canvas, paint, pen, rect, startAngle, sweepAngle);
            }
        }
        finally
        {
            if (explicitCaps)
            {
                paint.StrokeCap = previousCap;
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
        EnsureHalfPixelShift();
        try
        {
            using SKPath path = BuildPiePath(x, y, width, height, startAngle, sweepAngle);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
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
        bool shifted = EnsureHalfPixelShift();
        SKPaint paint = AcquireFillPaint(brush, IsAntialiasEnabled(), shifted, out bool ownsPaint);
        try
        {
            using SKPath path = BuildPiePath(x, y, width, height, startAngle, sweepAngle);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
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
        EnsureHalfPixelShift();
        try
        {
            using var path = new SKPath();
            path.MoveTo(x1, y1);
            path.CubicTo(x2, y2, x3, y3, x4, y4);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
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

    public void DrawBeziers(Pen pen, Point[] points)
    {
        ArgumentNullException.ThrowIfNull(points);
        DrawBeziers(pen, points.AsSpan());
    }

    public void DrawBeziers(Pen pen, PointF[] points)
    {
        ArgumentNullException.ThrowIfNull(points);
        DrawBeziers(pen, points.AsSpan());
    }

    public void DrawBeziers(Pen pen, ReadOnlySpan<Point> points)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(pen);
        if (points.Length < 4 || (points.Length - 1) % 3 != 0)
        {
            throw new ArgumentException("The number of points must be at least 4 and equal to 3n + 1.", nameof(points));
        }

        SKPaint paint = AcquireStrokePaint(pen, out bool ownsPaint);
        EnsureHalfPixelShift();
        try
        {
            using var path = new SKPath();
            path.MoveTo(points[0].X, points[0].Y);
            for (int i = 1; i + 2 < points.Length; i += 3)
            {
                path.CubicTo(points[i].X, points[i].Y, points[i + 1].X, points[i + 1].Y, points[i + 2].X, points[i + 2].Y);
            }

            _canvas.DrawPath(path, paint);
        }
        finally
        {
            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void DrawBeziers(Pen pen, ReadOnlySpan<PointF> points)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(pen);
        if (points.Length < 4 || (points.Length - 1) % 3 != 0)
        {
            throw new ArgumentException("The number of points must be at least 4 and equal to 3n + 1.", nameof(points));
        }

        SKPaint paint = AcquireStrokePaint(pen, out bool ownsPaint);
        EnsureHalfPixelShift();
        try
        {
            using var path = new SKPath();
            path.MoveTo(points[0].X, points[0].Y);
            for (int i = 1; i + 2 < points.Length; i += 3)
            {
                path.CubicTo(points[i].X, points[i].Y, points[i + 1].X, points[i + 1].Y, points[i + 2].X, points[i + 2].Y);
            }

            _canvas.DrawPath(path, paint);
        }
        finally
        {
            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void DrawLines(Pen pen, ReadOnlySpan<Point> points)
    {
        if (points.Length < 2)
        {
            return;
        }

        DrawLines(pen, points.ToArray());
    }

    public void DrawLines(Pen pen, ReadOnlySpan<PointF> points)
    {
        if (points.Length < 2)
        {
            return;
        }

        DrawLines(pen, points.ToArray());
    }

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
        EnsureHalfPixelShift();
        try
        {
            using SKPath path = BuildPolyPath(points, close: false);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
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
        EnsureHalfPixelShift();
        try
        {
            using SKPath path = BuildPolyPath(points, close: false);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void DrawPolygon(Pen pen, ReadOnlySpan<Point> points)
    {
        if (points.Length < 2)
        {
            return;
        }

        DrawPolygon(pen, points.ToArray());
    }

    public void DrawPolygon(Pen pen, ReadOnlySpan<PointF> points)
    {
        if (points.Length < 2)
        {
            return;
        }

        DrawPolygon(pen, points.ToArray());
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
        EnsureHalfPixelShift();
        try
        {
            using SKPath path = BuildPolyPath(points, close: true);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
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
        EnsureHalfPixelShift();
        try
        {
            using SKPath path = BuildPolyPath(points, close: true);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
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

        bool shifted = EnsureHalfPixelShift();
        SKPaint paint = AcquireFillPaint(brush, IsAntialiasEnabled(), shifted, out bool ownsPaint);
        try
        {
            using SKPath path = BuildPolyPath(points, close: true, fillMode);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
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

        bool shifted = EnsureHalfPixelShift();
        SKPaint paint = AcquireFillPaint(brush, IsAntialiasEnabled(), shifted, out bool ownsPaint);
        try
        {
            using SKPath path = BuildPolyPath(points, close: true, fillMode);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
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
        EnsureHalfPixelShift();
        try
        {
            using SKPath path = PathGeometryHelper.BuildCardinalSplineSKPath(points, offset, numberOfSegments, tension, closed: false);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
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
        EnsureHalfPixelShift();
        try
        {
            using SKPath path = PathGeometryHelper.BuildCardinalSplineSKPath(points, offset, numberOfSegments, tension, closed: false);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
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
            throw new ArgumentException(MinThreePointsMessage, nameof(points));
        }

        SKPaint paint = AcquireStrokePaint(pen, out bool ownsPaint);
        EnsureHalfPixelShift();
        try
        {
            using SKPath path = PathGeometryHelper.BuildCardinalSplineSKPath(points, 0, points.Length, tension, closed: true, fillmode);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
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
            throw new ArgumentException(MinThreePointsMessage, nameof(points));
        }

        SKPaint paint = AcquireStrokePaint(pen, out bool ownsPaint);
        EnsureHalfPixelShift();
        try
        {
            using SKPath path = PathGeometryHelper.BuildCardinalSplineSKPath(points, 0, points.Length, tension, closed: true, fillmode);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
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
            throw new ArgumentException(MinThreePointsMessage, nameof(points));
        }

        bool shifted = EnsureHalfPixelShift();
        SKPaint paint = AcquireFillPaint(brush, IsAntialiasEnabled(), shifted, out bool ownsPaint);
        try
        {
            using SKPath path = PathGeometryHelper.BuildCardinalSplineSKPath(points, 0, points.Length, tension, closed: true, fillmode);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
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
            throw new ArgumentException(MinThreePointsMessage, nameof(points));
        }

        bool shifted = EnsureHalfPixelShift();
        SKPaint paint = AcquireFillPaint(brush, IsAntialiasEnabled(), shifted, out bool ownsPaint);
        try
        {
            using SKPath path = PathGeometryHelper.BuildCardinalSplineSKPath(points, 0, points.Length, tension, closed: true, fillmode);
            _canvas.DrawPath(path, paint);
        }
        finally
        {
            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void DrawRectangles(Pen pen, ReadOnlySpan<Rectangle> rects)
    {
        for (int i = 0; i < rects.Length; i++)
        {
            DrawRectangle(pen, rects[i]);
        }
    }

    public void DrawRectangles(Pen pen, ReadOnlySpan<RectangleF> rects)
    {
        for (int i = 0; i < rects.Length; i++)
        {
            DrawRectangle(pen, rects[i]);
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
        EnsureHalfPixelShift();
        try
        {
            foreach (Rectangle r in rects)
            {
                _canvas.DrawRect(r.X, r.Y, r.Width, r.Height, paint);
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
        EnsureHalfPixelShift();
        try
        {
            foreach (RectangleF r in rects)
            {
                _canvas.DrawRect(r.X, r.Y, r.Width, r.Height, paint);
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

    public void FillRectangles(Brush brush, ReadOnlySpan<Rectangle> rects)
    {
        for (int i = 0; i < rects.Length; i++)
        {
            FillRectangle(brush, rects[i]);
        }
    }

    public void FillRectangles(Brush brush, ReadOnlySpan<RectangleF> rects)
    {
        for (int i = 0; i < rects.Length; i++)
        {
            FillRectangle(brush, rects[i]);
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

        bool shifted = EnsureHalfPixelShift();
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

        bool shifted = EnsureHalfPixelShift();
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
            if (ownsPaint)
            {
                paint.Dispose();
            }
        }
    }

    public void TransformPoints(CoordinateSpace destSpace, CoordinateSpace srcSpace, Point[] pts)
    {
        ArgumentNullException.ThrowIfNull(pts);
        var floats = new PointF[pts.Length];
        for (int i = 0; i < pts.Length; i++)
        {
            floats[i] = pts[i];
        }

        TransformPoints(destSpace, srcSpace, floats);
        for (int i = 0; i < pts.Length; i++)
        {
            pts[i] = Point.Round(floats[i]);
        }
    }

    public void TransformPoints(CoordinateSpace destSpace, CoordinateSpace srcSpace, ReadOnlySpan<Point> pts)
    {
        if (pts.IsEmpty)
        {
            return;
        }

        TransformPoints(destSpace, srcSpace, pts.ToArray());
    }

    public void TransformPoints(CoordinateSpace destSpace, CoordinateSpace srcSpace, ReadOnlySpan<PointF> pts)
    {
        if (pts.IsEmpty)
        {
            return;
        }

        TransformPoints(destSpace, srcSpace, pts.ToArray());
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
        => DrawStringCore(s.AsSpan(), s, font, brush, new RectangleF(x, y, 0f, 0f), format);

    /// <summary>Draws the specified text span at the specified location with the specified formatting.</summary>
    public void DrawString(ReadOnlySpan<char> s, Font font, Brush brush, float x, float y, StringFormat? format)
        => DrawStringCore(s, originalString: null, font, brush, new RectangleF(x, y, 0f, 0f), format);

    /// <summary>Draws the specified text string at the specified location.</summary>
    public void DrawString(string? s, Font font, Brush brush, float x, float y)
        => DrawStringCore(s.AsSpan(), s, font, brush, new RectangleF(x, y, 0f, 0f), null);

    /// <summary>Draws the specified text span at the specified location.</summary>
    public void DrawString(ReadOnlySpan<char> s, Font font, Brush brush, float x, float y)
        => DrawStringCore(s, originalString: null, font, brush, new RectangleF(x, y, 0f, 0f), null);

    /// <summary>Draws the specified text string at the specified location.</summary>
    public void DrawString(string? s, Font font, Brush brush, PointF point)
        => DrawStringCore(s.AsSpan(), s, font, brush, new RectangleF(point.X, point.Y, 0f, 0f), null);

    /// <summary>Draws the specified text span at the specified location.</summary>
    public void DrawString(ReadOnlySpan<char> s, Font font, Brush brush, PointF point)
        => DrawStringCore(s, originalString: null, font, brush, new RectangleF(point.X, point.Y, 0f, 0f), null);

    /// <summary>Draws the specified text string at the specified location with the specified formatting.</summary>
    public void DrawString(string? s, Font font, Brush brush, PointF point, StringFormat? format)
        => DrawStringCore(s.AsSpan(), s, font, brush, new RectangleF(point.X, point.Y, 0f, 0f), format);

    /// <summary>Draws the specified text span at the specified location with the specified formatting.</summary>
    public void DrawString(ReadOnlySpan<char> s, Font font, Brush brush, PointF point, StringFormat? format)
        => DrawStringCore(s, originalString: null, font, brush, new RectangleF(point.X, point.Y, 0f, 0f), format);

    /// <summary>Draws the specified text string in the specified rectangle.</summary>
    public void DrawString(string? s, Font font, Brush brush, RectangleF layoutRectangle)
        => DrawStringCore(s.AsSpan(), s, font, brush, layoutRectangle, null);

    /// <summary>Draws the specified text span in the specified rectangle.</summary>
    public void DrawString(ReadOnlySpan<char> s, Font font, Brush brush, RectangleF layoutRectangle)
        => DrawStringCore(s, originalString: null, font, brush, layoutRectangle, null);

    /// <summary>Draws the specified text string in the specified rectangle with the specified formatting.</summary>
    public void DrawString(string? s, Font font, Brush brush, RectangleF layoutRectangle, StringFormat? format)
        => DrawStringCore(s.AsSpan(), s, font, brush, layoutRectangle, format);

    /// <summary>Draws the specified text span in the specified rectangle with the specified formatting.</summary>
    public void DrawString(ReadOnlySpan<char> s, Font font, Brush brush, RectangleF layoutRectangle, StringFormat? format)
        => DrawStringCore(s, originalString: null, font, brush, layoutRectangle, format);

    private void DrawStringCore(
        ReadOnlySpan<char> s,
        string? originalString,
        Font font,
        Brush brush,
        RectangleF layoutRectangle,
        StringFormat? format)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(brush);
        if (s.IsEmpty)
        {
            return;
        }

        ExitHalfPixelShift();
        SKPaint paint = AcquireFillPaint(brush, isAntialias: true, compensateHalfPixel: false, out bool ownsPaint, allowGammaCompositing: false);
        try
        {
            bool isSolid = false;
            SKColor solidColor = default;
            if (brush is SolidBrush solidBrush)
            {
                isSolid = true;
                solidColor = solidBrush.Color.ToSKColor();
            }

            SKBitmap? targetBmp = _ownedSurface is not null ? _targetImage?.NativeBitmap : null;
            bool hasTargetBmpInfo = _cachedTargetBitmap is not null && ReferenceEquals(_cachedTargetBitmap, targetBmp);
            var fastCtx = new TextDrawFastContext
            {
                TextRenderingHint = TextRenderingHint,
                DpiY = _dpiY,
                OriginalString = originalString,
                Surface = _ownedSurface,
                TargetBitmap = targetBmp,
                HasTargetBitmapInfo = hasTargetBmpInfo,
                TargetWidth = _cachedTargetWidth,
                TargetHeight = _cachedTargetHeight,
                TargetRowBytes = _cachedTargetRowBytes,
                TargetColorType = _cachedTargetColorType,
                IsKnownUnclipped = _ownedSurface is not null && !_rawCanvasExposed && _containerClipPath is null && _ownDeviceClipPath is null,
                IsKnownSolidSrcOver = isSolid && CompositingMode == CompositingMode.SourceOver,
                KnownSolidColor = solidColor,
                PaintHasNoEffects = isSolid,
                EffectWrappersAreUnshared = ownsPaint,
                TextContrast = TextContrast,
            };
            TextLayoutEngine.Draw(_canvas, s, font, paint, layoutRectangle, format, in fastCtx);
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
        => MeasureStringCore(text.AsSpan(), text, font, SizeF.Empty, null, out _, out _);

    /// <summary>Measures the specified text span when drawn with the specified <see cref="Font"/>.</summary>
    public SizeF MeasureString(ReadOnlySpan<char> text, Font font)
        => MeasureStringCore(text, originalString: null, font, SizeF.Empty, null, out _, out _);

    /// <summary>Measures the specified string when drawn with the specified <see cref="Font"/> and maximum width.</summary>
    public SizeF MeasureString(string? text, Font font, int width)
        => MeasureStringCore(text.AsSpan(), text, font, new SizeF(width, 999999f), null, out _, out _);

    /// <summary>Measures the specified text span when drawn with the specified <see cref="Font"/> and maximum width.</summary>
    public SizeF MeasureString(ReadOnlySpan<char> text, Font font, int width)
        => MeasureStringCore(text, originalString: null, font, new SizeF(width, 999999f), null, out _, out _);

    /// <summary>Measures the specified string when drawn with the specified <see cref="Font"/> in the specified layout area.</summary>
    public SizeF MeasureString(string? text, Font font, SizeF layoutArea)
        => MeasureStringCore(text.AsSpan(), text, font, layoutArea, null, out _, out _);

    /// <summary>Measures the specified text span when drawn with the specified <see cref="Font"/> in the specified layout area.</summary>
    public SizeF MeasureString(ReadOnlySpan<char> text, Font font, SizeF layoutArea)
        => MeasureStringCore(text, originalString: null, font, layoutArea, null, out _, out _);

    /// <summary>Measures the specified string when drawn with the specified <see cref="Font"/> and formatting at the specified origin.</summary>
    public SizeF MeasureString(string? text, Font font, PointF origin, StringFormat? stringFormat)
        => MeasureStringCore(text.AsSpan(), text, font, SizeF.Empty, stringFormat, out _, out _);

    /// <summary>Measures the specified text span when drawn with the specified <see cref="Font"/> and formatting at the specified origin.</summary>
    public SizeF MeasureString(ReadOnlySpan<char> text, Font font, PointF origin, StringFormat? stringFormat)
        => MeasureStringCore(text, originalString: null, font, SizeF.Empty, stringFormat, out _, out _);

    /// <summary>Measures the specified string when drawn with the specified <see cref="Font"/>, maximum width, and formatting.</summary>
    public SizeF MeasureString(string? text, Font font, int width, StringFormat? format)
        => MeasureStringCore(text.AsSpan(), text, font, new SizeF(width, 999999f), format, out _, out _);

    /// <summary>Measures the specified text span when drawn with the specified <see cref="Font"/>, maximum width, and formatting.</summary>
    public SizeF MeasureString(ReadOnlySpan<char> text, Font font, int width, StringFormat? format)
        => MeasureStringCore(text, originalString: null, font, new SizeF(width, 999999f), format, out _, out _);

    /// <summary>Measures the specified string when drawn with the specified <see cref="Font"/> in the specified layout area with the specified formatting.</summary>
    public SizeF MeasureString(string? text, Font font, SizeF layoutArea, StringFormat? stringFormat)
        => MeasureStringCore(text.AsSpan(), text, font, layoutArea, stringFormat, out _, out _);

    /// <summary>Measures the specified text span when drawn with the specified <see cref="Font"/> in the specified layout area with the specified formatting.</summary>
    public SizeF MeasureString(ReadOnlySpan<char> text, Font font, SizeF layoutArea, StringFormat? stringFormat)
        => MeasureStringCore(text, originalString: null, font, layoutArea, stringFormat, out _, out _);

    /// <summary>Measures the specified string when drawn with the specified <see cref="Font"/> and returns the number of characters and lines fitted.</summary>
    public SizeF MeasureString(string? text, Font font, SizeF layoutArea, StringFormat? stringFormat, out int charactersFitted, out int linesFilled)
        => MeasureStringCore(text.AsSpan(), text, font, layoutArea, stringFormat, out charactersFitted, out linesFilled);

    /// <summary>Measures the specified text span when drawn with the specified <see cref="Font"/> and returns the number of characters and lines fitted.</summary>
    public SizeF MeasureString(ReadOnlySpan<char> text, Font font, SizeF layoutArea, StringFormat? stringFormat, out int charactersFitted, out int linesFilled)
        => MeasureStringCore(text, originalString: null, font, layoutArea, stringFormat, out charactersFitted, out linesFilled);

    private SizeF MeasureStringCore(
        ReadOnlySpan<char> text,
        string? originalString,
        Font font,
        SizeF layoutArea,
        StringFormat? stringFormat,
        out int charactersFitted,
        out int linesFilled)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(font);
        if (text.IsEmpty)
        {
            charactersFitted = 0;
            linesFilled = 0;
            return SizeF.Empty;
        }

        TextLayoutEngine.LayoutResult result = TextLayoutEngine.Layout(text, font, layoutArea, stringFormat, _dpiY, originalString);
        charactersFitted = result.CharactersFitted;
        linesFilled = result.LinesFilled;
        return result.MeasuredSize;
    }

    /// <summary>Measures the specified text span within the given layout rectangle and returns the number of characters and lines fitted.</summary>
    public SizeF MeasureStringInternal(ReadOnlySpan<char> text, Font font, RectangleF layoutArea, StringFormat? stringFormat, out int charactersFitted, out int linesFilled)
        => MeasureString(text, font, layoutArea.Size, stringFormat, out charactersFitted, out linesFilled);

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

    private bool IsGammaCompositingEnabled()
        => CompositingMode == CompositingMode.SourceOver
            && CompositingQuality is CompositingQuality.HighQuality or CompositingQuality.GammaCorrected;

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
        const float Epsilon = 1e-6f;
        _isPureTranslation = MathF.Abs(m.ScaleX - 1f) < Epsilon
            && MathF.Abs(m.ScaleY - 1f) < Epsilon
            && MathF.Abs(m.SkewX) < Epsilon
            && MathF.Abs(m.SkewY) < Epsilon
            && MathF.Abs(m.Persp0) < Epsilon
            && MathF.Abs(m.Persp1) < Epsilon
            && MathF.Abs(m.Persp2 - 1f) < Epsilon;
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

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ExitHalfPixelShift()
    {
        if (_halfPixelShiftActive)
        {
            _canvas.Restore();
            _halfPixelShiftActive = false;
        }
    }

    private bool EnsureHalfPixelShift()
    {
        if (!ShouldApplyHalfPixelShift())
        {
            ExitHalfPixelShift();
            return false;
        }

        if (_halfPixelShiftActive)
        {
            return true;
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

        _halfPixelShiftActive = true;
        return true;
    }

    private SKPaint AcquireFillPaint(Brush brush, bool isAntialias, out bool ownsPaint)
        => AcquireFillPaint(brush, isAntialias, compensateHalfPixel: false, out ownsPaint, allowGammaCompositing: true);

    private SKPaint AcquireFillPaint(Brush brush, bool isAntialias, bool compensateHalfPixel, out bool ownsPaint, bool allowGammaCompositing = true)
    {
        var context = new FillPaintContext(
            isAntialias,
            compensateHalfPixel,
            GetSamplingOptions(),
            CompositingMode,
            IsGammaCompositingEnabled(),
            allowGammaCompositing);
        return _paintCache.AcquireFillPaint(brush, in context, out ownsPaint);
    }

    private SKPaint AcquireStrokePaint(Pen pen, out bool ownsPaint)
    {
        EnsureMatrixMetrics();
        return _paintCache.AcquireStrokePaint(
            pen,
            IsAntialiasEnabled(),
            _cachedDeviceScale,
            CompositingMode,
            IsGammaCompositingEnabled(),
            out ownsPaint);
    }

    /// <summary>Creates a new <see cref="Graphics"/> from the specified handle to a device context.</summary>
    public static Graphics FromHdc(IntPtr hdc) => FromHdcInternal(hdc);

    /// <summary>Creates a new <see cref="Graphics"/> from the specified handle to a device context and handle to a device.</summary>
    public static Graphics FromHdc(IntPtr hdc, IntPtr hdevice) => FromHdcInternal(hdc);

    /// <summary>Creates a new <see cref="Graphics"/> from the specified handle to a device context.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static Graphics FromHdcInternal(IntPtr hdc)
    {
        (int width, int height, float dpiX, float dpiY) = GdiHandleInterop.GetHdcMetrics(hdc);
        SKSurface surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul), s_defaultSurfaceProperties)
            ?? throw new InvalidOperationException("Failed to create Skia surface for Graphics.FromHdc.");
        GdiHandleInterop.CopyLeasedHdcToSurface(hdc, surface);
        return new Graphics(surface.Canvas, ownsCanvas: false, ownedSurface: surface, dpiX: dpiX, dpiY: dpiY, externalHdc: hdc);
    }

    /// <summary>Creates a new <see cref="Graphics"/> from the specified handle to a window.</summary>
    public static Graphics FromHwnd(IntPtr hwnd) => FromHwndInternal(hwnd);

    /// <summary>Creates a new <see cref="Graphics"/> from the specified handle to a window.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static Graphics FromHwndInternal(IntPtr hwnd)
    {
        (int width, int height, float dpiX, float dpiY) = GdiHandleInterop.GetHwndMetrics(hwnd);
        SKSurface surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul), s_defaultSurfaceProperties)
            ?? throw new InvalidOperationException("Failed to create Skia surface for Graphics.FromHwnd.");
        return new Graphics(surface.Canvas, ownsCanvas: false, ownedSurface: surface, dpiX: dpiX, dpiY: dpiY);
    }

    /// <summary>Gets a handle to the current Windows halftone palette.</summary>
    public static IntPtr GetHalftonePalette() => GdiHandleInterop.GetHalftonePalette();

    /// <summary>Releases a device context handle obtained by a previous call to GetHdc.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void ReleaseHdcInternal(IntPtr hdc)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (hdc == IntPtr.Zero)
        {
            return;
        }

        if (_activeHdc == hdc)
        {
            _activeHdc = 0;
        }

        GdiHandleInterop.ReleaseHdc(hdc);
    }

    /// <summary>Allows an object to try to free resources and perform other cleanup operations before it is reclaimed by garbage collection.</summary>
    ~Graphics() => Dispose();

    /// <summary>Releases all resources used by this <see cref="Graphics"/>.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _halfPixelShiftActive = false;
        if (_activeHdc != 0)
        {
            nint hdc = _activeHdc;
            _activeHdc = 0;
            GdiHandleInterop.ReleaseHdc(hdc);
        }

        if (_externalHdc != 0 && _ownedSurface is not null)
        {
            _canvas.Flush();
            GdiHandleInterop.BlitSurfaceToHdc(_ownedSurface, _externalHdc);
        }

        if (_targetImage is Metafile mf)
        {
            mf.FlushRecordingIfNeeded();
        }

        _targetImage?.InvalidateCachedImage();
        _paintCache.Dispose();
        _ownDeviceClipPath?.Dispose();
        _ownDeviceClipPath = null;
        _knownOwnDeviceClipRect = null;
        _cachedClipAlphaMask?.Dispose();
        _cachedClipAlphaMask = null;
        _clipMaskValid = false;
        _containerClipPath?.Dispose();
        _containerClipPath = null;
        if (_stateStack is not null)
        {
            for (int i = 0; i < _stateStack.Count; i++)
            {
                _stateStack[i].DisposePaths();
            }

            _stateStack.Clear();
            _stateStack = null;
        }
        if (_ownsCanvas)
        {
            _canvas.Dispose();
        }
        else if (_canvas.SaveCount > _baseSaveCount)
        {
            _canvas.RestoreToCount(_baseSaveCount);
        }
        _ownedSurface?.Dispose();
        GC.SuppressFinalize(this);
    }
}
