using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace NemoLinux;

internal sealed class App : Application
{
    public App()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
            LinuxDiagnosticLog.RecordFault("unhandled", eventArgs.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, eventArgs) =>
            LinuxDiagnosticLog.RecordFault("background", eventArgs.Exception);
        Dispatcher.UIThread.UnhandledException += (_, eventArgs) =>
            LinuxDiagnosticLog.RecordFault("ui", eventArgs.Exception);
    }

    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow();
        base.OnFrameworkInitializationCompleted();
    }
}
