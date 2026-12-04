using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;

namespace NemoLinux;

internal sealed class LinuxTrayActions(Action activate, Action openPhiby, Action openJacob, Action quit)
{
    public void Activate() => activate();
    public void OpenPhiby() => openPhiby();
    public void OpenJacob() => openJacob();
    public void Quit() => quit();

    public static bool ShouldHideOnWindowClose(bool shutdownRequested, bool trayAvailable) => !shutdownRequested && trayAvailable;
}

internal sealed class LinuxTrayHost : IDisposable
{
    private readonly Application _application;
    private readonly TrayIcon _trayIcon;

    public LinuxTrayHost(Application application, MainWindow window, IClassicDesktopStyleApplicationLifetime desktop)
    {
        _application = application;
        var actions = new LinuxTrayActions(
            window.ActivateFromTray,
            window.OpenPhibyFromTray,
            window.OpenJacobFromTray,
            () =>
            {
                window.PrepareForShutdown();
                desktop.Shutdown();
            });

        var menu = new NativeMenu();
        menu.Items.Add(CreateMenuItem("Ouvrir Nemo", actions.Activate));
        menu.Items.Add(CreateMenuItem("Ouvrir Phiby", actions.OpenPhiby));
        menu.Items.Add(CreateMenuItem("Ouvrir Jacob (devoirs)", actions.OpenJacob));
        menu.Items.Add(CreateMenuItem("Quitter Nemo", actions.Quit));

        using var iconStream = typeof(LinuxTrayHost).Assembly.GetManifestResourceStream("NemoLinux.Assets.nemo-linux.ico");
        if (iconStream is null)
            throw new InvalidOperationException("The Nemo tray icon resource is missing.");
        _trayIcon = new TrayIcon
        {
            ToolTipText = "Nemo",
            Icon = new WindowIcon(iconStream),
            Menu = menu
        };
        _trayIcon.Clicked += (_, _) => actions.Activate();
        TrayIcon.SetIcons(application, new TrayIcons { _trayIcon });
    }

    public void Dispose()
    {
        TrayIcon.SetIcons(_application, null);
        _trayIcon.Dispose();
    }

    private static NativeMenuItem CreateMenuItem(string text, Action action)
    {
        var item = new NativeMenuItem(text);
        item.Click += (_, _) => action();
        return item;
    }
}
