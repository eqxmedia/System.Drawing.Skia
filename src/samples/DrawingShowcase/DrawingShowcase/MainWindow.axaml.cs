using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using DrawingShowcase.Abstractions;
using DrawingShowcase.Engine.Skia;
using DrawingShowcase.Models;
using DrawingShowcase.Services;
#if HAS_GDIPLUS_REFERENCE
using DrawingShowcase.Engine.Common;
#endif

namespace DrawingShowcase;

public sealed partial class MainWindow : Window
{
    private const int RenderWidth = 620;
    private const int RenderHeight = 440;

    private readonly IDrawingEngine _skiaEngine;
    private readonly IDrawingEngine? _gdiEngine;
    private readonly List<Button> _navButtons = [];
    private readonly Dictionary<string, Button> _sceneButtons = new(StringComparer.OrdinalIgnoreCase);

    private SceneDescriptor? _activeScene;
    private SceneParameters _parameters = SceneParameters.Default;
    private ComparisonViewMode _viewMode = ComparisonViewMode.SideBySide;
    private RenderedFrame? _lastSkiaFrame;
    private RenderedFrame? _lastGdiFrame;
    private WriteableBitmap? _skiaBitmap;
    private WriteableBitmap? _gdiBitmap;
    private WriteableBitmap? _diffBitmap;
    private List<SuiteRunRow> _suiteRows = [];
    private bool _isUpdatingControls;

    private bool IsDarkThemeActive
        => (Application.Current?.RequestedThemeVariant ?? ThemeVariant.Dark) != ThemeVariant.Light;

    private SceneParameters CreateDefaultParameters()
        => SceneParameters.Default with { DarkTheme = IsDarkThemeActive };

    public MainWindow()
    {
        InitializeComponent();

        _parameters = CreateDefaultParameters();
        _skiaEngine = new SkiaDrawingEngine();
#if HAS_GDIPLUS_REFERENCE
        if (OperatingSystem.IsWindows())
        {
            _gdiEngine = new CommonDrawingEngine();
        }
#else
        _gdiEngine = null;
#endif

        ConfigureEngineStatus();
        SearchBox.PlaceholderText = $"Filter {_skiaEngine.Scenes.Count} scenes...";
        BtnRunSuite.Content = $"▶  Run All {_skiaEngine.Scenes.Count} Parity & Benchmark Tests";
        WireEvents();
        BuildSidebar(filter: null);
        ShowOverviewPage();
        RunFullSuite();
    }

    private void ConfigureEngineStatus()
    {
        if (_gdiEngine is not null)
        {
            EngineStatusTitle.Text = "Dual-Engine Live Parity";
            EngineStatusSubtitle.Text = "Windows GDI+ (System.Drawing.Common) vs System.Drawing.Skia";
        }
        else
        {
            EngineStatusTitle.Text = "Skia Cross-Platform Mode";
            EngineStatusSubtitle.Text = "Running System.Drawing.Skia (GDI+ reference requires Windows)";
            _viewMode = ComparisonViewMode.SkiaOnly;
            BtnModeSideBySide.IsEnabled = false;
            BtnModeCurtain.IsEnabled = false;
            BtnModeDiff.IsEnabled = false;
            BtnModeGdi.IsEnabled = false;
            UpdateViewModeButtons();
        }
    }

