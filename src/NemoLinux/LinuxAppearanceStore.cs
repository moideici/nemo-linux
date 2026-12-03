using System.Text.Json;

namespace NemoLinux;

internal sealed record LinuxAppearancePreferences(string Theme = "system");

internal sealed class LinuxAppearanceStore
{
    private readonly string _path;

    public LinuxAppearanceStore() : this(GetConfigHome()) { }

    internal LinuxAppearanceStore(string configHome) => _path = Path.Combine(configHome, "nemo-linux", "appearance.json");

    public string Load()
    {
        try
        {
            if (!File.Exists(_path)) return "system";
            var value = JsonSerializer.Deserialize<LinuxAppearancePreferences>(File.ReadAllText(_path))?.Theme;
            return Normalize(value);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { return "system"; }
    }

    public void Save(string theme)
    {
        theme = Normalize(theme);
        var directory = Path.GetDirectoryName(_path)!;
        Directory.CreateDirectory(directory);
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(new LinuxAppearancePreferences(theme)));
        SetFilePermissions(temp);
        File.Move(temp, _path, overwrite: true);
        SetFilePermissions(_path);
    }

    public static string Normalize(string? theme) => theme is "light" or "dark" ? theme : "system";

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
