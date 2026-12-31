using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using RedirectSample.Common;

namespace SvgRedirectSample.Avalonia;

internal sealed class MainWindow : Window
{
    private static readonly string[] s_sceneNames =
    [
        "Isometric Cloud Topology",
        "Precision Telemetry Gauge",
        "Parametric Vector Mandala",
        "Architectural CAD Schematic",
        "Live Custom SVG Markup"
    ];

    private readonly SkiaDrawingLoadContext _skiaContext;
    private readonly SvgPluginHost _svgHost;
    private readonly Dictionary<string, string> _bundledSvgFiles;
    private readonly ComboBox _sceneSelector;
    private readonly ComboBox _fileSelector;
    private readonly Button _playPauseButton;
    private readonly Button _paletteButton;
    private readonly TextBlock _paramLabel;
    private readonly Slider _paramSlider;
    private readonly TextBlock _statusText;
    private readonly TextBox _svgEditor;
    private readonly Border _editorPane;
    private readonly Image _svgImage;
    private readonly Border _imageHost;
    private readonly DispatcherTimer _timer;

    private bool _isPlaying = true;
    private double _phase;
    private int _seed;
    private Bitmap? _currentBitmap;

    public MainWindow(string pluginPath, string facadePath)
    {
        Title = "Svg.NET (System.Drawing.Common) Redirected to System.Drawing.Skia - Avalonia Sample";
        Width = 1040;
        Height = 680;
        MinWidth = 760;
        MinHeight = 520;
        Background = new SolidColorBrush(Color.FromRgb(245, 247, 250));

        _skiaContext = new SkiaDrawingLoadContext(pluginPath, facadePath);
        Assembly pluginAssembly = _skiaContext.LoadFromAssemblyPath(pluginPath);
        _svgHost = new SvgPluginHost(pluginAssembly);
        _bundledSvgFiles = DiscoverBundledSvgFiles();

        _sceneSelector = new ComboBox
        {
            ItemsSource = s_sceneNames,
            SelectedIndex = 0,
            Width = 220,
            VerticalAlignment = VerticalAlignment.Center
        };
        _sceneSelector.SelectionChanged += (_, _) => OnSceneChanged();

        string[] fileItems = ["(Custom / Default SVG)", .. _bundledSvgFiles.Keys];
        _fileSelector = new ComboBox
        {
            ItemsSource = fileItems,
            SelectedIndex = 0,
            Width = 220,
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = _bundledSvgFiles.Count > 0
        };
        _fileSelector.SelectionChanged += (_, _) => OnSampleFileSelected();

        _playPauseButton = new Button
        {
            Content = "Pause",
            Width = 84,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _playPauseButton.Click += (_, _) =>
        {
            _isPlaying = !_isPlaying;
            _playPauseButton.Content = _isPlaying ? "Pause" : "Resume";
        };

        _paletteButton = new Button
        {
            Content = "Palette",
            Width = 84,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _paletteButton.Click += (_, _) =>
        {
            _seed++;
            RenderCurrentScene();
        };

        _paramLabel = new TextBlock
        {
            Text = "Param: 1.0x",
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
            FontWeight = FontWeight.Medium,
            Width = 92
        };

        _paramSlider = new Slider
        {
            Minimum = 5,
            Maximum = 20,
            Value = 10,
            Width = 140,
            VerticalAlignment = VerticalAlignment.Center
        };
        _paramSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property == Slider.ValueProperty)
            {
                _paramLabel.Text = $"Param: {_paramSlider.Value / 10.0:F1}x";
                RenderCurrentScene();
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
                        Text = "SVG Scene:",
                        VerticalAlignment = VerticalAlignment.Center,
                        FontWeight = FontWeight.SemiBold,
                        Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59))
                    },
                    _sceneSelector,
                    _fileSelector,
                    _playPauseButton,
                    _paletteButton,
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

        _svgEditor = new TextBox
        {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = new FontFamily("Consolas, Menlo, monospace"),
            FontSize = 12,
            Text = _svgHost.GetDefaultCustomSvg()
        };
        _svgEditor.TextChanged += (_, _) =>
        {
            if (_sceneSelector.SelectedIndex == 4)
            {
                RenderCurrentScene();
            }
        };

