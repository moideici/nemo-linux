using System.Reflection;
using System.Text.Json;
using NemoPc.Core.Startup;

namespace NemoLinux;

/// <summary>Retient la dernière note de version vue dans un petit fichier privé du dossier de configuration Linux.</summary>
internal sealed class LinuxReleaseNotesStore
{
    private sealed record State(string? LastSeenId);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly string _path;

    public LinuxReleaseNotesStore(string? configHome = null)
    {
        var root = string.IsNullOrWhiteSpace(configHome)
            ? Environment.GetEnvironmentVariable("XDG_CONFIG_HOME")
            : configHome;
        if (string.IsNullOrWhiteSpace(root))
            root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        _path = Path.Combine(root, "nemo-linux", "release-notes.json");
    }

    public string FilePath => _path;

    public string? LoadLastSeenId()
    {
        try
        {
            if (!File.Exists(_path)) return null;
            return JsonSerializer.Deserialize<State>(File.ReadAllText(_path), Json)?.LastSeenId;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public void SaveLastSeenId(string id)
    {
        try
        {
            var directory = System.IO.Path.GetDirectoryName(_path)!;
            Directory.CreateDirectory(directory);
            if (OperatingSystem.IsLinux())
                File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var temp = _path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(new State(id), Json));
            if (OperatingSystem.IsLinux())
                File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.Move(temp, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Les notes restent consultables même si la préférence ne peut pas être enregistrée.
        }
    }

    public static IReadOnlyList<ReleaseNote> LoadEmbedded()
    {
        using var stream = typeof(LinuxReleaseNotesStore).Assembly.GetManifestResourceStream("NemoLinux.Assets.ReleaseNotes.json");
        if (stream is null) return [];
        using var reader = new StreamReader(stream);
        return ReleaseNotes.Parse(reader.ReadToEnd());
    }

    public static string AppVersion
    {
        get
        {
            var assembly = typeof(LinuxReleaseNotesStore).Assembly;
            var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(informational))
                return informational.Split('+')[0];
            var version = assembly.GetName().Version;
            return version is null ? "inconnue" : version.ToString(3);
        }
    }
}
