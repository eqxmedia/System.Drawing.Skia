using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace DrawingShowcase.Controls;

public sealed class InspectableImageControl : Control
{
    private Bitmap? _bitmap;
    private double _zoom;

    public event Action<int, int>? PixelHovered;
    public event Action? PixelExited;

    public Bitmap? Source
    {
        get => _bitmap;
        set
        {
            _bitmap = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>0 = Fit to container, otherwise explicit zoom factor (1.0, 2.0, etc.).</summary>
    public double Zoom
    {
        get => _zoom;
        set
        {
            if (Math.Abs(_zoom - value) > 0.001)
            {
                _zoom = value;
                InvalidateMeasure();
                InvalidateVisual();
            }
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (_bitmap is null)
        {
            return new Size(320, 240);
        }

        if (_zoom > 0.01)
        {
            return new Size(_bitmap.Size.Width * _zoom, _bitmap.Size.Height * _zoom);
        }

        double maxW = double.IsInfinity(availableSize.Width) ? _bitmap.Size.Width : availableSize.Width;
        double maxH = double.IsInfinity(availableSize.Height) ? _bitmap.Size.Height : availableSize.Height;
        if (maxW <= 0 || maxH <= 0)
        {
            return _bitmap.Size;
        }

        double scale = Math.Min(maxW / _bitmap.Size.Width, maxH / _bitmap.Size.Height);
        scale = Math.Min(scale, 2.0);
        return new Size(_bitmap.Size.Width * scale, _bitmap.Size.Height * scale);
    }

    private Rect ComputeDrawRect()
    {
        if (_bitmap is null || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return default;
        }

        double imgW = _bitmap.Size.Width;
        double imgH = _bitmap.Size.Height;
        double scale = _zoom > 0.01
            ? _zoom
            : Math.Min(Bounds.Width / imgW, Bounds.Height / imgH);

        double dw = imgW * scale;
        double dh = imgH * scale;
        double dx = (Bounds.Width - dw) * 0.5;
        double dy = (Bounds.Height - dh) * 0.5;
        return new Rect(dx, dy, dw, dh);
    }

    public override void Render(DrawingContext context)
    {
        if (_bitmap is null)
        {
            return;
        }

        var drawRect = ComputeDrawRect();
        if (drawRect.Width <= 0 || drawRect.Height <= 0)
        {
            return;
        }

        context.DrawImage(_bitmap, new Rect(_bitmap.Size), drawRect);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_bitmap is null)
        {
            return;
        }

        var drawRect = ComputeDrawRect();
        var pos = e.GetPosition(this);
        if (!drawRect.Contains(pos) || drawRect.Width <= 0 || drawRect.Height <= 0)
        {
            PixelExited?.Invoke();
            return;
        }

        int px = (int)((pos.X - drawRect.X) / drawRect.Width * _bitmap.PixelSize.Width);
        int py = (int)((pos.Y - drawRect.Y) / drawRect.Height * _bitmap.PixelSize.Height);
        px = Math.Clamp(px, 0, _bitmap.PixelSize.Width - 1);
        py = Math.Clamp(py, 0, _bitmap.PixelSize.Height - 1);
        PixelHovered?.Invoke(px, py);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        PixelExited?.Invoke();
    }
}
