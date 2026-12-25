using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using TypographyStudio.Core;
using TypographyStudio.Engine.Skia;
#if HAS_GDIPLUS_REFERENCE
using TypographyStudio.Engine.Common;
#endif

namespace TypographyStudio;

public partial class MainWindow : Window
{
    private const int CanvasWidth = 680;
    private const int CanvasHeight = 520;

    private readonly ITypographyEngine _skiaEngine;
    private readonly ITypographyEngine? _gdiEngine;
    private readonly TypographyParameters _params = new();
    private readonly Dictionary<string, Button> _navButtons = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<BenchmarkRowResult> _lastSuiteResults = [];

    private TypographySceneDescriptor? _currentScene;
    private ViewMode _viewMode = ViewMode.SideBySide;
    private int _diffTolerance = 12;
    private bool _isLightTheme;

    private RenderedTypographyFrame? _lastSkiaFrame;
    private RenderedTypographyFrame? _lastGdiFrame;
    private WriteableBitmap? _skiaBmp;
    private WriteableBitmap? _gdiBmp;
    private WriteableBitmap? _diffBmp;

    public MainWindow()
    {
        InitializeComponent();

        _skiaEngine = new SkiaTypographyEngine();
        _gdiEngine = null;
#if HAS_GDIPLUS_REFERENCE
        if (OperatingSystem.IsWindows())
        {
            _gdiEngine = new CommonTypographyEngine();
        }
#endif

        if (_gdiEngine is null)
        {
            EngineStatusTitle.Text = "Cross-Platform Skia Mode";
            EngineStatusSubtitle.Text = "Running pure System.Drawing.Skia (Windows GDI+ unavailable on this TFM/OS)";
            BtnModeCurtain.IsEnabled = false;
            BtnModeDiff.IsEnabled = false;
            BtnModeGdi.IsEnabled = false;
            _viewMode = ViewMode.SkiaOnly;
        }

        WireEvents();
        BuildSidebar();
        SelectOverview();
        Opened += (_, _) => RunBenchmarkSuite();
    }

