using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RedirectSample.Common;

namespace QrCoderRedirectSample.Avalonia;

internal sealed class MainWindow : Window
{
    private static readonly string[] s_styleNames =
    [
        "Classic High-Contrast QR",
        "Branded QR + Vector Logo Badge",
        "ArtQRCode Dotted Matrix",
        "ArtQRCode Custom Rounded Finders"
    ];

    private static readonly string[] s_eccNames =
    [
        "ECC L (7%)",
        "ECC M (15%)",
        "ECC Q (25%)",
        "ECC H (30%)"
    ];

    private static readonly (string Name, string Payload)[] s_presets =
    [
        ("Repository URL", "https://github.com/eqxmedia/System.Drawing.Skia"),
        ("Wi-Fi Credentials", "WIFI:T:WPA;S:EQXMedia-Guest;P:SkiaSharp2026!;;"),
        ("Contact vCard", "BEGIN:VCARD\nVERSION:3.0\nN:Kamminga;Jarno\nORG:EQX Media B.V.\nURL:https://www.eqxmedia.com\nEND:VCARD")
    ];

    private readonly SkiaDrawingLoadContext _skiaContext;
    private readonly QrPluginHost _qrHost;
    private readonly ComboBox _styleSelector;
    private readonly ComboBox _eccSelector;
    private readonly ComboBox _presetSelector;
    private readonly Button _paletteButton;
    private readonly TextBlock _ppmLabel;
    private readonly Slider _ppmSlider;
    private readonly TextBox _payloadBox;
    private readonly TextBlock _statusText;
    private readonly Image _qrImage;

    private int _paletteSeed;
    private Bitmap? _currentBitmap;

    public MainWindow(string pluginPath, string facadePath)
    {
        Title = "QRCoder (System.Drawing.Common) Redirected to System.Drawing.Skia - Avalonia Sample";
        Width = 960;
        Height = 680;
        MinWidth = 720;
        MinHeight = 520;
        Background = new SolidColorBrush(Color.FromRgb(245, 247, 250));

        _skiaContext = new SkiaDrawingLoadContext(pluginPath, facadePath);
        Assembly pluginAssembly = _skiaContext.LoadFromAssemblyPath(pluginPath);
        _qrHost = new QrPluginHost(pluginAssembly);

        _styleSelector = new ComboBox
        {
            ItemsSource = s_styleNames,
            SelectedIndex = 1,
            Width = 250,
            VerticalAlignment = VerticalAlignment.Center
        };
        _styleSelector.SelectionChanged += (_, _) => RenderQr();

        _eccSelector = new ComboBox
        {
            ItemsSource = s_eccNames,
            SelectedIndex = 3,
            Width = 128,
            VerticalAlignment = VerticalAlignment.Center
        };
        _eccSelector.SelectionChanged += (_, _) => RenderQr();

        _paletteButton = new Button
        {
            Content = "Palette",
            Width = 84,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _paletteButton.Click += (_, _) =>
        {
            _paletteSeed++;
            RenderQr();
        };

        _ppmLabel = new TextBlock
        {
            Text = "Module: 12 px",
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
            FontWeight = FontWeight.Medium,
            Width = 104
        };

        _ppmSlider = new Slider
        {
            Minimum = 6,
            Maximum = 24,
            Value = 12,
            Width = 130,
            VerticalAlignment = VerticalAlignment.Center
        };
        _ppmSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property == Slider.ValueProperty)
            {
                _ppmLabel.Text = $"Module: {(int)_ppmSlider.Value} px";
                RenderQr();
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
                        Text = "Style:",
                        VerticalAlignment = VerticalAlignment.Center,
                        FontWeight = FontWeight.SemiBold,
                        Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59))
                    },
                    _styleSelector,
                    _eccSelector,
                    _paletteButton,
                    _ppmLabel,
                    _ppmSlider
                }
            }
        };

        _presetSelector = new ComboBox
        {
            ItemsSource = s_presets.Select(static p => p.Name).ToArray(),
            SelectedIndex = 0,
            Width = 170,
            VerticalAlignment = VerticalAlignment.Center
        };

        _payloadBox = new TextBox
        {
            Text = s_presets[0].Payload,
            PlaceholderText = "Enter QR payload text, URL, Wi-Fi config, or vCard...",
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        _presetSelector.SelectionChanged += (_, _) =>
        {
            int idx = Math.Clamp(_presetSelector.SelectedIndex, 0, s_presets.Length - 1);
            _payloadBox.Text = s_presets[idx].Payload;
        };
        _payloadBox.TextChanged += (_, _) => RenderQr();

        var payloadBar = new DockPanel
        {
            Margin = new Thickness(16, 10, 16, 0),
            LastChildFill = true
        };
        DockPanel.SetDock(_presetSelector, Dock.Left);
        _presetSelector.Margin = new Thickness(0, 0, 10, 0);
        payloadBar.Children.Add(_presetSelector);
        payloadBar.Children.Add(_payloadBox);

        _statusText = new TextBlock
        {
            Text = "Redirected: System.Drawing.Skia",
            FontWeight = FontWeight.SemiBold,
            FontSize = 14,
            Foreground = new SolidColorBrush(Color.FromRgb(15, 76, 129)),
            Margin = new Thickness(16, 10, 16, 6)
        };

        _qrImage = new Image
        {
            Stretch = Stretch.Uniform
        };

        var imageHost = new Border
        {
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Margin = new Thickness(16, 0, 16, 16),
            Padding = new Thickness(20),
            Child = _qrImage
        };

        var root = new DockPanel();
        DockPanel.SetDock(toolbar, Dock.Top);
        DockPanel.SetDock(payloadBar, Dock.Top);
        DockPanel.SetDock(_statusText, Dock.Top);
        root.Children.Add(toolbar);
        root.Children.Add(payloadBar);
        root.Children.Add(_statusText);
        root.Children.Add(imageHost);
        Content = root;

        Opened += (_, _) => RenderQr();
        Closed += (_, _) =>
        {
            _currentBitmap?.Dispose();
            _currentBitmap = null;
        };
    }

    private void RenderQr()
    {
        int styleIndex = Math.Clamp(_styleSelector.SelectedIndex, 0, s_styleNames.Length - 1);
        int eccIndex = Math.Clamp(_eccSelector.SelectedIndex, 0, s_eccNames.Length - 1);
        int ppm = (int)_ppmSlider.Value;
        string payload = _payloadBox.Text ?? string.Empty;

        try
        {
            QrRenderResult result = _qrHost.Render(styleIndex, payload, eccIndex, ppm, _paletteSeed);
            _statusText.Text = $"Redirected: {result.DrawingAssemblyName} ({result.ElapsedMs:F2} ms)  |  QRCoder 1.10.0 on Avalonia";

            using var ms = new MemoryStream(result.PngBytes);
            var nextBitmap = new Bitmap(ms);
            Bitmap? previous = _currentBitmap;
            _currentBitmap = nextBitmap;
            _qrImage.Source = nextBitmap;
            previous?.Dispose();
        }
        catch (Exception ex)
        {
            _statusText.Text = $"QR Render Error: {ex.Message}";
        }
    }
}
