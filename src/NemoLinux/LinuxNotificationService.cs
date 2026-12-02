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

    public bool NotifyWithAction(string title, string body, string label, Action activated)
    {
        if (!OperatingSystem.IsLinux()) return false;
        try
        {
            var start = CreateActionStartInfo(title, body, label);
            var process = Process.Start(start);
            if (process is null) return false;
            _ = ObserveActionAsync(process, activated);
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    private static async Task ObserveActionAsync(Process process, Action activated)
    {
        try
        {
            var action = await process.StandardOutput.ReadToEndAsync().ConfigureAwait(false);
            await process.WaitForExitAsync().ConfigureAwait(false);
            if (action.Trim() == "open") activated();
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException or System.IO.IOException)
        {
        }
        finally { process.Dispose(); }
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

    internal static ProcessStartInfo CreateActionStartInfo(string title, string body, string label)
    {
        var start = CreateStartInfo(title, body);
        start.RedirectStandardOutput = true;
        start.ArgumentList.Add("--action=open=" + label);
        return start;
    }
}