    private void WireEvents()
    {
        SearchBox.TextChanged += (_, _) => BuildSidebar(SearchBox.Text ?? string.Empty);
        BtnRunSuite.Click += (_, _) => RunBenchmarkSuite();
        BtnCopyReport.Click += async (_, _) => await CopyMarkdownReportAsync();
        BtnJumpHero.Click += (_, _) => SelectScene("vector-path-typography");

        BtnModeSideBySide.Click += (_, _) => SetViewMode(ViewMode.SideBySide);
        BtnModeCurtain.Click += (_, _) => SetViewMode(ViewMode.CurtainSplit);
        BtnModeDiff.Click += (_, _) => SetViewMode(ViewMode.DiffHeatmap);
        BtnModeSkia.Click += (_, _) => SetViewMode(ViewMode.SkiaOnly);
        BtnModeGdi.Click += (_, _) => SetViewMode(ViewMode.GdiOnly);

        BtnToggleCode.Click += (_, _) => CodeDrawer.IsVisible = !CodeDrawer.IsVisible;
        BtnCopyCode.Click += async (_, _) =>
        {
            if (_currentScene is not null && Clipboard is not null)
            {
                await Clipboard.SetTextAsync(_currentScene.SampleCode);
            }
        };

        BtnToggleTheme.Click += (_, _) => ToggleTheme();
        BtnResetParams.Click += (_, _) =>
        {
            ResetParamsToDefault();
            if (_currentScene is not null)
            {
                BuildParameterControls(_currentScene);
                RenderCurrentScene();
            }
        };

        ToleranceSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property == Slider.ValueProperty)
            {
                _diffTolerance = (int)Math.Round(ToleranceSlider.Value);
                ToleranceValueText.Text = $"±{_diffTolerance}";
                UpdateComparisonMetrics();
            }
        };

        LeftCanvasImage.PixelHovered += OnPixelHovered;
        RightCanvasImage.PixelHovered += OnPixelHovered;
        SingleCanvasImage.PixelHovered += OnPixelHovered;
        CurtainControl.PixelHovered += OnPixelHovered;
        LeftCanvasImage.PixelExited += OnPixelExited;
        RightCanvasImage.PixelExited += OnPixelExited;
        SingleCanvasImage.PixelExited += OnPixelExited;
        CurtainControl.PixelExited += OnPixelExited;
    }

    private void BuildSidebar(string filter = "")
    {
        SidebarNavPanel.Children.Clear();
        _navButtons.Clear();

        if (string.IsNullOrWhiteSpace(filter))
        {
            AddSectionHeader("STUDIO");
            AddNavButton("__overview", "Overview & Parity Suite", () => SelectOverview());
        }

        foreach (var group in _skiaEngine.Scenes.GroupBy(s => s.Category))
        {
            var matching = group
                .Where(s => string.IsNullOrWhiteSpace(filter) ||
                            s.Title.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                            s.Summary.Contains(filter, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (matching.Count == 0) continue;

            AddSectionHeader(FormatCategory(group.Key));
            foreach (var scene in matching)
            {
                string id = scene.Id;
                AddNavButton(id, scene.Title, () => SelectScene(id));
            }
        }

        HighlightActiveNav(_currentScene?.Id ?? "__overview");
    }

    private void AddSectionHeader(string text)
    {
        SidebarNavPanel.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = 10,
            FontWeight = FontWeight.Bold,
            Margin = new Thickness(12, 12, 8, 4),
            Foreground = Brush.Parse("#64748B"),
        });
    }

    private void AddNavButton(string key, string label, Action onClick)
    {
        var btn = new Button { Content = label };
        btn.Classes.Add("navItem");
        btn.Click += (_, _) => onClick();
        _navButtons[key] = btn;
        SidebarNavPanel.Children.Add(btn);
    }

    private void HighlightActiveNav(string activeKey)
    {
        foreach (var (k, btn) in _navButtons)
        {
            if (k == activeKey) btn.Classes.Add("active");
            else btn.Classes.Remove("active");
        }
    }

    private void SelectOverview()
    {
        _currentScene = null;
        OverviewPage.IsVisible = true;
        ScenePage.IsVisible = false;
        ViewModeBar.IsVisible = false;
        BtnToggleCode.IsVisible = false;
        PageTitleText.Text = "Executive Typography Overview";
        CategoryPillText.Text = "STUDIO";
        HighlightActiveNav("__overview");
    }

    private void SelectScene(string sceneId)
    {
        var scene = _skiaEngine.Scenes.FirstOrDefault(s => s.Id == sceneId);
        if (scene is null) return;

        _currentScene = scene;
        OverviewPage.IsVisible = false;
        ScenePage.IsVisible = true;
        ViewModeBar.IsVisible = true;
        BtnToggleCode.IsVisible = true;

        PageTitleText.Text = scene.Title;
        CategoryPillText.Text = FormatCategory(scene.Category);
        SceneDescriptionText.Text = scene.Summary;
        SourceCodeText.Text = scene.SampleCode;

        HighlightsPanel.Children.Clear();
        foreach (var h in scene.Highlights)
        {
            HighlightsPanel.Children.Add(new Border
            {
                Background = Brush.Parse("#226366F1"),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 3),
                Margin = new Thickness(0, 0, 6, 6),
                Child = new TextBlock { Text = h, FontSize = 11, Foreground = Brush.Parse("#A5B4FC") },
            });
        }

        BuildParameterControls(scene);
        HighlightActiveNav(scene.Id);
        RenderCurrentScene();
    }

    private void BuildParameterControls(TypographySceneDescriptor scene)
    {
        ParametersPanel.Children.Clear();
        foreach (var spec in scene.Parameters)
        {
            switch (spec.Kind)
            {
                case ParameterKind.Slider:
                    AddSliderControl(spec);
                    break;
                case ParameterKind.Toggle:
                    AddToggleControl(spec);
                    break;
                case ParameterKind.Choice:
                    AddChoiceControl(spec);
                    break;
            }
        }
    }

    private void AddSliderControl(TypographyParameterSpec spec)
    {
        double current = GetNumericParam(spec.Key);
        var valText = new TextBlock
        {
            Text = $"{current:F1}{spec.Unit}",
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#818CF8"),
        };
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        header.Children.Add(new TextBlock { Text = spec.Label, FontSize = 12 });
        Grid.SetColumn(valText, 1);
        header.Children.Add(valText);

        var slider = new Slider
        {
            Minimum = spec.Min,
            Maximum = spec.Max,
            Value = Math.Clamp(current, spec.Min, spec.Max),
            TickFrequency = spec.Step,
            IsSnapToTickEnabled = true,
        };
        slider.PropertyChanged += (_, e) =>
        {
            if (e.Property == Slider.ValueProperty)
            {
                SetNumericParam(spec.Key, (float)slider.Value);
                valText.Text = $"{slider.Value:F1}{spec.Unit}";
                RenderCurrentScene();
            }
        };

        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(header);
        panel.Children.Add(slider);
        ParametersPanel.Children.Add(panel);
    }

    private void AddToggleControl(TypographyParameterSpec spec)
    {
        var sw = new ToggleSwitch
        {
            Content = spec.Label,
            IsChecked = GetBoolParam(spec.Key),
            FontSize = 12,
        };
        sw.IsCheckedChanged += (_, _) =>
        {
            SetBoolParam(spec.Key, sw.IsChecked == true);
            RenderCurrentScene();
        };
        ParametersPanel.Children.Add(sw);
    }

    private void AddChoiceControl(TypographyParameterSpec spec)
    {
        var choices = spec.Choices ?? [];
        var combo = new ComboBox
        {
            ItemsSource = choices,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            SelectedIndex = GetChoiceIndex(spec.Key, choices),
        };
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedIndex >= 0)
            {
                SetChoiceParam(spec.Key, combo.SelectedIndex, choices);
                RenderCurrentScene();
            }
        };

        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(new TextBlock { Text = spec.Label, FontSize = 12 });
        panel.Children.Add(combo);
        ParametersPanel.Children.Add(panel);
    }

    private void RenderCurrentScene()
    {
        if (_currentScene is null) return;

        _lastSkiaFrame = _skiaEngine.RenderScene(_currentScene.Id, CanvasWidth, CanvasHeight, _params);
        _skiaBmp = BlitToBitmap(_skiaBmp, _lastSkiaFrame.BgraPixels, CanvasWidth, CanvasHeight);

        if (_gdiEngine is not null)
        {
            _lastGdiFrame = _gdiEngine.RenderScene(_currentScene.Id, CanvasWidth, CanvasHeight, _params);
            _gdiBmp = BlitToBitmap(_gdiBmp, _lastGdiFrame.BgraPixels, CanvasWidth, CanvasHeight);
        }

        MetaSkiaText.Text = $"Skia: {_lastSkiaFrame.Metadata ?? "OK"}";
        MetaGdiText.Text = _lastGdiFrame is not null ? $"GDI+: {_lastGdiFrame.Metadata ?? "OK"}" : "GDI+: Unavailable";

        UpdateComparisonMetrics();
        ApplyViewModeVisuals();
    }

    private void UpdateComparisonMetrics()
    {
        if (_lastSkiaFrame is null) return;

        MetricSkiaTime.Text = $"Skia: {_lastSkiaFrame.ElapsedMs:F2} ms";
        if (_lastGdiFrame is not null)
        {
            MetricGdiTime.Text = $"GDI+: {_lastGdiFrame.ElapsedMs:F2} ms";
            double ratio = _lastGdiFrame.ElapsedMs / Math.Max(0.01, _lastSkiaFrame.ElapsedMs);
            MetricSpeedup.Text = $"{ratio:F2}× faster";

            var parity = PixelParityAnalyzer.Compare(_lastGdiFrame.BgraPixels, _lastSkiaFrame.BgraPixels, _diffTolerance);
            MetricParity.Text = $"Match: {parity.MatchPercent:F2}%";
            MetricParity.Foreground = Brush.Parse(parity.MatchPercent >= 95.0 ? "#34D399" : "#FBBF24");
            MetricDelta.Text = $"Mean Δ: {parity.MeanChannelDelta:F2} · Max Δ: {parity.MaxChannelDelta}";
            _diffBmp = BlitToBitmap(_diffBmp, parity.DiffBgraPixels, CanvasWidth, CanvasHeight);
        }
        else
        {
            MetricGdiTime.Text = "GDI+: N/A";
            MetricSpeedup.Text = string.Empty;
            MetricParity.Text = "Cross-Platform Mode";
            MetricDelta.Text = string.Empty;
        }

        ApplyViewModeVisuals();
    }

    private void SetViewMode(ViewMode mode)
    {
        _viewMode = mode;
        UpdateSegButton(BtnModeSideBySide, mode == ViewMode.SideBySide);
        UpdateSegButton(BtnModeCurtain, mode == ViewMode.CurtainSplit);
        UpdateSegButton(BtnModeDiff, mode == ViewMode.DiffHeatmap);
        UpdateSegButton(BtnModeSkia, mode == ViewMode.SkiaOnly);
        UpdateSegButton(BtnModeGdi, mode == ViewMode.GdiOnly);
        ApplyViewModeVisuals();
    }

    private static void UpdateSegButton(Button btn, bool active)
    {
        if (active) btn.Classes.Add("active");
        else btn.Classes.Remove("active");
    }

    private void ApplyViewModeVisuals()
    {
        DualPaneGrid.IsVisible = _viewMode is ViewMode.SideBySide or ViewMode.DiffHeatmap;
        CurtainPane.IsVisible = _viewMode == ViewMode.CurtainSplit;
        SinglePane.IsVisible = _viewMode is ViewMode.SkiaOnly or ViewMode.GdiOnly;

        if (_viewMode == ViewMode.SideBySide)
        {
            LeftPaneTitle.Text = "System.Drawing.Common (Windows GDI+)";
            LeftPaneBadge.Text = "REFERENCE";
            RightPaneTitle.Text = "System.Drawing.Skia (SkiaSharp)";
            RightPaneBadge.Text = "SHIM";
            LeftCanvasImage.Source = _gdiBmp;
            RightCanvasImage.Source = _skiaBmp;
        }
        else if (_viewMode == ViewMode.DiffHeatmap)
        {
            LeftPaneTitle.Text = "System.Drawing.Skia (SkiaSharp)";
            LeftPaneBadge.Text = "SHIM";
            RightPaneTitle.Text = $"Pixel Diff Heatmap (±{_diffTolerance} tolerance)";
            RightPaneBadge.Text = "DIFF";
            LeftCanvasImage.Source = _skiaBmp;
            RightCanvasImage.Source = _diffBmp;
        }
        else if (_viewMode == ViewMode.CurtainSplit)
        {
            CurtainControl.LeftBitmap = _gdiBmp;
            CurtainControl.RightBitmap = _skiaBmp;
        }
        else if (_viewMode == ViewMode.SkiaOnly)
        {
            SinglePaneTitle.Text = "System.Drawing.Skia (SkiaSharp)";
            SingleCanvasImage.Source = _skiaBmp;
        }
        else if (_viewMode == ViewMode.GdiOnly)
        {
            SinglePaneTitle.Text = "System.Drawing.Common (Windows GDI+)";
            SingleCanvasImage.Source = _gdiBmp;
        }
    }

    private void RunBenchmarkSuite()
    {
        _lastSuiteResults.Clear();
        SuiteRowsPanel.Children.Clear();
        var benchParams = new TypographyParameters();

        foreach (var scene in _skiaEngine.Scenes)
        {
            // Warmup + 3-frame average
            _ = _skiaEngine.RenderScene(scene.Id, CanvasWidth, CanvasHeight, benchParams);
            double skiaSum = 0;
            RenderedTypographyFrame? skiaFrame = null;
            for (int i = 0; i < 3; i++)
            {
                skiaFrame = _skiaEngine.RenderScene(scene.Id, CanvasWidth, CanvasHeight, benchParams);
                skiaSum += skiaFrame.ElapsedMs;
            }
            double skiaMs = skiaSum / 3.0;

            double gdiMs = 0;
            double matchPct = 100.0;
            if (_gdiEngine is not null)
            {
                _ = _gdiEngine.RenderScene(scene.Id, CanvasWidth, CanvasHeight, benchParams);
                double gdiSum = 0;
                RenderedTypographyFrame? gdiFrame = null;
                for (int i = 0; i < 3; i++)
                {
                    gdiFrame = _gdiEngine.RenderScene(scene.Id, CanvasWidth, CanvasHeight, benchParams);
                    gdiSum += gdiFrame.ElapsedMs;
                }
                gdiMs = gdiSum / 3.0;
                matchPct = PixelParityAnalyzer.Compare(gdiFrame!.BgraPixels, skiaFrame!.BgraPixels, _diffTolerance).MatchPercent;
            }

            var row = new BenchmarkRowResult(scene.Id, scene.Title, FormatCategory(scene.Category), gdiMs, skiaMs, matchPct);
            _lastSuiteResults.Add(row);
            SuiteRowsPanel.Children.Add(BuildSuiteRow(row));
        }

        if (_lastSuiteResults.Count > 0)
        {
            KpiScenesValue.Text = $"{_lastSuiteResults.Count} / {_skiaEngine.Scenes.Count}";
            if (_gdiEngine is not null)
            {
                double avgParity = _lastSuiteResults.Average(r => r.MatchPercent);
                double minParity = _lastSuiteResults.Min(r => r.MatchPercent);
                var ratios = _lastSuiteResults.Select(r => r.GdiMs / Math.Max(0.01, r.SkiaMs)).OrderBy(v => v).ToList();
                double medianSpeedup = ratios[ratios.Count / 2];

                KpiParityValue.Text = $"{avgParity:F2}%";
                KpiSpeedupValue.Text = $"{medianSpeedup:F2}× faster";
                KpiMinParityValue.Text = $"{minParity:F2}%";
                KpiMinParityValue.Foreground = Brush.Parse(minParity >= 95.0 ? "#34D399" : "#FBBF24");
                SuiteStatusText.Text = $"Verified {_lastSuiteResults.Count} typography specimens — Avg Parity: {avgParity:F2}%, Median Speedup: {medianSpeedup:F2}× vs GDI+.";
            }
            else
            {
                KpiParityValue.Text = "Skia Mode";
                KpiSpeedupValue.Text = $"{_lastSuiteResults.Average(r => r.SkiaMs):F2} ms";
                KpiMinParityValue.Text = "N/A";
            }
        }
    }

    private Border BuildSuiteRow(BenchmarkRowResult row)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("2.5*,1.1*,0.9*,0.9*,0.9*,1.1*,0.9*") };
        grid.Children.Add(new TextBlock { Text = row.Title, FontSize = 12.5, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center });

        var cat = new TextBlock { Text = row.Category, FontSize = 11.5, Foreground = Brush.Parse("#94A3B8"), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(cat, 1);
        grid.Children.Add(cat);

        var gdiTxt = new TextBlock { Text = _gdiEngine is not null ? $"{row.GdiMs:F2}" : "—", FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(gdiTxt, 2);
        grid.Children.Add(gdiTxt);

        var skiaTxt = new TextBlock { Text = $"{row.SkiaMs:F2}", FontSize = 12, Foreground = Brush.Parse("#38BDF8"), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(skiaTxt, 3);
        grid.Children.Add(skiaTxt);

        double speedup = row.GdiMs / Math.Max(0.01, row.SkiaMs);
        var ratioTxt = new TextBlock
        {
            Text = _gdiEngine is not null ? $"{speedup:F2}×" : "—",
            FontSize = 12,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse(speedup >= 1.0 ? "#34D399" : "#FBBF24"),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(ratioTxt, 4);
        grid.Children.Add(ratioTxt);

        var parityTxt = new TextBlock
        {
            Text = _gdiEngine is not null ? $"{row.MatchPercent:F2}%" : "—",
            FontSize = 12,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse(row.MatchPercent >= 95.0 ? "#34D399" : "#FBBF24"),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(parityTxt, 5);
        grid.Children.Add(parityTxt);

        var openBtn = new Button { Content = "Inspect →", HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(10, 4), FontSize = 11.5 };
        openBtn.Classes.Add("segBtn");
        openBtn.Click += (_, _) => SelectScene(row.SceneId);
        Grid.SetColumn(openBtn, 6);
        grid.Children.Add(openBtn);

        return new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 8),
            Background = Brush.Parse("#14FFFFFF"),
            Child = grid,
        };
    }

    private async Task CopyMarkdownReportAsync()
    {
        if (Clipboard is null || _lastSuiteResults.Count == 0) return;

        var sb = new StringBuilder();
        sb.AppendLine("# System.Drawing.Skia — Typography Parity & Benchmark Report");
        sb.AppendLine();
        sb.AppendLine("| Specimen | Category | GDI+ (ms) | Skia (ms) | Speedup | Pixel Match (±12) |");
        sb.AppendLine("| --- | --- | ---: | ---: | ---: | ---: |");
        foreach (var r in _lastSuiteResults)
        {
            double ratio = r.GdiMs / Math.Max(0.01, r.SkiaMs);
            sb.AppendLine($"| {r.Title} | {r.Category} | {r.GdiMs:F2} | {r.SkiaMs:F2} | {ratio:F2}× | {r.MatchPercent:F2}% |");
        }

        await Clipboard.SetTextAsync(sb.ToString());
        CopyFeedbackText.Text = "Copied Markdown report to clipboard!";
    }

    private void OnPixelHovered(int x, int y)
    {
        if (_lastSkiaFrame is null) return;
        int idx = (y * _lastSkiaFrame.Width + x) * 4;
        if (idx < 0 || idx + 3 >= _lastSkiaFrame.BgraPixels.Length) return;

        byte sb = _lastSkiaFrame.BgraPixels[idx];
        byte sg = _lastSkiaFrame.BgraPixels[idx + 1];
        byte sr = _lastSkiaFrame.BgraPixels[idx + 2];
        SkiaPixelSwatch.IsVisible = true;
        SkiaPixelSwatch.Background = new SolidColorBrush(Color.FromRgb(sr, sg, sb));

        if (_lastGdiFrame is not null && idx + 3 < _lastGdiFrame.BgraPixels.Length)
        {
            byte gb = _lastGdiFrame.BgraPixels[idx];
            byte gg = _lastGdiFrame.BgraPixels[idx + 1];
            byte gr = _lastGdiFrame.BgraPixels[idx + 2];
            int d = Math.Max(Math.Abs(sr - gr), Math.Max(Math.Abs(sg - gg), Math.Abs(sb - gb)));
            GdiPixelSwatch.IsVisible = true;
            GdiPixelSwatch.Background = new SolidColorBrush(Color.FromRgb(gr, gg, gb));
            PixelInspectorText.Text = $"({x},{y}) GDI #{gr:X2}{gg:X2}{gb:X2} vs Skia #{sr:X2}{sg:X2}{sb:X2} Δ={d}";
        }
        else
        {
            GdiPixelSwatch.IsVisible = false;
            PixelInspectorText.Text = $"({x},{y}) Skia #{sr:X2}{sg:X2}{sb:X2}";
        }
    }

    private void OnPixelExited()
    {
        GdiPixelSwatch.IsVisible = false;
        SkiaPixelSwatch.IsVisible = false;
        PixelInspectorText.Text = "Hover canvas to inspect RGBA";
    }

    private void ToggleTheme()
    {
        _isLightTheme = !_isLightTheme;
        if (Application.Current is not null)
        {
            Application.Current.RequestedThemeVariant = _isLightTheme ? ThemeVariant.Light : ThemeVariant.Dark;
        }
        BtnToggleTheme.Content = _isLightTheme ? "Dark Theme" : "Light Theme";
    }

    private static WriteableBitmap BlitToBitmap(WriteableBitmap? existing, byte[] bgra, int w, int h)
    {
        if (existing is null || existing.PixelSize.Width != w || existing.PixelSize.Height != h)
        {
            existing?.Dispose();
            existing = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        }

        using var fb = existing.Lock();
        int srcStride = w * 4;
        int copyBytes = Math.Min(srcStride, fb.RowBytes);
        for (int y = 0; y < h; y++)
        {
            Marshal.Copy(bgra, y * srcStride, fb.Address + y * fb.RowBytes, copyBytes);
        }
        return existing;
    }

    private void ResetParamsToDefault()
    {
        var def = new TypographyParameters();
        _params.FontFamilyName = def.FontFamilyName;
        _params.FontSize = def.FontSize;
        _params.Angle = def.Angle;
        _params.ColumnWidth = def.ColumnWidth;
        _params.StrokeWidth = def.StrokeWidth;
        _params.TrimmingIndex = def.TrimmingIndex;
        _params.HotkeyIndex = def.HotkeyIndex;
        _params.ThemeIndex = def.ThemeIndex;
        _params.ShowMetricsOverlay = def.ShowMetricsOverlay;
        _params.UseTypographic = def.UseTypographic;
        _params.LineLimit = def.LineLimit;
        _params.RightToLeft = def.RightToLeft;
        _params.VerticalFlow = def.VerticalFlow;
    }

    private double GetNumericParam(string key) => key switch
    {
        "FontSize" => _params.FontSize,
        "Angle" => _params.Angle,
        "ColumnWidth" => _params.ColumnWidth,
        "StrokeWidth" => _params.StrokeWidth,
        _ => 0,
    };

    private void SetNumericParam(string key, float v)
    {
        switch (key)
        {
            case "FontSize": _params.FontSize = v; break;
            case "Angle": _params.Angle = v; break;
            case "ColumnWidth": _params.ColumnWidth = v; break;
            case "StrokeWidth": _params.StrokeWidth = v; break;
        }
    }

    private bool GetBoolParam(string key) => key switch
    {
        "ShowMetricsOverlay" => _params.ShowMetricsOverlay,
        "UseTypographic" => _params.UseTypographic,
        "LineLimit" => _params.LineLimit,
        "RightToLeft" => _params.RightToLeft,
        "VerticalFlow" => _params.VerticalFlow,
        _ => false,
    };

    private void SetBoolParam(string key, bool v)
    {
        switch (key)
        {
            case "ShowMetricsOverlay": _params.ShowMetricsOverlay = v; break;
            case "UseTypographic": _params.UseTypographic = v; break;
            case "LineLimit": _params.LineLimit = v; break;
            case "RightToLeft": _params.RightToLeft = v; break;
            case "VerticalFlow": _params.VerticalFlow = v; break;
        }
    }

    private int GetChoiceIndex(string key, string[] choices) => key switch
    {
        "FontFamilyName" => Math.Max(0, Array.IndexOf(choices, _params.FontFamilyName)),
        "HotkeyIndex" => Math.Clamp(_params.HotkeyIndex, 0, Math.Max(0, choices.Length - 1)),
        "ThemeIndex" => Math.Clamp(_params.ThemeIndex, 0, Math.Max(0, choices.Length - 1)),
        _ => 0,
    };

    private void SetChoiceParam(string key, int idx, string[] choices)
    {
        switch (key)
        {
            case "FontFamilyName" when idx < choices.Length: _params.FontFamilyName = choices[idx]; break;
            case "HotkeyIndex": _params.HotkeyIndex = idx; break;
            case "ThemeIndex": _params.ThemeIndex = idx; break;
        }
    }

    private static string FormatCategory(TypographyCategory cat) => cat switch
    {
        TypographyCategory.Specimens => "SPECIMENS & HINTING",
        TypographyCategory.Layout => "LAYOUT & TABULAR",
        TypographyCategory.Controls => "UI CONTROLS & RANGES",
        TypographyCategory.VectorEffects => "VECTOR & SHADERS",
        TypographyCategory.GlobalScripts => "GLOBAL & BIDI",
        _ => "STUDIO",
    };
}
