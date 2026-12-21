using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace NemoLinux;

internal sealed class App : Application
{
    private LinuxTrayHost? _trayHost;
    private LinuxInstanceServer? _instanceServer;

    /// <summary>La section à ouvrir au démarrage (<c>--phiby</c>, <c>--jacob</c>…), sinon l'accueil.</summary>
    public static string InitialSection { get; set; } = LinuxInstanceIpc.DefaultSection;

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

    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        Styles.Add(new NemoStyles());
    }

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
        {
            var window = new MainWindow();
            window.SelectSection(InitialSection);
            desktop.MainWindow = window;
            if (OperatingSystem.IsLinux())
            {
                try
                {
                    _trayHost = new LinuxTrayHost(this, window, desktop);
                    window.TrayAvailable = true;
                }
                catch (Exception ex)
                {
                    // Without a StatusNotifier host the tray may be unavailable; the window must stay closable.
                    LinuxDiagnosticLog.RecordFault("desktop", ex);
                    window.TrayAvailable = false;
                }
                try
                {
                    _instanceServer = new LinuxInstanceServer(window);
                    _instanceServer.Start();
                }
                catch (Exception ex)
                {
                    // The app still runs without the single-instance shortcut.
                    LinuxDiagnosticLog.RecordFault("desktop", ex);
                }
                desktop.Exit += (_, _) =>
                {
                    _instanceServer?.Dispose();
                    _instanceServer = null;
                    _trayHost?.Dispose();
                    _trayHost = null;
                };
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}
