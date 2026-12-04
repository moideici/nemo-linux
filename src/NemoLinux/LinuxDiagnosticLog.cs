using System.Text.Json;

namespace NemoLinux;

internal sealed record LinuxDiagnosticEvent(DateTimeOffset At, string Area, string ExceptionType);

internal static class LinuxDiagnosticLog
{
    private const int MaxBytes = 512 * 1024;
    private const int MaxEntries = 50;
    private static readonly object Gate = new();
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static void RecordFault(string area, Exception? exception)
    {
        RecordFaultAt(GetPath(), area, exception);
    }

    internal static void RecordFaultAt(string path, string area, Exception? exception)
    {
        if (exception is null) return;
        try
        {
            var record = new LinuxDiagnosticEvent(DateTimeOffset.Now, SafeArea(area), exception.GetType().Name);
            var line = JsonSerializer.Serialize(record, JsonOptions) + Environment.NewLine;
            var directory = Path.GetDirectoryName(path)!;
            lock (Gate)
            {
                Directory.CreateDirectory(directory);
                if (OperatingSystem.IsLinux()) File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                if (File.Exists(path) && new FileInfo(path).Length + line.Length > MaxBytes)
                {
                    var previous = path + ".1";
                    if (File.Exists(previous)) File.Delete(previous);
                    File.Move(path, previous);
                    if (OperatingSystem.IsLinux()) File.SetUnixFileMode(previous, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                }
                File.AppendAllText(path, line);
                if (OperatingSystem.IsLinux()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
        }
        catch
        {
            // A diagnostic failure must never replace or hide the original application error.
        }
    }

    public static IReadOnlyList<LinuxDiagnosticEvent> ReadRecent(int max = MaxEntries)
        => ReadRecentFrom(GetPath(), max);

    internal static IReadOnlyList<LinuxDiagnosticEvent> ReadRecentFrom(string path, int max = MaxEntries)
    {
        try
        {
            if (!File.Exists(path)) return [];
            var backup = path + ".1";
            var lines = (File.Exists(backup) ? File.ReadLines(backup).Concat(File.ReadLines(path)) : File.ReadLines(path))
                .TakeLast(Math.Clamp(max, 0, MaxEntries));
            return lines.Select(line =>
            {
                try { return JsonSerializer.Deserialize<LinuxDiagnosticEvent>(line, JsonOptions); }
                catch (JsonException) { return null; }
            }).Where(item => item is not null).Cast<LinuxDiagnosticEvent>().ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    private static string SafeArea(string? area) => area switch
    {
        "ui" => "ui",
        "task" => "task",
        "background" => "background",
        "unhandled" => "unhandled",
        "account" => "account",
        "systemd" => "systemd",
        "school" => "school",
        "sync" => "sync",
        "session" => "session",
        "settings" => "settings",
        "assistant" => "assistant",
        "browser" => "browser",
        "file" => "file",
        "desktop" => "desktop",
        _ => "application"
    };

    private static string GetPath()
    {
        var root = Environment.GetEnvironmentVariable("XDG_STATE_HOME");
        if (string.IsNullOrWhiteSpace(root)) root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "state");
        return Path.Combine(root, "nemo-linux", "errors.jsonl");
    }
}
