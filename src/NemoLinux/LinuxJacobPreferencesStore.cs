using System.Text.Json;

namespace NemoLinux;

internal sealed record LinuxJacobPreferences(bool AutoReview = false);

internal sealed class LinuxJacobPreferencesStore
{
    private readonly string _path;

    public LinuxJacobPreferencesStore() : this(GetConfigHome()) { }

    internal LinuxJacobPreferencesStore(string configHome) => _path = Path.Combine(configHome, "nemo-linux", "jacob.json");

    public LinuxJacobPreferences Load()
    {
        try
        {
            if (!File.Exists(_path)) return new LinuxJacobPreferences();
            return JsonSerializer.Deserialize<LinuxJacobPreferences>(File.ReadAllText(_path)) ?? new LinuxJacobPreferences();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { return new LinuxJacobPreferences(); }
    }

    public void Save(LinuxJacobPreferences preferences)
    {
        var directory = Path.GetDirectoryName(_path)!;
        Directory.CreateDirectory(directory);
        SetDirectoryPermissions(directory);
        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(preferences));
        SetFilePermissions(temp);
        File.Move(temp, _path, overwrite: true);
        SetFilePermissions(_path);
    }

    private static void SetDirectoryPermissions(string path)
    {
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    private static void SetFilePermissions(string path)
    {
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    private static string GetConfigHome()
    {
        var root = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        return string.IsNullOrWhiteSpace(root)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config")
            : root;
    }
}
