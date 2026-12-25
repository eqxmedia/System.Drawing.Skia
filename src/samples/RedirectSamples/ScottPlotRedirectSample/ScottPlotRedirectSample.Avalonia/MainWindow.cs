using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using RedirectSample.Common;

namespace ScottPlotRedirectSample.Avalonia;

internal sealed class MainWindow : Window
{
    private static readonly string[] s_chartNames =
    [
        "Harmonic Signal Comparison",
        "Quarterly Throughput (Bar Chart)",
        "Telemetry Scatter & Trend",
        "Financial Candlesticks (OHLC)",
        "Platform Share (Donut / Pie)",
        "Multi-Axis Radar / Spider",
        "2D Interference Heatmap",
        "Radial KPI Gauges"
    ];

    private readonly SkiaDrawingLoadContext _skiaContext;
    private readonly ChartPluginHost _skiaHost;
    private readonly ComboBox _chartSelector;
    private readonly Button _playPauseButton;
    private readonly Button _randomizeButton;
    private readonly TextBlock _paramLabel;
    private readonly Slider _paramSlider;
    private readonly TextBlock _statusText;
    private readonly Image _chartImage;
    private readonly Border _imageHost;
    private readonly DispatcherTimer _timer;

    private bool _isPlaying = true;
    private bool _isUpdatingSlider;
    private double _phase;
    private int _seed = 42;
    private Bitmap? _currentBitmap;

