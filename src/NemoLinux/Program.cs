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
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();
}
