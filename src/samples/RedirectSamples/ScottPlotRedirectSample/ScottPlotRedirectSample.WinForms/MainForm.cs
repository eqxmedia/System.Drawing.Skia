using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using RedirectSample.Common;

namespace ScottPlotRedirectSample.WinForms;

internal sealed class MainForm : Form
{
    private readonly ChartPluginHost _nativeHost;
    private readonly ChartPluginHost _skiaHost;
    private readonly ComboBox _chartSelector;
    private readonly Button _liveToggleButton;
    private readonly Button _randomizeButton;
    private readonly Label _parameterLabel;
    private readonly TrackBar _parameterSlider;
    private readonly Label _nativeHeaderLabel;
    private readonly Label _skiaHeaderLabel;
    private readonly PictureBox _nativePictureBox;
    private readonly PictureBox _skiaPictureBox;
    private readonly System.Windows.Forms.Timer _liveTimer;

    private double _phase;
    private int _seed = 42;
    private bool _isLive = true;
    private bool _isRendering;

    public MainForm(string pluginAssemblyPath, string facadeAssemblyPath)
    {
        var nativeContext = new NativeDrawingLoadContext(pluginAssemblyPath);
        Assembly nativePlugin = nativeContext.LoadFromAssemblyPath(pluginAssemblyPath);
        _nativeHost = new ChartPluginHost(nativePlugin);

        var skiaContext = new SkiaDrawingLoadContext(pluginAssemblyPath, facadeAssemblyPath);
        Assembly skiaPlugin = skiaContext.LoadFromAssemblyPath(pluginAssemblyPath);
        _skiaHost = new ChartPluginHost(skiaPlugin);

        Text = "ScottPlot 4 (System.Drawing.Common) Redirected to System.Drawing.Skia — Windows Forms Sample";
        ClientSize = new Size(1260, 650);
        MinimumSize = new Size(960, 520);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(244, 246, 250);
        ForeColor = Color.FromArgb(30, 41, 59);

        var topBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 54,
            Padding = new Padding(14, 10, 14, 8),
            BackColor = Color.White,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
        };

        var topBarDivider = new Panel
        {
            Dock = DockStyle.Top,
            Height = 1,
            BackColor = Color.FromArgb(221, 227, 236),
        };

