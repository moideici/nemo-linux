using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace NemoLinux;

internal sealed class App : Application
{
    public App()
    {
        RequestedThemeVariant = ThemeVariantFor(new LinuxAppearanceStore().Load());
        AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
            LinuxDiagnosticLog.RecordFault("unhandled", eventArgs.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, eventArgs) =>
            LinuxDiagnosticLog.RecordFault("background", eventArgs.Exception);
        Dispatcher.UIThread.UnhandledException += (_, eventArgs) =>
            LinuxDiagnosticLog.RecordFault("ui", eventArgs.Exception);
    }

    public override void Initialize() => Styles.Add(new FluentTheme());

    public static void ApplyTheme(string theme)
    {
        if (Current is App app) app.RequestedThemeVariant = ThemeVariantFor(theme);
    }

    private static ThemeVariant ThemeVariantFor(string theme) => LinuxAppearanceStore.Normalize(theme) switch
    {
        "light" => ThemeVariant.Light,
        "dark" => ThemeVariant.Dark,
        _ => ThemeVariant.Default
    };

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow();
        base.OnFrameworkInitializationCompleted();
    }
}