    private void WireEvents()
    {
        SearchBox.TextChanged += (_, _) => BuildSidebar(SearchBox.Text);
        BtnToggleTheme.Click += (_, _) => ToggleTheme();
        BtnToggleCode.Click += (_, _) => CodeDrawer.IsVisible = !CodeDrawer.IsVisible;
        BtnResetParams.Click += (_, _) =>
        {
            _parameters = CreateDefaultParameters();
            if (_activeScene is not null)
            {
                BuildParameterInspector(_activeScene);
                RenderActiveScene();
            }
        };

        BtnModeSideBySide.Click += (_, _) => SetViewMode(ComparisonViewMode.SideBySide);
        BtnModeCurtain.Click += (_, _) => SetViewMode(ComparisonViewMode.CurtainSplit);
        BtnModeDiff.Click += (_, _) => SetViewMode(ComparisonViewMode.DiffHeatmap);
        BtnModeSkia.Click += (_, _) => SetViewMode(ComparisonViewMode.SkiaOnly);
        BtnModeGdi.Click += (_, _) => SetViewMode(ComparisonViewMode.GdiPlusOnly);

        ToleranceSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property == Slider.ValueProperty)
            {
                int tol = (int)ToleranceSlider.Value;
                ToleranceValueText.Text = $"±{tol}";
                RecomputeComparisonMetrics();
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

        BtnRunSuite.Click += (_, _) => RunFullSuite();
        BtnCopyReport.Click += async (_, _) => await CopyMarkdownReportAsync();
        BtnCopyCode.Click += async (_, _) => await CopyActiveCodeAsync();
        BtnJumpHero.Click += (_, _) => OpenSceneById("enterprise-dashboard");
        BtnToggleInteropAnim.Click += (_, _) =>
        {
            InteropCanvas.IsAnimationRunning = !InteropCanvas.IsAnimationRunning;
            BtnToggleInteropAnim.Content = InteropCanvas.IsAnimationRunning ? "Pause Animation" : "Resume Animation";
        };
    }

    private void ToggleTheme()
    {
        if (Application.Current is null) return;
        bool wasDark = IsDarkThemeActive;
        Application.Current.RequestedThemeVariant = wasDark ? ThemeVariant.Light : ThemeVariant.Dark;
        BtnToggleTheme.Content = wasDark ? "Dark Theme" : "Light Theme";
        _parameters = _parameters with { DarkTheme = IsDarkThemeActive };
        RunFullSuite();
        if (_activeScene is not null)
        {
            PopulateHighlightBadges(_activeScene);
            RenderActiveScene();
        }

        InteropCanvas.InvalidateVisual();
    }

    private void BuildSidebar(string? filter)
    {
        SidebarNavPanel.Children.Clear();
        _navButtons.Clear();
        _sceneButtons.Clear();

        string query = (filter ?? string.Empty).Trim();

        // Top studio pages
        if (string.IsNullOrEmpty(query))
        {
            AddSectionHeader("STUDIO");
            var overviewBtn = CreateNavButton("Overview & Parity Suite", isOverview: true);
            overviewBtn.Click += (_, _) => ShowOverviewPage();
            SidebarNavPanel.Children.Add(overviewBtn);
            _navButtons.Add(overviewBtn);

            var interopBtn = CreateNavButton("Live 60fps Avalonia Interop", isOverview: false);
            interopBtn.Tag = "INTEROP";
            interopBtn.Click += (_, _) => ShowInteropPage();
            SidebarNavPanel.Children.Add(interopBtn);
            _navButtons.Add(interopBtn);
        }

        // Grouped scenes
        var grouped = _skiaEngine.Scenes
            .Where(s => string.IsNullOrEmpty(query)
                        || s.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || s.Subtitle.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || s.Category.ToString().Contains(query, StringComparison.OrdinalIgnoreCase))
            .GroupBy(s => s.Category);

        foreach (var group in grouped)
        {
            AddSectionHeader(FormatCategory(group.Key).ToUpperInvariant());
            foreach (var scene in group)
            {
                var btn = CreateNavButton(scene.Title, isOverview: false);
                btn.Tag = scene.Id;
                btn.Click += (_, _) => SelectScene(scene);
                SidebarNavPanel.Children.Add(btn);
                _navButtons.Add(btn);
                _sceneButtons[scene.Id] = btn;
            }
        }

        RefreshNavActiveState();
    }