        var selectorLabel = new Label
        {
            Text = "Chart:",
            AutoSize = true,
            Margin = new Padding(0, 6, 6, 0),
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular),
            ForeColor = Color.FromArgb(71, 85, 105),
        };

        _chartSelector = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 240,
            Margin = new Padding(0, 2, 12, 0),
            BackColor = Color.White,
            ForeColor = Color.FromArgb(30, 41, 59),
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular),
        };
        _chartSelector.Items.AddRange(
        [
            "Harmonic Signal Comparison",
            "Quarterly Throughput (Bar Chart)",
            "Telemetry Scatter & Trend",
            "Financial Candlesticks (OHLC)",
            "Platform Share (Donut / Pie)",
            "Multi-Axis Radar / Spider",
            "2D Interference Heatmap",
            "Radial KPI Gauges",
        ]);
        _chartSelector.SelectedIndex = 0;
        _chartSelector.SelectedIndexChanged += (_, _) => OnChartSelectionChanged();

        _liveToggleButton = new Button
        {
            Text = "Pause Live",
            Width = 96,
            Height = 28,
            Margin = new Padding(0, 1, 8, 0),
            BackColor = Color.FromArgb(37, 99, 235),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
        };
        _liveToggleButton.FlatAppearance.BorderSize = 0;
        _liveToggleButton.Click += (_, _) => ToggleLiveMode();

        _randomizeButton = new Button
        {
            Text = "Randomize Data",
            Width = 116,
            Height = 28,
            Margin = new Padding(0, 1, 16, 0),
            BackColor = Color.FromArgb(241, 245, 249),
            ForeColor = Color.FromArgb(30, 41, 59),
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9f, FontStyle.Regular),
        };
        _randomizeButton.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
        _randomizeButton.Click += (_, _) =>
        {
            _seed = Environment.TickCount;
            RenderSelectedChart();
        };

        _parameterLabel = new Label
        {
            Text = "Frequency: 2.0x",
            AutoSize = true,
            Margin = new Padding(0, 6, 8, 0),
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular),
            ForeColor = Color.FromArgb(71, 85, 105),
        };

        _parameterSlider = new TrackBar
        {
            Minimum = 5,
            Maximum = 40,
            Value = 20,
            TickStyle = TickStyle.None,
            Width = 160,
            Height = 28,
            Margin = new Padding(0, 1, 0, 0),
            BackColor = Color.White,
        };
        _parameterSlider.ValueChanged += (_, _) =>
        {
            UpdateParameterLabel();
            RenderSelectedChart();
        };

        topBar.Controls.Add(selectorLabel);
        topBar.Controls.Add(_chartSelector);
        topBar.Controls.Add(_liveToggleButton);
        topBar.Controls.Add(_randomizeButton);
        topBar.Controls.Add(_parameterLabel);
        topBar.Controls.Add(_parameterSlider);

        var splitTable = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            Padding = new Padding(12),
        };
        splitTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        splitTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        splitTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 34f));
        splitTable.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _nativeHeaderLabel = CreateHeaderLabel("Native GDI+", Color.FromArgb(30, 41, 59));
        _skiaHeaderLabel = CreateHeaderLabel("Redirected System.Drawing.Skia", Color.FromArgb(29, 78, 216));

        _nativePictureBox = CreatePictureBox();
        _skiaPictureBox = CreatePictureBox();

        splitTable.Controls.Add(_nativeHeaderLabel, 0, 0);
        splitTable.Controls.Add(_skiaHeaderLabel, 1, 0);
        splitTable.Controls.Add(_nativePictureBox, 0, 1);
        splitTable.Controls.Add(_skiaPictureBox, 1, 1);

        Controls.Add(splitTable);
        Controls.Add(topBarDivider);
        Controls.Add(topBar);

        _liveTimer = new System.Windows.Forms.Timer
        {
            Interval = 50, // ~20 FPS smooth live chart updates
        };
        _liveTimer.Tick += (_, _) =>
        {
            if (!_isLive)
            {
                return;
            }

            _phase += 0.14;
            RenderSelectedChart();
        };

        Shown += (_, _) =>
        {
            UpdateParameterLabel();
            RenderSelectedChart();
            _liveTimer.Start();
        };
        FormClosing += (_, _) => _liveTimer.Stop();
    }

    private static Label CreateHeaderLabel(string text, Color foreColor)
    {
        return new Label
        {
            Text = text,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            ForeColor = foreColor,
            Padding = new Padding(4, 0, 0, 0),
        };
    }

    private static PictureBox CreatePictureBox()
    {
        return new PictureBox
        {
            Dock = DockStyle.Fill,
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(4),
        };
    }

    private void ToggleLiveMode()
    {
        _isLive = !_isLive;
        _liveToggleButton.Text = _isLive ? "Pause Live" : "Resume Live";
        _liveToggleButton.BackColor = _isLive
            ? Color.FromArgb(37, 99, 235)
            : Color.FromArgb(16, 152, 124);
    }

    private void OnChartSelectionChanged()
    {
        int chartIndex = Math.Max(0, _chartSelector.SelectedIndex);
        _randomizeButton.Enabled = chartIndex is not (0 or 6);

        switch (chartIndex)
        {
            case 1:
                _parameterSlider.Minimum = 5;
                _parameterSlider.Maximum = 18;
                _parameterSlider.Value = 10;
                break;
            case 2:
                _parameterSlider.Minimum = 2;
                _parameterSlider.Maximum = 30;
                _parameterSlider.Value = 10;
                break;
            case 3:
                _parameterSlider.Minimum = 4;
                _parameterSlider.Maximum = 30;
                _parameterSlider.Value = 12;
                break;
            case 4:
                _parameterSlider.Minimum = 0;
                _parameterSlider.Maximum = 75;
                _parameterSlider.Value = 50;
                break;
            case 5:
                _parameterSlider.Minimum = 5;
                _parameterSlider.Maximum = 15;
                _parameterSlider.Value = 10;
                break;
            case 6:
                _parameterSlider.Minimum = 5;
                _parameterSlider.Maximum = 30;
                _parameterSlider.Value = 14;
                break;
            case 7:
                _parameterSlider.Minimum = 4;
                _parameterSlider.Maximum = 13;
                _parameterSlider.Value = 10;
                break;
            default:
                _parameterSlider.Minimum = 5;
                _parameterSlider.Maximum = 40;
                _parameterSlider.Value = 20;
                break;
        }

        UpdateParameterLabel();
        RenderSelectedChart();
    }

    private double GetParameterValue()
    {
        int chartIndex = Math.Max(0, _chartSelector.SelectedIndex);
        return chartIndex == 4
            ? _parameterSlider.Value / 100.0
            : _parameterSlider.Value / 10.0;
    }

    private void UpdateParameterLabel()
    {
        int chartIndex = Math.Max(0, _chartSelector.SelectedIndex);
        double param = GetParameterValue();
        _parameterLabel.Text = chartIndex switch
        {
            1 => $"Scale: {param:F1}x",
            2 => $"Noise: {param:F1}x",
            3 => $"Volatility: {param:F1}x",
            4 => $"Donut Hole: {param:P0}",
            5 => $"Boost: {param:F1}x",
            6 => $"Zoom: {param:F1}x",
            7 => $"Load: {param:F1}x",
            _ => $"Frequency: {param:F1}x",
        };
    }

    private void RenderSelectedChart()
    {
        if (_isRendering)
        {
            return;
        }

        _isRendering = true;
        try
        {
            int chartIndex = Math.Max(0, _chartSelector.SelectedIndex);
            double param = GetParameterValue();
            const int Width = 600;
            const int Height = 440;

            ChartRenderResult nativeResult = _nativeHost.Render(chartIndex, Width, Height, _phase, param, _seed);
            ChartRenderResult skiaResult = _skiaHost.Render(chartIndex, Width, Height, _phase, param, _seed);

            _nativeHeaderLabel.Text = $"Native: {nativeResult.DrawingAssemblyName} ({nativeResult.ElapsedMs:F2} ms)";
            _skiaHeaderLabel.Text = $"Redirected: {skiaResult.DrawingAssemblyName} ({skiaResult.ElapsedMs:F2} ms)";

            SetPictureBoxImage(_nativePictureBox, nativeResult.PngBytes);
            SetPictureBoxImage(_skiaPictureBox, skiaResult.PngBytes);
        }
        finally
        {
            _isRendering = false;
        }
    }

    private static void SetPictureBoxImage(PictureBox box, byte[] pngBytes)
    {
        Image? previous = box.Image;
        using var ms = new MemoryStream(pngBytes, writable: false);
        using var decoded = Image.FromStream(ms);
        box.Image = new Bitmap(decoded);
        previous?.Dispose();
    }
}
