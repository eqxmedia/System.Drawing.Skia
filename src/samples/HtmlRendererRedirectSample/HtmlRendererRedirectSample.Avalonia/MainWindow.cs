using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RedirectSample.Common;

namespace HtmlRendererRedirectSample.Avalonia;

internal sealed class MainWindow : Window
{
    private static readonly string[] s_templateNames =
    [
        "Executive Invoice & Ledger",
        "Developer Release Notes",
        "Editorial Article & Quote",
        "Live HTML + CSS Playground"
    ];

    private readonly SkiaDrawingLoadContext _skiaContext;
    private readonly HtmlPluginHost _htmlHost;
    private readonly ComboBox _templateSelector;
    private readonly Button _themeButton;
    private readonly TextBlock _scaleLabel;
    private readonly Slider _scaleSlider;
    private readonly TextBlock _statusText;
    private readonly TextBox _htmlEditor;
    private readonly Border _editorPane;
    private readonly Image _renderedImage;
    private readonly Border _imageHost;

    private int _themeSeed;
    private Bitmap? _currentBitmap;

    public MainWindow(string pluginPath, string facadePath)
    {
        Title = "TheArtOfDev.HtmlRenderer (System.Drawing.Common) Redirected to System.Drawing.Skia - Avalonia Sample";
        Width = 1040;
        Height = 680;
        MinWidth = 760;
        MinHeight = 520;
        Background = new SolidColorBrush(Color.FromRgb(245, 247, 250));

        _skiaContext = new SkiaDrawingLoadContext(pluginPath, facadePath, hookDefaultContextForLegacyNetFramework: true);
        Assembly pluginAssembly = _skiaContext.LoadFromAssemblyPath(pluginPath);
        _htmlHost = new HtmlPluginHost(pluginAssembly);

        _templateSelector = new ComboBox
        {
            ItemsSource = s_templateNames,
            SelectedIndex = 0,
            Width = 240,
            VerticalAlignment = VerticalAlignment.Center
        };

        _themeButton = new Button
        {
            Content = "Accent Theme",
            Width = 116,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _themeButton.Click += (_, _) =>
        {
            _themeSeed++;
            RenderCurrentDocument();
        };

        _scaleLabel = new TextBlock
        {
            Text = "Font: 1.0x",
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
            FontWeight = FontWeight.Medium,
            Width = 84
        };

        _scaleSlider = new Slider
        {
            Minimum = 8,
            Maximum = 15,
            Value = 10,
            Width = 140,
            VerticalAlignment = VerticalAlignment.Center
        };
        _scaleSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property == Slider.ValueProperty)
            {
                _scaleLabel.Text = $"Font: {_scaleSlider.Value / 10.0:F1}x";
                RenderCurrentDocument();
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
                        Text = "Document:",
                        VerticalAlignment = VerticalAlignment.Center,
                        FontWeight = FontWeight.SemiBold,
                        Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59))
                    },
                    _templateSelector,
                    _themeButton,
                    _scaleLabel,
                    _scaleSlider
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

        _htmlEditor = new TextBox
        {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = new FontFamily("Consolas, Menlo, monospace"),
            FontSize = 12,
            Text = _htmlHost.GetDefaultCustomHtml()
        };
        _htmlEditor.TextChanged += (_, _) =>
        {
            if (_templateSelector.SelectedIndex == 3)
            {
                RenderCurrentDocument();
            }
        };

        _editorPane = new Border
        {
            IsVisible = false,
            Width = 380,
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Margin = new Thickness(16, 0, 0, 16),
            Padding = new Thickness(6),
            Child = _htmlEditor
        };
        _templateSelector.SelectionChanged += (_, _) =>
        {
            _editorPane.IsVisible = _templateSelector.SelectedIndex == 3;
            RenderCurrentDocument();
        };

        _renderedImage = new Image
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
            Child = _renderedImage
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

        Opened += (_, _) => RenderCurrentDocument();
        SizeChanged += (_, _) => RenderCurrentDocument();
        Closed += (_, _) =>
        {
            _currentBitmap?.Dispose();
            _currentBitmap = null;
        };
    }

    private void RenderCurrentDocument()
    {
        int templateIndex = Math.Clamp(_templateSelector.SelectedIndex, 0, s_templateNames.Length - 1);
        int renderWidth = Math.Clamp((int)_imageHost.Bounds.Width - 20, 560, 1280);
        int renderHeight = Math.Clamp((int)_imageHost.Bounds.Height - 20, 380, 860);
        double fontScale = _scaleSlider.Value / 10.0;

        try
        {
            HtmlRenderResult result = _htmlHost.Render(
                templateIndex,
                renderWidth,
                renderHeight,
                fontScale,
                _themeSeed,
                templateIndex == 3 ? _htmlEditor.Text : null);

            _statusText.Text = $"Redirected: {result.DrawingAssemblyName} ({result.ElapsedMs:F2} ms)  |  TheArtOfDev.HtmlRenderer 1.6.1 on Avalonia";

            using var ms = new MemoryStream(result.PngBytes);
            var nextBitmap = new Bitmap(ms);
            Bitmap? previous = _currentBitmap;
            _currentBitmap = nextBitmap;
            _renderedImage.Source = nextBitmap;
            previous?.Dispose();
        }
        catch (Exception ex)
        {
            _statusText.Text = $"HTML Render Error: {ex.Message}";
        }
    }
}