    public MainWindow(string pluginPath, string facadePath)
    {
        Title = "ScottPlot 4 (System.Drawing.Common) Redirected to System.Drawing.Skia - Avalonia Sample";
        Width = 980;
        Height = 680;
        MinWidth = 720;
        MinHeight = 500;
        Background = new SolidColorBrush(Color.FromRgb(245, 247, 250));

        _skiaContext = new SkiaDrawingLoadContext(pluginPath, facadePath);
        Assembly skiaPlugin = _skiaContext.LoadFromAssemblyPath(pluginPath);
        _skiaHost = new ChartPluginHost(skiaPlugin);

        _chartSelector = new ComboBox
        {
            ItemsSource = s_chartNames,
            SelectedIndex = 0,
            Width = 260,
            VerticalAlignment = VerticalAlignment.Center
        };
        _chartSelector.SelectionChanged += (_, _) => OnChartChanged();

        _playPauseButton = new Button
        {
            Content = "Pause",
            Width = 84,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _playPauseButton.Click += (_, _) => TogglePlayback();

        _randomizeButton = new Button
        {
            Content = "Randomize",
            Width = 96,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _randomizeButton.Click += (_, _) =>
        {
            _seed = unchecked(_seed + 17);
            RenderCurrentChart();
        };

        _paramLabel = new TextBlock
        {
            Text = "Freq: 2.0x",
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
            FontWeight = FontWeight.Medium,
            Width = 90
        };

        _paramSlider = new Slider
        {
            Minimum = 5,
            Maximum = 40,
            Value = 20,
            Width = 140,
            VerticalAlignment = VerticalAlignment.Center
        };
        _paramSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property == Slider.ValueProperty && !_isUpdatingSlider)
            {
                UpdateParamLabel();
                RenderCurrentChart();
            }
        };

        var toolbar = new Border
        {
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(16, 10),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock
                    {
                        Text = "Chart:",
                        VerticalAlignment = VerticalAlignment.Center,
                        FontWeight = FontWeight.SemiBold,
                        Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59))
                    },
                    _chartSelector,
                    _playPauseButton,
                    _randomizeButton,
                    _paramLabel,
                    _paramSlider
                }
            }
        };

        _statusText = new TextBlock
        {
            Text = "Redirected: System.Drawing.Skia",
            FontWeight = FontWeight.SemiBold,
            FontSize = 14,
            Foreground = new SolidColorBrush(Color.FromRgb(15, 76, 129)),
            Margin = new Thickness(16, 12, 16, 6)
        };

        _chartImage = new Image
        {
            Stretch = Stretch.Uniform
        };

        _imageHost = new Border
        {
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Margin = new Thickness(16, 0, 16, 16),
            Padding = new Thickness(8),
            Child = _chartImage
        };

        var root = new DockPanel();
        DockPanel.SetDock(toolbar, Dock.Top);
        DockPanel.SetDock(_statusText, Dock.Top);
        root.Children.Add(toolbar);
        root.Children.Add(_statusText);
        root.Children.Add(_imageHost);
        Content = root;

        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(60)
        };
        _timer.Tick += (_, _) =>
        {
            if (_isPlaying)
            {
                _phase += 0.12;
                RenderCurrentChart();
            }
        };

        Opened += (_, _) =>
        {
            RenderCurrentChart();
            _timer.Start();
        };

        SizeChanged += (_, _) => RenderCurrentChart();
        Closed += (_, _) =>
        {
            _timer.Stop();
            _currentBitmap?.Dispose();
            _currentBitmap = null;
        };
    }

    private void TogglePlayback()
    {
        _isPlaying = !_isPlaying;
        _playPauseButton.Content = _isPlaying ? "Pause" : "Resume";
    }

    private void OnChartChanged()
    {
        int chartIndex = Math.Clamp(_chartSelector.SelectedIndex, 0, s_chartNames.Length - 1);
        _isUpdatingSlider = true;
        try
        {
            switch (chartIndex)
            {
                case 1:
                    _paramSlider.Minimum = 5;
                    _paramSlider.Maximum = 18;
                    _paramSlider.Value = 10;
                    break;
                case 2:
                    _paramSlider.Minimum = 2;
                    _paramSlider.Maximum = 30;
                    _paramSlider.Value = 10;
                    break;
                case 3:
                    _paramSlider.Minimum = 4;
                    _paramSlider.Maximum = 30;
                    _paramSlider.Value = 12;
                    break;
                case 4:
                    _paramSlider.Minimum = 0;
                    _paramSlider.Maximum = 75;
                    _paramSlider.Value = 50;
                    break;
                case 5:
                    _paramSlider.Minimum = 5;
                    _paramSlider.Maximum = 15;
                    _paramSlider.Value = 10;
                    break;
                case 6:
                    _paramSlider.Minimum = 5;
                    _paramSlider.Maximum = 30;
                    _paramSlider.Value = 14;
                    break;
                case 7:
                    _paramSlider.Minimum = 4;
                    _paramSlider.Maximum = 13;
                    _paramSlider.Value = 10;
                    break;
                default:
                    _paramSlider.Minimum = 5;
                    _paramSlider.Maximum = 40;
                    _paramSlider.Value = 20;
                    break;
            }
        }
        finally
        {
            _isUpdatingSlider = false;
        }

        UpdateParamLabel();
        RenderCurrentChart();
    }

    private double GetParameterValue()
    {
        int chartIndex = Math.Clamp(_chartSelector.SelectedIndex, 0, s_chartNames.Length - 1);
        return chartIndex == 4
            ? _paramSlider.Value / 100.0
            : _paramSlider.Value / 10.0;
    }

    private void UpdateParamLabel()
    {
        int chartIndex = Math.Clamp(_chartSelector.SelectedIndex, 0, s_chartNames.Length - 1);
        double param = GetParameterValue();
        _paramLabel.Text = chartIndex switch
        {
            1 => $"Scale: {param:F1}x",
            2 => $"Noise: {param:F1}x",
            3 => $"Vol: {param:F1}x",
            4 => $"Hole: {param * 100:F0}%",
            5 => $"Scale: {param:F1}x",
            6 => $"Freq: {param:F1}x",
            7 => $"Load: {param:F1}x",
            _ => $"Freq: {param:F1}x",
        };
    }

    private void RenderCurrentChart()
    {
        int chartIndex = Math.Clamp(_chartSelector.SelectedIndex, 0, s_chartNames.Length - 1);
        int renderWidth = Math.Clamp((int)_imageHost.Bounds.Width - 20, 480, 1400);
        int renderHeight = Math.Clamp((int)_imageHost.Bounds.Height - 20, 320, 900);
        double parameter = GetParameterValue();

        ChartRenderResult result = _skiaHost.Render(chartIndex, renderWidth, renderHeight, _phase, parameter, _seed);
        _statusText.Text = $"Redirected: {result.DrawingAssemblyName} ({result.ElapsedMs:F2} ms)  |  Cross-Platform Avalonia Host";

        using var ms = new MemoryStream(result.PngBytes);
        var nextBitmap = new Bitmap(ms);
        Bitmap? previous = _currentBitmap;
        _currentBitmap = nextBitmap;
        _chartImage.Source = nextBitmap;
        previous?.Dispose();
    }
}
