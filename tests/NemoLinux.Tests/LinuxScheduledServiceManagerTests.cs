using System.Diagnostics;
using NemoLinux;

namespace NemoLinux.Tests;

public sealed class LinuxScheduledServiceManagerTests
{
    [Fact]
    public async Task Enabling_installs_private_systemd_units_and_uses_dotnet_host_correctly()
    {
        using var temp = new TempDirectory();
        var commands = new List<string[]>();
        var manager = new LinuxScheduledServiceManager(temp.Path, "/opt/Nemo Linux/dotnet", "/opt/Nemo Linux/NemoLinux.dll",
            (args, _) => { commands.Add(args); return Task.FromResult((0, "", "")); });

        await manager.SetEnabledAsync(true);

        var servicePath = Path.Combine(temp.Path, "systemd", "user", "nemo-linux-schedule.service");
        var timerPath = Path.Combine(temp.Path, "systemd", "user", "nemo-linux-schedule.timer");
        var service = File.ReadAllText(servicePath);
        Assert.Contains("ExecStart=\"/opt/Nemo Linux/dotnet\" \"/opt/Nemo Linux/NemoLinux.dll\" --scheduled-session-check", service, StringComparison.Ordinal);
        Assert.Contains("OnCalendar=*-*-* *:*:00", File.ReadAllText(timerPath), StringComparison.Ordinal);
        var environmentUnit = LinuxScheduledServiceManager.BuildServiceUnit("/opt/nemo", "", new Dictionary<string, string> { ["WAYLAND_DISPLAY"] = "wayland-1" });
        Assert.Contains("Environment=\"WAYLAND_DISPLAY=wayland-1\"", environmentUnit, StringComparison.Ordinal);
        Assert.Equal(new[] { "daemon-reload", "enable", "--now", "nemo-linux-schedule.timer" }, commands.SelectMany(x => x));
        if (OperatingSystem.IsLinux())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(servicePath));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(timerPath));
        }

        await manager.SetEnabledAsync(false);
        Assert.False(File.Exists(servicePath));
        Assert.False(File.Exists(timerPath));
        Assert.Equal("disable", commands[2][0]);
    }

    [Fact]
    public async Task Disabling_when_no_timer_exists_does_not_call_systemd()
    {
        using var temp = new TempDirectory();
        var called = false;
        var manager = new LinuxScheduledServiceManager(temp.Path, "/opt/nemo", "", (_, _) =>
        {
            called = true;
            return Task.FromResult((1, "", "no systemd user session"));
        });

        await manager.SetEnabledAsync(false);

        Assert.False(called);
    }

    [Fact]
    public async Task Generated_timer_and_service_pass_systemd_unit_verification()
    {
        if (!OperatingSystem.IsLinux()) return;
        using var temp = new TempDirectory();
        Directory.CreateDirectory(temp.Path);
        var servicePath = Path.Combine(temp.Path, "nemo-linux-schedule.service");
        var timerPath = Path.Combine(temp.Path, "nemo-linux-schedule.timer");
        await File.WriteAllTextAsync(servicePath, LinuxScheduledServiceManager.BuildServiceUnit("/bin/true", "", new Dictionary<string, string>
        {
            ["HOME"] = "/tmp/nemo-test",
            ["XDG_RUNTIME_DIR"] = "/run/user/1000",
            ["DBUS_SESSION_BUS_ADDRESS"] = "unix:path=/run/user/1000/bus"
        }));
        await File.WriteAllTextAsync(timerPath, LinuxScheduledServiceManager.TimerUnit);

        var start = new ProcessStartInfo("systemd-analyze") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("verify");
        start.ArgumentList.Add(servicePath);
        start.ArgumentList.Add(timerPath);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("systemd-analyze didn't start.");
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();

        Assert.True(process.ExitCode == 0, (await outputTask) + Environment.NewLine + (await errorTask));
    }

    [Fact]
    public void Scheduled_start_lease_prevents_parallel_gui_and_timer_requests()
    {
        using var temp = new TempDirectory();
        using var first = LinuxScheduledStartLease.TryAcquire(temp.Path);

        Assert.NotNull(first);
        Assert.Null(LinuxScheduledStartLease.TryAcquire(temp.Path));
        first!.Dispose();
        using var next = LinuxScheduledStartLease.TryAcquire(temp.Path);
        Assert.NotNull(next);
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory() => Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nemo-linux-scheduled-tests", Guid.NewGuid().ToString("N"));
        public string Path { get; }
        public void Dispose() { if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true); }
    }
}
