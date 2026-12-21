using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace TypographyStudio.Controls;

public sealed class InspectableImageControl : Control
{
    private Bitmap? _bitmap;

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

    protected override Size MeasureOverride(Size availableSize)
    {
        if (_bitmap is null) return new Size(320, 240);
        double maxW = double.IsInfinity(availableSize.Width) ? _bitmap.Size.Width : availableSize.Width;
        double maxH = double.IsInfinity(availableSize.Height) ? _bitmap.Size.Height : availableSize.Height;
        if (maxW <= 0 || maxH <= 0) return _bitmap.Size;
        double scale = Math.Min(Math.Min(maxW / _bitmap.Size.Width, maxH / _bitmap.Size.Height), 2.0);
        return new Size(_bitmap.Size.Width * scale, _bitmap.Size.Height * scale);
    }

    private Rect ComputeDrawRect()
    {
        if (_bitmap is null || Bounds.Width <= 0 || Bounds.Height <= 0) return default;
        double scale = Math.Min(Bounds.Width / _bitmap.Size.Width, Bounds.Height / _bitmap.Size.Height);
        double dw = _bitmap.Size.Width * scale;
        double dh = _bitmap.Size.Height * scale;
        return new Rect((Bounds.Width - dw) * 0.5, (Bounds.Height - dh) * 0.5, dw, dh);
    }

    public override void Render(DrawingContext context)
    {
        if (_bitmap is null) return;
        var rect = ComputeDrawRect();
        if (rect.Width > 0 && rect.Height > 0)
        {
            context.DrawImage(_bitmap, new Rect(_bitmap.Size), rect);
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_bitmap is null) return;
        var rect = ComputeDrawRect();
        var pos = e.GetPosition(this);
        if (!rect.Contains(pos) || rect.Width <= 0 || rect.Height <= 0)
        {
            PixelExited?.Invoke();
            return;
        }

        int px = Math.Clamp((int)((pos.X - rect.X) / rect.Width * _bitmap.PixelSize.Width), 0, _bitmap.PixelSize.Width - 1);
        int py = Math.Clamp((int)((pos.Y - rect.Y) / rect.Height * _bitmap.PixelSize.Height), 0, _bitmap.PixelSize.Height - 1);
        PixelHovered?.Invoke(px, py);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        PixelExited?.Invoke();
    }
}
