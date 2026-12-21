using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using WeatherDashboard.Core;
using WeatherDashboard.Engine.Skia;
#if HAS_NATIVE_GDIPLUS
using WeatherDashboard.Engine.Common;
#endif

namespace WeatherDashboard;

public sealed class MainWindow : Window
{
    private readonly WeatherApiClient _apiClient = new();
    private readonly DashboardInteractionState _state = new();
    private readonly WeatherCanvasControl _canvas;
    private readonly DispatcherTimer _animTimer;
    private readonly DispatcherTimer _autoRefreshTimer;
    private WeatherLocation? _currentLocation;
    private CancellationTokenSource? _fetchCts;

    public MainWindow()
    {
        Title = "ATMOS — Live System.Drawing Weather Dashboard (Skia Shim ↔ Native GDI+)";
        Width = 1280;
        Height = 800;
        MinWidth = 920;
        MinHeight = 620;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var skiaEngine = new SkiaWeatherDashboardEngine();
        IWeatherDashboardEngine? nativeEngine = null;
#if HAS_NATIVE_GDIPLUS
        if (OperatingSystem.IsWindows())
        {
            nativeEngine = new CommonWeatherDashboardEngine();
            _state.IsNativeGdiAvailable = true;
        }
#endif

        var initialSnapshot = FallbackWeatherFactory.CreateLoadingOrOfflineSnapshot();
        _canvas = new WeatherCanvasControl(skiaEngine, nativeEngine, initialSnapshot, _state);
        _canvas.ActionInvoked += OnDashboardAction;
        Content = _canvas;

        _animTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(33), // ~30 FPS smooth ambient animation
        };
        _animTimer.Tick += (_, _) => _canvas.TickAnimation(0.033f);
        _animTimer.Start();