    private void AddSectionHeader(string text)
    {
        SidebarNavPanel.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = 10.5,
            FontWeight = FontWeight.Bold,
            Margin = new Thickness(12, 14, 8, 4),
            Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
        });
    }

    private static Button CreateNavButton(string text, bool isOverview)
    {
        var btn = new Button
        {
            Content = text,
            Tag = isOverview ? "OVERVIEW" : null,
        };
        btn.Classes.Add("navItem");
        return btn;
    }

    private void RefreshNavActiveState()
    {
        string activeTag = OverviewPage.IsVisible
            ? "OVERVIEW"
            : (InteropPage.IsVisible ? "INTEROP" : (_activeScene?.Id ?? string.Empty));

        foreach (var btn in _navButtons)
        {
            bool isActive = string.Equals(btn.Tag as string, activeTag, StringComparison.OrdinalIgnoreCase);
            btn.Classes.Set("active", isActive);
        }
    }

    private void ShowOverviewPage()
    {
        InteropCanvas.IsAnimationRunning = false;
        OverviewPage.IsVisible = true;
        ScenePage.IsVisible = false;
        InteropPage.IsVisible = false;
        ViewModeBar.IsVisible = false;
        BtnToggleCode.IsVisible = false;
        PageTitleText.Text = "Executive Overview & Parity Suite";
        CategoryPillText.Text = "STUDIO";
        RefreshNavActiveState();
    }

    private void ShowInteropPage()
    {
        OverviewPage.IsVisible = false;
        ScenePage.IsVisible = false;
        InteropPage.IsVisible = true;
        ViewModeBar.IsVisible = false;
        BtnToggleCode.IsVisible = false;
        InteropCanvas.IsAnimationRunning = true;
        BtnToggleInteropAnim.Content = "Pause Animation";
        PageTitleText.Text = "Live Avalonia ↔ System.Drawing.Skia Interop";
        CategoryPillText.Text = "60 FPS";
        RefreshNavActiveState();
    }

    private void OpenSceneById(string sceneId)
    {
        var scene = _skiaEngine.Scenes.FirstOrDefault(s => s.Id.Equals(sceneId, StringComparison.OrdinalIgnoreCase));
        if (scene is not null)
        {
            SelectScene(scene);
        }
    }

    private void SelectScene(SceneDescriptor scene)
    {
        InteropCanvas.IsAnimationRunning = false;
        _activeScene = scene;
        _parameters = CreateDefaultParameters();

        OverviewPage.IsVisible = false;
        InteropPage.IsVisible = false;
        ScenePage.IsVisible = true;
        ViewModeBar.IsVisible = true;
        BtnToggleCode.IsVisible = true;

        PageTitleText.Text = scene.Title;
        CategoryPillText.Text = FormatCategory(scene.Category).ToUpperInvariant();
        SceneDescriptionText.Text = scene.Description;
        SourceCodeText.Text = scene.SourceCode;

        PopulateHighlightBadges(scene);

        BuildParameterInspector(scene);
        UpdateViewModeButtons();
        RefreshNavActiveState();
        RenderActiveScene();
    }

    private void PopulateHighlightBadges(SceneDescriptor scene)
    {
        bool dark = IsDarkThemeActive;
        HighlightsPanel.Children.Clear();
        foreach (var highlight in scene.Highlights)
        {
            HighlightsPanel.Children.Add(new Border
            {
                Margin = new Thickness(0, 0, 6, 6),
                Padding = new Thickness(8, 3),
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(dark ? Color.FromArgb(46, 99, 102, 241) : Color.FromArgb(28, 79, 70, 229)),
                Child = new TextBlock
                {
                    Text = highlight,
                    FontSize = 11,
                    Foreground = new SolidColorBrush(dark ? Color.FromRgb(165, 180, 252) : Color.FromRgb(67, 56, 202)),
                },
            });
        }
    }

    private void BuildParameterInspector(SceneDescriptor scene)
    {
        _isUpdatingControls = true;
        ParametersPanel.Children.Clear();

        if (scene.Parameters.Length == 0)
        {
            ParametersPanel.Children.Add(new TextBlock
            {
                Text = "This scene uses fixed benchmark geometry.",
                FontSize = 12,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
            });
            _isUpdatingControls = false;
            return;
        }

        foreach (var spec in scene.Parameters)
        {
            switch (spec.Kind)
            {
                case ParameterControlKind.Toggle:
                {
                    var toggle = new ToggleSwitch
                    {
                        Content = spec.Label,
                        IsChecked = GetBoolParam(spec.Key),
                        FontSize = 12.5,
                    };
                    toggle.IsCheckedChanged += (_, _) =>
                    {
                        if (_isUpdatingControls) return;
                        SetBoolParam(spec.Key, toggle.IsChecked == true);
                        RenderActiveScene();
                    };
                    ParametersPanel.Children.Add(toggle);
                    break;
                }

                case ParameterControlKind.Slider:
                {
                    double current = GetDoubleParam(spec.Key);
                    var valueText = new TextBlock
                    {
                        Text = FormatValue(current, spec),
                        FontSize = 11.5,
                        FontWeight = FontWeight.SemiBold,
                        Foreground = new SolidColorBrush(Color.FromRgb(129, 140, 248)),
                    };
                    var hdr = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                    hdr.Children.Add(new TextBlock { Text = spec.Label, FontSize = 12 });
                    Grid.SetColumn(valueText, 1);
                    hdr.Children.Add(valueText);

                    var slider = new Slider
                    {
                        Minimum = spec.Minimum,
                        Maximum = spec.Maximum,
                        Value = current,
                        TickFrequency = spec.Step,
                        IsSnapToTickEnabled = true,
                    };
                    slider.PropertyChanged += (_, e) =>
                    {
                        if (_isUpdatingControls || e.Property != Slider.ValueProperty) return;
                        SetDoubleParam(spec.Key, slider.Value);
                        valueText.Text = FormatValue(slider.Value, spec);
                        RenderActiveScene();
                    };

                    var block = new StackPanel { Spacing = 2 };
                    block.Children.Add(hdr);
                    block.Children.Add(slider);
                    ParametersPanel.Children.Add(block);
                    break;
                }

                case ParameterControlKind.Choice:
                {
                    var combo = new ComboBox
                    {
                        ItemsSource = spec.Choices ?? [],
                        SelectedIndex = GetIntParam(spec.Key),
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        FontSize = 12,
                    };
                    combo.SelectionChanged += (_, _) =>
                    {
                        if (_isUpdatingControls || combo.SelectedIndex < 0) return;
                        SetIntParam(spec.Key, combo.SelectedIndex);
                        RenderActiveScene();
                    };

                    var block = new StackPanel { Spacing = 4 };
                    block.Children.Add(new TextBlock { Text = spec.Label, FontSize = 12 });
                    block.Children.Add(combo);
                    ParametersPanel.Children.Add(block);
                    break;
                }
            }
        }

        _isUpdatingControls = false;
    }

    private void SetViewMode(ComparisonViewMode mode)
    {
        if (_gdiEngine is null && mode != ComparisonViewMode.SkiaOnly)
        {
            return;
        }

        _viewMode = mode;
        UpdateViewModeButtons();
        ApplyViewModeLayout();
    }

    private void UpdateViewModeButtons()
    {
        BtnModeSideBySide.Classes.Set("active", _viewMode == ComparisonViewMode.SideBySide);
        BtnModeCurtain.Classes.Set("active", _viewMode == ComparisonViewMode.CurtainSplit);
        BtnModeDiff.Classes.Set("active", _viewMode == ComparisonViewMode.DiffHeatmap);
        BtnModeSkia.Classes.Set("active", _viewMode == ComparisonViewMode.SkiaOnly);
        BtnModeGdi.Classes.Set("active", _viewMode == ComparisonViewMode.GdiPlusOnly);
    }

    private void RenderActiveScene()
    {
        if (_activeScene is null) return;

        _lastSkiaFrame = _skiaEngine.Render(_activeScene.Id, RenderWidth, RenderHeight, _parameters);
        _lastGdiFrame = _gdiEngine?.Render(_activeScene.Id, RenderWidth, RenderHeight, _parameters);

        _skiaBitmap?.Dispose();
        _gdiBitmap?.Dispose();
        _skiaBitmap = _lastSkiaFrame.Succeeded
            ? BitmapBridge.FromBgra(_lastSkiaFrame.BgraPixels, _lastSkiaFrame.Width, _lastSkiaFrame.Height)
            : null;
        _gdiBitmap = _lastGdiFrame is { Succeeded: true }
            ? BitmapBridge.FromBgra(_lastGdiFrame.BgraPixels, _lastGdiFrame.Width, _lastGdiFrame.Height)
            : null;

        MetricSkiaTime.Text = $"Skia: {_lastSkiaFrame.ElapsedMs:F2} ms";
        MetaSkiaText.Text = $"Skia: {_lastSkiaFrame.Error ?? _lastSkiaFrame.Metadata ?? "OK"}";

        if (_lastGdiFrame is not null)
        {
            MetricGdiTime.Text = $"GDI+: {_lastGdiFrame.ElapsedMs:F2} ms";
            MetaGdiText.Text = $"GDI+: {_lastGdiFrame.Error ?? _lastGdiFrame.Metadata ?? "OK"}";
            double ratio = _lastSkiaFrame.ElapsedMs > 0.001 ? _lastGdiFrame.ElapsedMs / _lastSkiaFrame.ElapsedMs : 1.0;
            MetricSpeedup.Text = ratio >= 1.0 ? $"{ratio:F2}× faster" : $"{1.0 / ratio:F2}× slower";
            MetricSpeedup.Foreground = new SolidColorBrush(ratio >= 1.0 ? Color.FromRgb(52, 211, 153) : Color.FromRgb(251, 191, 36));
        }
        else
        {
            MetricGdiTime.Text = "GDI+: Windows only";
            MetaGdiText.Text = "GDI+: Unavailable on non-Windows host";
            MetricSpeedup.Text = string.Empty;
        }

        RecomputeComparisonMetrics();
    }

    private void RecomputeComparisonMetrics()
    {
        _diffBitmap?.Dispose();
        _diffBitmap = null;

        if (_lastGdiFrame is { Succeeded: true } && _lastSkiaFrame is { Succeeded: true })
        {
            int tol = (int)ToleranceSlider.Value;
            var diff = PixelComparator.Compare(_lastGdiFrame, _lastSkiaFrame, tol);
            _diffBitmap = BitmapBridge.FromBgra(diff.DiffHeatmapBgra, _lastSkiaFrame.Width, _lastSkiaFrame.Height);
            MetricParity.Text = $"Match: {diff.MatchPercent:F2}%";
            MetricDelta.Text = $"Mean Δ: {diff.MeanDelta:F2}  ·  Max Δ: {diff.MaxDelta}";
        }
        else
        {
            MetricParity.Text = _gdiEngine is null ? "Single-Engine Mode" : "Match: —";
            MetricDelta.Text = string.Empty;
        }

        ApplyViewModeLayout();
    }

    private void ApplyViewModeLayout()
    {
        DualPaneGrid.IsVisible = _viewMode is ComparisonViewMode.SideBySide or ComparisonViewMode.DiffHeatmap;
        CurtainPane.IsVisible = _viewMode == ComparisonViewMode.CurtainSplit;
        SinglePane.IsVisible = _viewMode is ComparisonViewMode.SkiaOnly or ComparisonViewMode.GdiPlusOnly;

        switch (_viewMode)
        {
            case ComparisonViewMode.SideBySide:
                LeftPaneTitle.Text = "System.Drawing.Common (Windows GDI+)";
                LeftPaneBadge.Text = "REFERENCE";
                RightPaneTitle.Text = "System.Drawing.Skia (SkiaSharp)";
                RightPaneBadge.Text = "SHIM";
                LeftCanvasImage.Source = _gdiBitmap;
                RightCanvasImage.Source = _skiaBitmap;
                break;

            case ComparisonViewMode.DiffHeatmap:
                LeftPaneTitle.Text = "System.Drawing.Skia Output";
                LeftPaneBadge.Text = "SKIA";
                RightPaneTitle.Text = $"Pixel Delta Heatmap (tolerance ±{(int)ToleranceSlider.Value})";
                RightPaneBadge.Text = "DIFF";
                LeftCanvasImage.Source = _skiaBitmap;
                RightCanvasImage.Source = _diffBitmap;
                break;

            case ComparisonViewMode.CurtainSplit:
                CurtainControl.LeftBitmap = _gdiBitmap;
                CurtainControl.RightBitmap = _skiaBitmap;
                break;

            case ComparisonViewMode.SkiaOnly:
                SinglePaneTitle.Text = "System.Drawing.Skia (Cross-Platform SkiaSharp)";
                SingleCanvasImage.Source = _skiaBitmap;
                break;

            case ComparisonViewMode.GdiPlusOnly:
                SinglePaneTitle.Text = "System.Drawing.Common (Windows GDI+)";
                SingleCanvasImage.Source = _gdiBitmap;
                break;
        }
    }

    private void OnPixelHovered(int x, int y)
    {
        bool hasSkia = PixelComparator.TryGetPixel(_lastSkiaFrame, x, y, out byte sr, out byte sg, out byte sb, out _);
        bool hasGdi = PixelComparator.TryGetPixel(_lastGdiFrame, x, y, out byte gr, out byte gg, out byte gb, out _);

        if (hasGdi && hasSkia)
        {
            int delta = Math.Max(Math.Abs(gr - sr), Math.Max(Math.Abs(gg - sg), Math.Abs(gb - sb)));
            GdiPixelSwatch.IsVisible = true;
            SkiaPixelSwatch.IsVisible = true;
            GdiPixelSwatch.Background = new SolidColorBrush(Color.FromRgb(gr, gg, gb));
            SkiaPixelSwatch.Background = new SolidColorBrush(Color.FromRgb(sr, sg, sb));
            PixelInspectorText.Text = $"({x},{y}) GDI #{gr:X2}{gg:X2}{gb:X2} vs Skia #{sr:X2}{sg:X2}{sb:X2} Δ={delta}";
        }
        else if (hasSkia)
        {
            GdiPixelSwatch.IsVisible = false;
            SkiaPixelSwatch.IsVisible = true;
            SkiaPixelSwatch.Background = new SolidColorBrush(Color.FromRgb(sr, sg, sb));
            PixelInspectorText.Text = $"({x},{y}) Skia #{sr:X2}{sg:X2}{sb:X2}";
        }
    }

    private void OnPixelExited()
    {
        GdiPixelSwatch.IsVisible = false;
        SkiaPixelSwatch.IsVisible = false;
        PixelInspectorText.Text = "Hover canvas to inspect RGBA";
    }

    private void RunFullSuite()
    {
        _suiteRows = [];
        SuiteRowsPanel.Children.Clear();
        CopyFeedbackText.Text = string.Empty;

        SceneParameters suiteParams = CreateDefaultParameters();
        int tol = 12;
        foreach (var scene in _skiaEngine.Scenes)
        {
            // Warm up once, then measure cleanly.
            _ = _skiaEngine.Render(scene.Id, RenderWidth, RenderHeight, suiteParams);
            var skia = _skiaEngine.Render(scene.Id, RenderWidth, RenderHeight, suiteParams);

            RenderedFrame? gdi = null;
            if (_gdiEngine is not null)
            {
                _ = _gdiEngine.Render(scene.Id, RenderWidth, RenderHeight, suiteParams);
                gdi = _gdiEngine.Render(scene.Id, RenderWidth, RenderHeight, suiteParams);
            }

            double match = 0;
            int maxDelta = 0;
            double speedup = 1.0;
            if (gdi is { Succeeded: true } && skia.Succeeded)
            {
                var diff = PixelComparator.Compare(gdi, skia, tol);
                match = diff.MatchPercent;
                maxDelta = diff.MaxDelta;
                speedup = skia.ElapsedMs > 0.001 ? gdi.ElapsedMs / skia.ElapsedMs : 1.0;
            }

            var row = new SuiteRunRow(
                scene.Id,
                scene.Title,
                FormatCategory(scene.Category),
                gdi?.ElapsedMs ?? 0,
                skia.ElapsedMs,
                speedup,
                match,
                maxDelta,
                gdi is { Succeeded: true },
                skia.Succeeded ? "PASS" : "ERR");

            _suiteRows.Add(row);
            SuiteRowsPanel.Children.Add(BuildSuiteRowElement(row));
        }

        int passed = _suiteRows.Count(r => r.Status == "PASS");
        KpiScenesValue.Text = $"{passed} / {_suiteRows.Count}";

        var withGdi = _suiteRows.Where(r => r.HasGdiReference).ToList();
        if (withGdi.Count > 0)
        {
            double avgParity = withGdi.Average(r => r.MatchPercent);
            double avgGdi = withGdi.Average(r => r.GdiMs);
            double avgSkia = withGdi.Average(r => r.SkiaMs);
            double overallSpeedup = avgSkia > 0.001 ? avgGdi / avgSkia : 1.0;

            KpiParityValue.Text = $"{avgParity:F1}%";
            KpiSpeedupValue.Text = $"{overallSpeedup:F2}×";
            KpiSpeedupSub.Text = $"Avg {avgSkia:F2} ms vs {avgGdi:F2} ms GDI+";
            SuiteStatusText.Text = $"Completed {passed}/{_suiteRows.Count} scenes · Avg Parity {avgParity:F1}% · Avg Skia {avgSkia:F2} ms vs GDI+ {avgGdi:F2} ms";
        }
        else
        {
            double avgSkia = _suiteRows.Average(r => r.SkiaMs);
            KpiParityValue.Text = "Skia OK";
            KpiSpeedupValue.Text = $"{avgSkia:F2} ms";
            KpiSpeedupSub.Text = "Average Skia render time";
            SuiteStatusText.Text = $"Completed {passed}/{_suiteRows.Count} scenes on System.Drawing.Skia (avg {avgSkia:F2} ms).";
        }
    }

    private Control BuildSuiteRowElement(SuiteRunRow row)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("2.4*,1.2*,0.9*,0.9*,0.9*,1.1*,0.9*") };

        grid.Children.Add(new TextBlock
        {
            Text = row.Title,
            FontSize = 12.5,
            FontWeight = FontWeight.Medium,
            VerticalAlignment = VerticalAlignment.Center,
        });

        var cat = new TextBlock
        {
            Text = row.Category,
            FontSize = 11.5,
            Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(cat, 1);
        grid.Children.Add(cat);

        var gdiTxt = new TextBlock
        {
            Text = row.HasGdiReference ? $"{row.GdiMs:F2}" : "—",
            FontSize = 12,
            FontFamily = new FontFamily("Consolas, Cascadia Mono, monospace"),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(gdiTxt, 2);
        grid.Children.Add(gdiTxt);

        var skiaTxt = new TextBlock
        {
            Text = $"{row.SkiaMs:F2}",
            FontSize = 12,
            FontFamily = new FontFamily("Consolas, Cascadia Mono, monospace"),
            Foreground = new SolidColorBrush(Color.FromRgb(56, 189, 248)),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(skiaTxt, 3);
        grid.Children.Add(skiaTxt);

        var ratioTxt = new TextBlock
        {
            Text = row.HasGdiReference ? $"{row.Speedup:F2}×" : "—",
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            Foreground = new SolidColorBrush(row.Speedup >= 1.0 ? Color.FromRgb(52, 211, 153) : Color.FromRgb(251, 191, 36)),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(ratioTxt, 4);
        grid.Children.Add(ratioTxt);

        var parityTxt = new TextBlock
        {
            Text = row.HasGdiReference ? $"{row.MatchPercent:F1}%" : row.Status,
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            Foreground = new SolidColorBrush(row.MatchPercent >= 95 ? Color.FromRgb(52, 211, 153) : Color.FromRgb(251, 191, 36)),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(parityTxt, 5);
        grid.Children.Add(parityTxt);

        var inspectBtn = new Button
        {
            Content = "Inspect →",
            HorizontalAlignment = HorizontalAlignment.Right,
            Padding = new Thickness(10, 4),
            FontSize = 11.5,
        };
        inspectBtn.Classes.Add("segBtn");
        inspectBtn.Click += (_, _) => OpenSceneById(row.SceneId);
        Grid.SetColumn(inspectBtn, 6);
        grid.Children.Add(inspectBtn);

        return new Border
        {
            Padding = new Thickness(12, 7),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(0, 0, 0, 1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(40, 148, 163, 184)),
            Child = grid,
        };
    }

    private async Task CopyMarkdownReportAsync()
    {
        if (Clipboard is null) return;
        var sb = new StringBuilder();
        sb.AppendLine("# System.Drawing.Skia Parity & Benchmark Report");
        sb.AppendLine();
        sb.AppendLine("| Scene | Category | GDI+ (ms) | Skia (ms) | Ratio | Pixel Match (±12) |");
        sb.AppendLine("| --- | --- | ---: | ---: | ---: | ---: |");
        foreach (var r in _suiteRows)
        {
            string gdi = r.HasGdiReference ? $"{r.GdiMs:F2}" : "N/A";
            string ratio = r.HasGdiReference ? $"{r.Speedup:F2}x" : "N/A";
            string match = r.HasGdiReference ? $"{r.MatchPercent:F1}%" : r.Status;
            sb.AppendLine($"| {r.Title} | {r.Category} | {gdi} | {r.SkiaMs:F2} | {ratio} | {match} |");
        }

        await Clipboard.SetTextAsync(sb.ToString());
        CopyFeedbackText.Text = "✓ Markdown report copied to clipboard";
    }

    private async Task CopyActiveCodeAsync()
    {
        if (Clipboard is null || _activeScene is null) return;
        await Clipboard.SetTextAsync(_activeScene.SourceCode);
        BtnCopyCode.Content = "✓ Copied";
        await Task.Delay(1200);
        BtnCopyCode.Content = "Copy C#";
    }

    private static string FormatCategory(SceneCategory c) => c switch
    {
        SceneCategory.Enterprise => "Enterprise Demos",
        SceneCategory.Primitives => "Primitives & Curves",
        SceneCategory.Brushes => "Brushes & Gradients",
        SceneCategory.PathsAndRegions => "Paths & Regions",
        SceneCategory.Transforms => "Transforms & Matrix",
        SceneCategory.Typography => "Typography & Bidi",
        SceneCategory.Imaging => "Imaging & Icons",
        SceneCategory.Effects => "Image Effects",
        SceneCategory.Printing => "Printing & Buffers",
        _ => c.ToString(),
    };

    private static string FormatValue(double val, ParameterSpec spec)
        => spec.Step < 1 ? $"{val:F2}{spec.Suffix}" : $"{val:F0}{spec.Suffix}";

    private bool GetBoolParam(string key) => key switch
    {
        "AntiAlias" => _parameters.AntiAlias,
        "FillModeWinding" => _parameters.FillModeWinding,
        _ => false,
    };

    private void SetBoolParam(string key, bool val) => _parameters = key switch
    {
        "AntiAlias" => _parameters with { AntiAlias = val },
        "FillModeWinding" => _parameters with { FillModeWinding = val },
        _ => _parameters,
    };

    private double GetDoubleParam(string key) => key switch
    {
        "PenWidth" => _parameters.PenWidth,
        "Tension" => _parameters.Tension,
        "RotationAngle" => _parameters.RotationAngle,
        "ScaleFactor" => _parameters.ScaleFactor,
        "EffectIntensity" => _parameters.EffectIntensity,
        _ => 0,
    };

    private void SetDoubleParam(string key, double val) => _parameters = key switch
    {
        "PenWidth" => _parameters with { PenWidth = (float)val },
        "Tension" => _parameters with { Tension = (float)val },
        "RotationAngle" => _parameters with { RotationAngle = (float)val },
        "ScaleFactor" => _parameters with { ScaleFactor = (float)val },
        "EffectIntensity" => _parameters with { EffectIntensity = (float)val },
        _ => _parameters,
    };

    private int GetIntParam(string key) => key switch
    {
        "DashStyleIndex" => _parameters.DashStyleIndex,
        "HatchStyleIndex" => _parameters.HatchStyleIndex,
        "TrimmingIndex" => _parameters.TrimmingIndex,
        "HotkeyModeIndex" => _parameters.HotkeyModeIndex,
        "EffectIndex" => _parameters.EffectIndex,
        "PaletteIndex" => _parameters.PaletteIndex,
        _ => 0,
    };

    private void SetIntParam(string key, int val) => _parameters = key switch
    {
        "DashStyleIndex" => _parameters with { DashStyleIndex = val },
        "HatchStyleIndex" => _parameters with { HatchStyleIndex = val },
        "TrimmingIndex" => _parameters with { TrimmingIndex = val },
        "HotkeyModeIndex" => _parameters with { HotkeyModeIndex = val },
        "EffectIndex" => _parameters with { EffectIndex = val },
        "PaletteIndex" => _parameters with { PaletteIndex = val },
        _ => _parameters,
    };
}
