using System.Diagnostics;

namespace NemoLinux;

internal sealed class LinuxScheduledServiceManager
{
    private readonly string _directory;
    private readonly string _executable;
    private readonly string _assembly;
    private readonly Func<string[], CancellationToken, Task<(int ExitCode, string Output, string Error)>> _run;

    public LinuxScheduledServiceManager()
        : this(GetConfigHome(), Environment.ProcessPath ?? throw new InvalidOperationException("Chemin de l'application inconnu."),
            GetEntryAssemblyPath(), RunSystemctlAsync) { }

    internal LinuxScheduledServiceManager(string configHome, string executable, string assembly,
        Func<string[], CancellationToken, Task<(int ExitCode, string Output, string Error)>>? run = null)
    {
        _directory = Path.Combine(configHome, "systemd", "user");
        _executable = executable;
        _assembly = assembly;
        _run = run ?? RunSystemctlAsync;
    }

    public async Task SetEnabledAsync(bool enabled, CancellationToken ct = default)
    {
        var timerPath = Path.Combine(_directory, "nemo-linux-schedule.timer");
        var servicePath = Path.Combine(_directory, "nemo-linux-schedule.service");
        if (enabled)
        {
            Directory.CreateDirectory(_directory);
            if (OperatingSystem.IsLinux()) File.SetUnixFileMode(_directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            await WritePrivateAsync(servicePath, BuildServiceUnit(_executable, _assembly, CaptureSessionEnvironment()), ct);
            await WritePrivateAsync(timerPath, TimerUnit, ct);
            await RequireSuccess(["daemon-reload"], ct);
            await RequireSuccess(["enable", "--now", "nemo-linux-schedule.timer"], ct);
            return;
        }

        if (!File.Exists(timerPath) && !File.Exists(servicePath)) return;
        // Disable first: if systemd-user is unavailable, keep the unit files so the user can retry after login.
        await RequireSuccess(["disable", "--now", "nemo-linux-schedule.timer"], ct);
        if (File.Exists(timerPath)) File.Delete(timerPath);
        if (File.Exists(servicePath)) File.Delete(servicePath);
        await RequireSuccess(["daemon-reload"], ct);
    }

    internal static string BuildServiceUnit(string executable, string assembly, IReadOnlyDictionary<string, string> environment)
    {
        var command = QuoteSystemdArgument(executable);
        if (!string.IsNullOrWhiteSpace(assembly) && Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            command += " " + QuoteSystemdArgument(assembly);
        command += " --scheduled-session-check";
        var envLines = string.Concat(environment.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => "Environment=" + QuoteSystemdArgument(pair.Key + "=" + pair.Value) + "\n"));
        return "[Unit]\nDescription=Nemo automatic planned-session check (user session only)\n\n[Service]\nType=oneshot\n" + envLines + "ExecStart=" + command + "\n";
    }

    internal const string TimerUnit = "[Unit]\nDescription=Check Nemo planned sessions every minute while this user is logged in\n\n[Timer]\nOnCalendar=*-*-* *:*:00\nPersistent=true\nAccuracySec=15s\nUnit=nemo-linux-schedule.service\n\n[Install]\nWantedBy=timers.target\n";

    private async Task RequireSuccess(string[] arguments, CancellationToken ct)
    {
        var result = await _run(arguments, ct);
        if (result.ExitCode != 0)
            throw new InvalidOperationException("Impossible de configurer le minuteur de session Nemo (systemd --user) : " + SafeDetail(result.Error));
    }

    private static string SafeDetail(string? value)
    {
        var detail = (value ?? "").Trim();
        return detail.Length <= 240 ? detail : detail[..240];
    }

    private static async Task WritePrivateAsync(string path, string content, CancellationToken ct)
    {
        var temp = path + ".tmp";
        await File.WriteAllTextAsync(temp, content, ct);
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.Move(temp, path, overwrite: true);
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    private static string QuoteSystemdArgument(string value) => "\"" + value.Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("\"", "\\\"", StringComparison.Ordinal).Replace("%", "%%", StringComparison.Ordinal) + "\"";

    private static IReadOnlyDictionary<string, string> CaptureSessionEnvironment()
    {
        var names = new[] { "HOME", "PATH", "XDG_CONFIG_HOME", "XDG_DATA_HOME", "XDG_STATE_HOME", "XDG_RUNTIME_DIR", "WAYLAND_DISPLAY", "DISPLAY", "DBUS_SESSION_BUS_ADDRESS", "XDG_CURRENT_DESKTOP" };
        return names.Select(name => (name, value: Environment.GetEnvironmentVariable(name)))
            .Where(item => !string.IsNullOrWhiteSpace(item.value))
            .ToDictionary(item => item.name, item => item.value!, StringComparer.Ordinal);
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunSystemctlAsync(string[] arguments, CancellationToken ct)
    {
        try
        {
            var start = new ProcessStartInfo("systemctl") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
            start.ArgumentList.Add("--user");
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
            using var process = Process.Start(start) ?? throw new InvalidOperationException("systemctl n'a pas démarré.");
            var outputTask = process.StandardOutput.ReadToEndAsync(ct);
            var errorTask = process.StandardError.ReadToEndAsync(ct);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                await process.WaitForExitAsync(CancellationToken.None);
                throw;
            }
            return (process.ExitCode, await outputTask, await errorTask);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or OperationCanceledException)
        {
            if (ct.IsCancellationRequested) throw;
            return (1, "", ex.Message);
        }
    }

    private static string GetConfigHome()
    {
        var root = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        return string.IsNullOrWhiteSpace(root) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config") : root;
    }

    private static string GetEntryAssemblyPath()
    {
        var name = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name;
        return string.IsNullOrWhiteSpace(name) ? "" : Path.Combine(AppContext.BaseDirectory, name + ".dll");
    }
}