        _autoRefreshTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMinutes(10),
        };
        _autoRefreshTimer.Tick += (_, _) => _ = RefreshCurrentLocationWeatherAsync();
        _autoRefreshTimer.Start();

        Opened += (_, _) =>
        {
            _canvas.Focus();
            _ = DetectAndLoadCurrentLocationAsync();
        };

        Closed += (_, _) =>
        {
            _animTimer.Stop();
            _autoRefreshTimer.Stop();
            _fetchCts?.Cancel();
            _fetchCts?.Dispose();
            _apiClient.Dispose();
        };
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (!_state.IsSearchFocused || string.IsNullOrEmpty(e.Text))
        {
            return;
        }

        foreach (char ch in e.Text)
        {
            if (!char.IsControl(ch) && _state.SearchQuery.Length < 40)
            {
                _state.SearchQuery += ch;
            }
        }

        _canvas.InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (_state.IsSearchFocused)
        {
            if (e.Key == Key.Escape)
            {
                _state.IsSearchFocused = false;
                _canvas.InvalidateVisual();
                e.Handled = true;
            }
            else if (e.Key == Key.Back && _state.SearchQuery.Length > 0)
            {
                _state.SearchQuery = _state.SearchQuery[..^1];
                _canvas.InvalidateVisual();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                string query = _state.SearchQuery.Trim();
                _state.IsSearchFocused = false;
                if (!string.IsNullOrEmpty(query))
                {
                    _ = SearchAndLoadCityAsync(query);
                }
                _canvas.InvalidateVisual();
                e.Handled = true;
            }

            return;
        }

        switch (e.Key)
        {
            case Key.E:
                CycleEngine();
                e.Handled = true;
                break;
            case Key.U:
                _state.Unit = _state.Unit == TemperatureUnit.Celsius ? TemperatureUnit.Fahrenheit : TemperatureUnit.Celsius;
                _canvas.InvalidateVisual();
                e.Handled = true;
                break;
            case Key.R:
                _ = RefreshCurrentLocationWeatherAsync();
                e.Handled = true;
                break;
            case Key.L:
                _ = DetectAndLoadCurrentLocationAsync();
                e.Handled = true;
                break;
            case Key.OemQuestion: // '/' key
                _state.IsSearchFocused = true;
                _state.SearchQuery = string.Empty;
                _canvas.InvalidateVisual();
                e.Handled = true;
                break;
            case >= Key.D1 and <= Key.D5:
                int presetIdx = e.Key - Key.D1;
                if (presetIdx < FallbackWeatherFactory.PresetCities.Count)
                {
                    _ = LoadLocationWeatherAsync(FallbackWeatherFactory.PresetCities[presetIdx]);
                }
                e.Handled = true;
                break;
        }
    }

    private void OnDashboardAction(DashboardHitAction action, int payloadIndex, string? payloadText)
    {
        switch (action)
        {
            case DashboardHitAction.SelectSkiaEngine:
                _state.EngineKind = WeatherEngineKind.SkiaShim;
                break;
            case DashboardHitAction.SelectNativeEngine when _state.IsNativeGdiAvailable:
                _state.EngineKind = WeatherEngineKind.NativeGdiPlus;
                break;
            case DashboardHitAction.SelectSplitCompare when _state.IsNativeGdiAvailable:
                _state.EngineKind = WeatherEngineKind.SplitCompare;
                break;
            case DashboardHitAction.SelectCelsius:
                _state.Unit = TemperatureUnit.Celsius;
                break;
            case DashboardHitAction.SelectFahrenheit:
                _state.Unit = TemperatureUnit.Fahrenheit;
                break;
            case DashboardHitAction.RefreshWeather:
                _ = RefreshCurrentLocationWeatherAsync();
                break;
            case DashboardHitAction.AutoLocate:
                _ = DetectAndLoadCurrentLocationAsync();
                break;
            case DashboardHitAction.FocusSearch:
                _state.IsSearchFocused = true;
                break;
            case DashboardHitAction.SelectPresetCity when payloadIndex >= 0 && payloadIndex < FallbackWeatherFactory.PresetCities.Count:
                _state.IsSearchFocused = false;
                _ = LoadLocationWeatherAsync(FallbackWeatherFactory.PresetCities[payloadIndex]);
                break;
            case DashboardHitAction.SelectDay when payloadIndex >= 0:
                _state.SelectedDayIndex = payloadIndex;
                break;
        }
    }

    private void CycleEngine()
    {
        if (!_state.IsNativeGdiAvailable)
        {
            return;
        }

        _state.EngineKind = _state.EngineKind switch
        {
            WeatherEngineKind.SkiaShim => WeatherEngineKind.NativeGdiPlus,
            WeatherEngineKind.NativeGdiPlus => WeatherEngineKind.SplitCompare,
            _ => WeatherEngineKind.SkiaShim,
        };
        _canvas.InvalidateVisual();
    }

    private CancellationToken ResetFetchCancellation()
    {
        _fetchCts?.Cancel();
        _fetchCts?.Dispose();
        _fetchCts = new CancellationTokenSource();
        return _fetchCts.Token;
    }

    private async Task DetectAndLoadCurrentLocationAsync()
    {
        var ct = ResetFetchCancellation();
        _state.IsLoading = true;
        _state.StatusMessage = "Detecting your current location...";
        _canvas.InvalidateVisual();

        try
        {
            var detected = await _apiClient.DetectCurrentLocationAsync(ct);
            var target = detected ?? FallbackWeatherFactory.PresetCities[0];
            _state.StatusMessage = detected is not null
                ? $"Located {detected.City} · Fetching live forecast..."
                : "IP geolocation unavailable · Loading Amsterdam...";
            _canvas.InvalidateVisual();

            await LoadLocationWeatherInternalAsync(target, ct);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _state.IsLoading = false;
            _state.StatusMessage = $"Offline fallback ({ex.Message})";
            _canvas.UpdateSnapshot(FallbackWeatherFactory.CreateLoadingOrOfflineSnapshot(_currentLocation, "Offline Fallback"));
        }
    }

    private async Task SearchAndLoadCityAsync(string query)
    {
        var ct = ResetFetchCancellation();
        _state.IsLoading = true;
        _state.StatusMessage = $"Searching '{query}'...";
        _canvas.InvalidateVisual();

        try
        {
            var found = await _apiClient.SearchCityAsync(query, ct);
            if (found is null)
            {
                _state.IsLoading = false;
                _state.StatusMessage = $"City '{query}' not found";
                _canvas.InvalidateVisual();
                return;
            }

            _state.SearchQuery = found.City;
            await LoadLocationWeatherInternalAsync(found, ct);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _state.IsLoading = false;
            _state.StatusMessage = $"Search failed: {ex.Message}";
            _canvas.InvalidateVisual();
        }
    }

    private async Task RefreshCurrentLocationWeatherAsync()
    {
        if (_currentLocation is null)
        {
            await DetectAndLoadCurrentLocationAsync();
            return;
        }

        await LoadLocationWeatherAsync(_currentLocation);
    }

    private async Task LoadLocationWeatherAsync(WeatherLocation location)
    {
        var ct = ResetFetchCancellation();
        _state.IsLoading = true;
        _state.StatusMessage = $"Fetching live weather for {location.City}...";
        _canvas.InvalidateVisual();

        try
        {
            await LoadLocationWeatherInternalAsync(location, ct);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _state.IsLoading = false;
            _state.StatusMessage = $"Offline fallback ({ex.Message})";
            _canvas.UpdateSnapshot(FallbackWeatherFactory.CreateLoadingOrOfflineSnapshot(location, "Offline Fallback"));
        }
    }

    private async Task LoadLocationWeatherInternalAsync(WeatherLocation location, CancellationToken ct)
    {
        _currentLocation = location;
        var snapshot = await _apiClient.FetchWeatherAsync(location, ct);
        _state.IsLoading = false;
        _state.SelectedDayIndex = 0;
        _state.StatusMessage = "Live telemetry active";
        _canvas.UpdateSnapshot(snapshot);
    }
}
