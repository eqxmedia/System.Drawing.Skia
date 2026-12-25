using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace HtmlRendererRedirectSample.Avalonia;

internal sealed class App : Application
{
    internal static string PluginPath { get; set; } = string.Empty;
    internal static string FacadePath { get; set; } = string.Empty;

    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Light;
        Styles.Add(new FluentTheme());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow(PluginPath, FacadePath);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
