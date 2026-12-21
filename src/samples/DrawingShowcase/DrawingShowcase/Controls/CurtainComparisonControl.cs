using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;

namespace DrawingShowcase.Controls;

public sealed class CurtainComparisonControl : Control
{
    private static readonly IBrush DividerBrush = new ImmutableSolidColorBrush(Color.FromRgb(99, 102, 241));
    private static readonly IBrush HandleFillBrush = new ImmutableSolidColorBrush(Color.FromRgb(15, 23, 42));
    private static readonly IBrush PillBgBrush = new ImmutableSolidColorBrush(Color.FromArgb(215, 15, 23, 42));
    private static readonly IBrush PillTextBrush = new ImmutableSolidColorBrush(Color.FromRgb(241, 245, 249));
    private static readonly IPen HandlePen = new Pen(DividerBrush, 2.0);
    private static readonly Typeface PillTypeface = new("Inter, Segoe UI, Arial", FontStyle.Normal, FontWeight.SemiBold);

    private Bitmap? _leftBitmap;
    private Bitmap? _rightBitmap;
    private double _splitRatio = 0.5;
    private bool _dragging;

    public event Action<int, int>? PixelHovered;
    public event Action? PixelExited;

    public CurtainComparisonControl()
    {
        Cursor = new Cursor(StandardCursorType.SizeWestEast);
    }

    public Bitmap? LeftBitmap
    {
        get => _leftBitmap;
        set
        {
            _leftBitmap = value;
            InvalidateVisual();
        }
    }

    public Bitmap? RightBitmap
    {
        get => _rightBitmap;
        set
        {
            _rightBitmap = value;
            InvalidateVisual();
        }
    }

    public string LeftLabel { get; set; } = "System.Drawing.Common (GDI+)";
    public string RightLabel { get; set; } = "System.Drawing.Skia";

    private Rect ComputeDrawRect()
    {
        var bmp = _rightBitmap ?? _leftBitmap;
        if (bmp is null || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return default;
        }

        double scale = Math.Min(Bounds.Width / bmp.Size.Width, Bounds.Height / bmp.Size.Height);
        double dw = bmp.Size.Width * scale;
        double dh = bmp.Size.Height * scale;
        return new Rect((Bounds.Width - dw) * 0.5, (Bounds.Height - dh) * 0.5, dw, dh);
    }

    public override void Render(DrawingContext context)
    {
        var drawRect = ComputeDrawRect();
        if (drawRect.Width <= 0 || drawRect.Height <= 0)
        {
            return;
        }

        double splitX = drawRect.X + drawRect.Width * _splitRatio;

        if (_leftBitmap is not null)
        {
            var leftClip = new Rect(drawRect.X, drawRect.Y, Math.Max(0, splitX - drawRect.X), drawRect.Height);
            using (context.PushClip(leftClip))
            {
                context.DrawImage(_leftBitmap, new Rect(_leftBitmap.Size), drawRect);
            }
        }

        if (_rightBitmap is not null)
        {
            var rightClip = new Rect(splitX, drawRect.Y, Math.Max(0, drawRect.Right - splitX), drawRect.Height);
            using (context.PushClip(rightClip))
            {
                context.DrawImage(_rightBitmap, new Rect(_rightBitmap.Size), drawRect);
            }
        }

        // Divider line + circular grab handle
        context.FillRectangle(DividerBrush, new Rect(splitX - 1.5, drawRect.Y, 3, drawRect.Height));
        double cy = drawRect.Y + drawRect.Height * 0.5;
        context.DrawEllipse(HandleFillBrush, HandlePen, new Point(splitX, cy), 16, 16);

        var arrows = new FormattedText("↔", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, PillTypeface, 14, PillTextBrush);
        context.DrawText(arrows, new Point(splitX - arrows.Width * 0.5, cy - arrows.Height * 0.5 - 1));

        // Floating corner pills
        DrawPill(context, LeftLabel, new Point(drawRect.X + 10, drawRect.Y + 10), alignRight: false);
        DrawPill(context, RightLabel, new Point(drawRect.Right - 10, drawRect.Y + 10), alignRight: true);
    }

    private static void DrawPill(DrawingContext context, string text, Point anchor, bool alignRight)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, PillTypeface, 11, PillTextBrush);
        double pw = ft.Width + 16;
        double ph = ft.Height + 8;
        double x = alignRight ? anchor.X - pw : anchor.X;
        var rect = new Rect(x, anchor.Y, pw, ph);
        context.DrawRectangle(PillBgBrush, null, rect, 6, 6);
        context.DrawText(ft, new Point(rect.X + 8, rect.Y + 4));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _dragging = true;
        e.Pointer.Capture(this);
        UpdateSplit(e.GetPosition(this));
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var pos = e.GetPosition(this);
        if (_dragging)
        {
            UpdateSplit(pos);
        }

        var bmp = _rightBitmap ?? _leftBitmap;
        var drawRect = ComputeDrawRect();
        if (bmp is not null && drawRect.Contains(pos))
        {
            int px = Math.Clamp((int)((pos.X - drawRect.X) / drawRect.Width * bmp.PixelSize.Width), 0, bmp.PixelSize.Width - 1);
            int py = Math.Clamp((int)((pos.Y - drawRect.Y) / drawRect.Height * bmp.PixelSize.Height), 0, bmp.PixelSize.Height - 1);
            PixelHovered?.Invoke(px, py);
        }
        else
        {
            PixelExited?.Invoke();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = false;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (!_dragging)
        {
            PixelExited?.Invoke();
        }
    }

    private void UpdateSplit(Point pos)
    {
        var drawRect = ComputeDrawRect();
        if (drawRect.Width <= 0) return;
        _splitRatio = Math.Clamp((pos.X - drawRect.X) / drawRect.Width, 0.02, 0.98);
        InvalidateVisual();
    }
}
