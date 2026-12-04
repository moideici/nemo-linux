using Avalonia;

namespace NemoLinux;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (args is ["--scheduled-session-check"])
        {
            LinuxScheduledSessionRunner.RunOnceAsync().GetAwaiter().GetResult();
            return;
        }
        if (args is ["--self-check"])
        {
            Environment.ExitCode = LinuxSelfCheck.Run();
            return;
        }

        // Relance par un raccourci Hyprland : on réveille l'instance ouverte au lieu d'ouvrir une seconde fenêtre.
        var section = LinuxInstanceIpc.SectionFromArgs(args);
        if (LinuxInstanceIpc.TrySend(LinuxInstanceIpc.SocketPath(), section)) return;
        App.InitialSection = section;
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();
}
