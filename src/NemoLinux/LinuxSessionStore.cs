using System.Text.Json;
using NemoPc.Core.Api;

namespace NemoLinux;

internal sealed record LinuxActiveSession(string ExerciseId, string ExerciseUrl, DateTimeOffset StartedAt, int Minutes, string Kind);

internal sealed class LinuxSessionStore
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(2);
    private readonly string _path;

    public LinuxSessionStore() : this(GetStateHome()) { }

    internal LinuxSessionStore(string stateHome) => _path = Path.Combine(stateHome, "nemo-linux", "active-session.json");

    public LinuxActiveSession? Load(DateTimeOffset now)
    {
        try
        {
            if (!File.Exists(_path)) return null;
            var session = JsonSerializer.Deserialize<LinuxActiveSession>(File.ReadAllText(_path));
            if (session is null || now - session.StartedAt > Lifetime || !IsSafe(session))
            {
                Clear();
                return null;
            }
            return session;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Clear();
            return null;
        }
    }

    public void Save(LinuxActiveSession session)
    {
        if (!IsSafe(session)) throw new ArgumentException("La séance doit contenir un lien HTTPS valide.", nameof(session));
        var directory = Path.GetDirectoryName(_path)!;
        Directory.CreateDirectory(directory);
        SetDirectoryPermissions(directory);
        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(session));
        SetFilePermissions(temp);
        File.Move(temp, _path, overwrite: true);
        SetFilePermissions(_path);
    }

    public void Clear()
    {
        try { if (File.Exists(_path)) File.Delete(_path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static bool IsSafe(LinuxActiveSession session) =>
        session.ExerciseId.Length > 0 && session.Minutes is > 0 and <= 240 &&
        Uri.TryCreate(session.ExerciseUrl, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

    private static void SetDirectoryPermissions(string path)
    {
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    private static void SetFilePermissions(string path)
    {
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    private static string GetStateHome()
    {
        var root = Environment.GetEnvironmentVariable("XDG_STATE_HOME");
        return string.IsNullOrWhiteSpace(root)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "state")
            : root;
    }
}
