using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using WeatherDashboard.Core;

namespace WeatherDashboard;

public sealed class WeatherCanvasControl : Control
{
    private readonly IWeatherDashboardEngine _skiaEngine;
    private readonly IWeatherDashboardEngine? _nativeEngine;
    private WriteableBitmap? _bitmap;
    private byte[]? _compositeBuffer;
    private RenderedDashboardFrame? _lastFrame;
    private WeatherSnapshot _snapshot;
    private readonly DashboardInteractionState _state;
    private readonly Stopwatch _fpsWatch = Stopwatch.StartNew();
    private int _frameCount;
    private double _lastFpsSampleSec;

    public WeatherCanvasControl(
        IWeatherDashboardEngine skiaEngine,
        IWeatherDashboardEngine? nativeEngine,
        WeatherSnapshot initialSnapshot,
        DashboardInteractionState state)
    {
        _skiaEngine = skiaEngine;
        _nativeEngine = nativeEngine;
        _snapshot = initialSnapshot;
        _state = state;
        Focusable = true;
    }

    public event Action<DashboardHitAction, int, string?>? ActionInvoked;

    public void UpdateSnapshot(WeatherSnapshot snapshot)
    {
        _snapshot = snapshot;
        InvalidateVisual();
    }

    public void TickAnimation(float deltaSeconds)
    {
        _state.AnimationTime += deltaSeconds;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        int width = Math.Max(320, (int)Math.Round(Bounds.Width));
        int height = Math.Max(240, (int)Math.Round(Bounds.Height));

        byte[] displayPixels;
        if (_state.EngineKind == WeatherEngineKind.SplitCompare && _nativeEngine is not null)
        {
            var gdiFrame = _nativeEngine.Render(_snapshot, _state, width, height);
            var skiaFrame = _skiaEngine.Render(_snapshot, _state, width, height);
            _state.LastGdiMs = gdiFrame.ElapsedMs;
            _state.LastSkiaMs = skiaFrame.ElapsedMs;
            _lastFrame = skiaFrame;
            displayPixels = CompositeSplit(gdiFrame.BgraPixels, skiaFrame.BgraPixels, width, height, _state.SplitCurtainRatio, out double matchPct);
            _state.LastSplitMatchPercent = matchPct;
        }
        else if (_state.EngineKind == WeatherEngineKind.NativeGdiPlus && _nativeEngine is not null)
        {
            var frame = _nativeEngine.Render(_snapshot, _state, width, height);
            _state.LastGdiMs = frame.ElapsedMs;
            _lastFrame = frame;
            displayPixels = frame.BgraPixels;
        }
        else
        {
            var frame = _skiaEngine.Render(_snapshot, _state, width, height);
            _state.LastSkiaMs = frame.ElapsedMs;
            _lastFrame = frame;
            displayPixels = frame.BgraPixels;
        }

        UpdateFps();
        EnsureBitmap(width, height);
        BlitPixels(displayPixels, width, height);

        if (_bitmap is not null)
        {
            context.DrawImage(_bitmap, new Rect(0, 0, Bounds.Width, Bounds.Height));
        }

        // Draw crisp split divider line & engine labels in SplitCompare mode
        if (_state.EngineKind == WeatherEngineKind.SplitCompare && _nativeEngine is not null)
        {
            double splitX = Math.Clamp(_state.SplitCurtainRatio, 0.08f, 0.92f) * Bounds.Width;
            var pen = new Pen(new SolidColorBrush(Color.FromRgb(250, 204, 21)), 2.0);
            context.DrawLine(pen, new Point(splitX, 0), new Point(splitX, Bounds.Height));

            var handleRect = new Rect(splitX - 11, Bounds.Height * 0.5 - 22, 22, 44);
            context.DrawRectangle(new SolidColorBrush(Color.FromArgb(235, 15, 23, 42)), pen, handleRect, 11, 11);
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var pos = e.GetPosition(this);
        _state.MouseX = (float)pos.X;
        _state.MouseY = (float)pos.Y;

        if (_state.IsDraggingSplitCurtain && Bounds.Width > 1)
        {
            _state.SplitCurtainRatio = (float)Math.Clamp(pos.X / Bounds.Width, 0.08, 0.92);
            Cursor = new Cursor(StandardCursorType.SizeWestEast);
            InvalidateVisual();
            return;
        }

        UpdateHoverState((float)pos.X, (float)pos.Y);
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        var pos = e.GetPosition(this);
        float px = (float)pos.X;
        float py = (float)pos.Y;

        if (_state.EngineKind == WeatherEngineKind.SplitCompare && _nativeEngine is not null)
        {
            float splitX = _state.SplitCurtainRatio * (float)Bounds.Width;
            if (MathF.Abs(px - splitX) <= 14f)
            {
                _state.IsDraggingSplitCurtain = true;
                e.Pointer.Capture(this);
                Cursor = new Cursor(StandardCursorType.SizeWestEast);
                return;
            }
        }

        if (_lastFrame is not null)
        {
            for (int i = _lastFrame.HitRegions.Count - 1; i >= 0; i--)
            {
                var region = _lastFrame.HitRegions[i];
                if (region.Contains(px, py))
                {
                    ActionInvoked?.Invoke(region.Action, region.PayloadIndex, region.PayloadText);
                    InvalidateVisual();
                    return;
                }
            }
        }

        if (_state.IsSearchFocused)
        {
            _state.IsSearchFocused = false;
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_state.IsDraggingSplitCurtain)
        {
            _state.IsDraggingSplitCurtain = false;
            e.Pointer.Capture(null);
            UpdateHoverState((float)e.GetPosition(this).X, (float)e.GetPosition(this).Y);
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _state.HoveredAction = DashboardHitAction.None;
        _state.HoveredPayloadIndex = -1;
        _state.HoveredHourIndex = -1;
        Cursor = Cursor.Default;
        InvalidateVisual();
    }

    private void UpdateHoverState(float px, float py)
    {
        _state.HoveredAction = DashboardHitAction.None;
        _state.HoveredPayloadIndex = -1;
        _state.HoveredHourIndex = -1;

        if (_state.EngineKind == WeatherEngineKind.SplitCompare && _nativeEngine is not null)
        {
            float splitX = _state.SplitCurtainRatio * (float)Bounds.Width;
            if (MathF.Abs(px - splitX) <= 12f)
            {
                Cursor = new Cursor(StandardCursorType.SizeWestEast);
                return;
            }
        }

        if (_lastFrame is null)
        {
            Cursor = Cursor.Default;
            return;
        }

        for (int i = _lastFrame.HitRegions.Count - 1; i >= 0; i--)
        {
            var region = _lastFrame.HitRegions[i];
            if (region.Contains(px, py))
            {
                _state.HoveredAction = region.Action;
                _state.HoveredPayloadIndex = region.PayloadIndex;
                Cursor = region.Action == DashboardHitAction.FocusSearch
                    ? new Cursor(StandardCursorType.Ibeam)
                    : new Cursor(StandardCursorType.Hand);
                return;
            }
        }

        // Check hourly chart hover
        if (_lastFrame.HourlyPointCount >= 2 &&
            px >= _lastFrame.HourlyPlotLeft - 8f &&
            px <= _lastFrame.HourlyPlotLeft + _lastFrame.HourlyPlotWidth + 8f &&
            py >= _lastFrame.HourlyPlotTop - 8f &&
            py <= _lastFrame.HourlyPlotTop + _lastFrame.HourlyPlotHeight + 8f)
        {
            float frac = Math.Clamp((px - _lastFrame.HourlyPlotLeft) / MathF.Max(1f, _lastFrame.HourlyPlotWidth), 0f, 1f);
            _state.HoveredHourIndex = (int)MathF.Round(frac * (_lastFrame.HourlyPointCount - 1));
            Cursor = new Cursor(StandardCursorType.Cross);
            return;
        }

        Cursor = Cursor.Default;
    }

    private byte[] CompositeSplit(byte[] gdiPixels, byte[] skiaPixels, int width, int height, float splitRatio, out double matchPercent)
    {
        int totalBytes = width * height * 4;
        if (_compositeBuffer is null || _compositeBuffer.Length != totalBytes)
        {
            _compositeBuffer = new byte[totalBytes];
        }

        int splitCol = Math.Clamp((int)MathF.Round(width * splitRatio), 0, width);
        int rowBytes = width * 4;
        int leftBytes = splitCol * 4;
        int rightBytes = rowBytes - leftBytes;

        for (int y = 0; y < height; y++)
        {
            int rowOff = y * rowBytes;
            if (leftBytes > 0)
            {
                Buffer.BlockCopy(gdiPixels, rowOff, _compositeBuffer, rowOff, leftBytes);
            }
            if (rightBytes > 0)
            {
                Buffer.BlockCopy(skiaPixels, rowOff + leftBytes, _compositeBuffer, rowOff + leftBytes, rightBytes);
            }
        }

        // Sample pixel parity across every 4th pixel for zero-overhead live parity readout
        int matched = 0;
        int sampled = 0;
        for (int i = 0; i < totalBytes; i += 16)
        {
            int d = Math.Max(
                Math.Max(Math.Abs(skiaPixels[i] - gdiPixels[i]), Math.Abs(skiaPixels[i + 1] - gdiPixels[i + 1])),
                Math.Abs(skiaPixels[i + 2] - gdiPixels[i + 2]));
            sampled++;
            if (d <= 12)
            {
                matched++;
            }
        }

        matchPercent = sampled > 0 ? (matched * 100.0 / sampled) : 100.0;
        return _compositeBuffer;
    }

    private void EnsureBitmap(int width, int height)
    {
        if (_bitmap is not null && _bitmap.PixelSize.Width == width && _bitmap.PixelSize.Height == height)
        {
            return;
        }

        _bitmap?.Dispose();
        _bitmap = new WriteableBitmap(
            new PixelSize(width, height),
            new Vector(96, 96),
            PixelFormat.Bgra8888,
            AlphaFormat.Premul);
    }

    private void BlitPixels(byte[] bgraPixels, int width, int height)
    {
        if (_bitmap is null)
        {
            return;
        }

        using var fb = _bitmap.Lock();
        int srcStride = width * 4;
        int copyBytes = Math.Min(srcStride, fb.RowBytes);
        for (int y = 0; y < height; y++)
        {
            Marshal.Copy(bgraPixels, y * srcStride, fb.Address + y * fb.RowBytes, copyBytes);
        }
    }

    private void UpdateFps()
    {
        _frameCount++;
        double now = _fpsWatch.Elapsed.TotalSeconds;
        double elapsed = now - _lastFpsSampleSec;
        if (elapsed >= 0.5)
        {
            _state.CurrentFps = _frameCount / elapsed;
            _frameCount = 0;
            _lastFpsSampleSec = now;
        }
    }
}
