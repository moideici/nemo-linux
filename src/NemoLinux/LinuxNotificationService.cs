using System.Diagnostics;
using System.ComponentModel;

namespace NemoLinux;

internal sealed class LinuxNotificationService
{
    public bool Notify(string title, string body)
    {
        if (!OperatingSystem.IsLinux()) return false;
        try
        {
            using var process = Process.Start(CreateStartInfo(title, body));
            return process is not null;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    internal static ProcessStartInfo CreateStartInfo(string title, string body)
    {
        var start = new ProcessStartInfo("notify-send") { UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add("--app-name=Nemo Linux");
        start.ArgumentList.Add("--urgency=normal");
        start.ArgumentList.Add(title);
        start.ArgumentList.Add(body);
        return start;
    }
}