        _editorPane = new Border
        {
            IsVisible = false,
            Width = 360,
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Margin = new Thickness(16, 0, 0, 16),
            Padding = new Thickness(6),
            Child = _svgEditor
        };

        _svgImage = new Image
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
            Child = _svgImage
        };

        var body = new DockPanel();
        DockPanel.SetDock(_editorPane, Dock.Left);
        body.Children.Add(_editorPane);
        body.Children.Add(_imageHost);

        var root = new DockPanel();
        DockPanel.SetDock(toolbar, Dock.Top);
        DockPanel.SetDock(_statusText, Dock.Top);
        root.Children.Add(toolbar);
        root.Children.Add(_statusText);
        root.Children.Add(body);
        Content = root;

        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(75)
        };
        _timer.Tick += (_, _) =>
        {
            if (_isPlaying && _sceneSelector.SelectedIndex != 4)
            {
                _phase += 0.14;
                RenderCurrentScene();
            }
        };

        Opened += (_, _) =>
        {
            RenderCurrentScene();
            _timer.Start();
        };

        SizeChanged += (_, _) => RenderCurrentScene();
        Closed += (_, _) =>
        {
            _timer.Stop();
            _currentBitmap?.Dispose();
            _currentBitmap = null;
        };
    }

    private void OnSceneChanged()
    {
        _editorPane.IsVisible = _sceneSelector.SelectedIndex == 4;
        RenderCurrentScene();
    }

    private void OnSampleFileSelected()
    {
        if (_fileSelector.SelectedItem is not string selected)
        {
            return;
        }

        if (_bundledSvgFiles.TryGetValue(selected, out string? filePath) && File.Exists(filePath))
        {
            string markup = File.ReadAllText(filePath);
            if (_sceneSelector.SelectedIndex != 4)
            {
                _sceneSelector.SelectedIndex = 4;
            }

            _svgEditor.Text = markup;
            return;
        }

        if (_sceneSelector.SelectedIndex == 4)
        {
            _svgEditor.Text = _svgHost.GetDefaultCustomSvg();
        }
    }

    private static Dictionary<string, string> DiscoverBundledSvgFiles()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string[] candidateDirs =
        [
            Path.Combine(AppContext.BaseDirectory, "svg"),
            Path.Combine(Directory.GetCurrentDirectory(), "svg"),
        ];

        foreach (string dir in candidateDirs)
        {
            if (!Directory.Exists(dir))
            {
                continue;
            }

            foreach (string path in Directory.GetFiles(dir, "*.svg").OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
            {
                string name = Path.GetFileName(path);
                result.TryAdd(name, path);
            }

            if (result.Count > 0)
            {
                break;
            }
        }

        return result;
    }

    private void RenderCurrentScene()
    {
        int sceneIndex = Math.Clamp(_sceneSelector.SelectedIndex, 0, s_sceneNames.Length - 1);
        int renderWidth = Math.Clamp((int)_imageHost.Bounds.Width - 20, 520, 1280);
        int renderHeight = Math.Clamp((int)_imageHost.Bounds.Height - 20, 340, 820);
        double parameter = _paramSlider.Value / 10.0;

        try
        {
            SvgRenderResult result = _svgHost.Render(
                sceneIndex,
                renderWidth,
                renderHeight,
                _phase,
                parameter,
                _seed,
                sceneIndex == 4 ? _svgEditor.Text : null);

            _statusText.Text = $"Redirected: {result.DrawingAssemblyName} ({result.ElapsedMs:F2} ms)  |  Svg.NET 3.4.8 on Avalonia";

            using var ms = new MemoryStream(result.PngBytes);
            var nextBitmap = new Bitmap(ms);
            Bitmap? previous = _currentBitmap;
            _currentBitmap = nextBitmap;
            _svgImage.Source = nextBitmap;
            previous?.Dispose();
        }
        catch (Exception ex)
        {
            _statusText.Text = $"SVG Parse/Render Error: {ex.Message}";
        }
    }
}
