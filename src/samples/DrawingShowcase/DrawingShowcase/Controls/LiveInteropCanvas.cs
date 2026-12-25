using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Styling;
using Avalonia.Threading;
using DrawingShowcase.Engine.Skia;

namespace DrawingShowcase.Controls;

/// <summary>
/// Live 60fps Avalonia control that draws directly onto Avalonia's SkiaSharp canvas
/// via <see cref="SkiaDrawingEngine.RenderLiveInteropRadar"/> (using <c>skCanvas.ToGraphics()</c>)
/// with zero intermediate bitmap copies.
/// </summary>
public sealed class LiveInteropCanvas : Control
{
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private Point _pointer = new(320, 220);
    private bool _hasPointer;
    private bool _running;

    public LiveInteropCanvas()
    {
        ClipToBounds = true;
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, (_, _) => InvalidateVisual());
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public bool IsAnimationRunning
    {
        get => _running;
        set
        {
            _running = value;
            if (value) _timer.Start();
            else _timer.Stop();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_running) _timer.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _timer.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        _pointer = e.GetPosition(this);
        _hasPointer = true;
        if (!_running) InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        if (Bounds.Width <= 0 || Bounds.Height <= 0) return;
        float t = (float)_clock.Elapsed.TotalSeconds;
        var ptr = _hasPointer ? _pointer : new Point(Bounds.Width * 0.5, Bounds.Height * 0.5);
        bool darkTheme = ActualThemeVariant != ThemeVariant.Light;
        context.Custom(new InteropDrawOperation(new Rect(0, 0, Bounds.Width, Bounds.Height), t, ptr, darkTheme));
    }

    private sealed class InteropDrawOperation : ICustomDrawOperation
    {
        private readonly float _time;
        private readonly Point _pointer;
        private readonly bool _darkTheme;

        public InteropDrawOperation(Rect bounds, float time, Point pointer, bool darkTheme)
        {
            Bounds = bounds;
            _time = time;
            _pointer = pointer;
            _darkTheme = darkTheme;
        }

        public Rect Bounds { get; }
        public void Dispose() { }
        public bool HitTest(Point p) => false;
        public bool Equals(ICustomDrawOperation? other) => false;

        public void Render(ImmediateDrawingContext context)
        {
            var leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (leaseFeature is null) return;

            using var lease = leaseFeature.Lease();
            var skCanvas = lease.SkCanvas;
            skCanvas.Save();
            try
            {
                skCanvas.ClipRect(new SkiaSharp.SKRect(0, 0, (float)Bounds.Width, (float)Bounds.Height));
                SkiaDrawingEngine.RenderLiveInteropRadar(skCanvas, (float)Bounds.Width, (float)Bounds.Height, _time, (float)_pointer.X, (float)_pointer.Y, _darkTheme);
            }
            finally
            {
                skCanvas.Restore();
            }
        }
    }
}
