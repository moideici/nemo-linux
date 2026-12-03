using System.Diagnostics;
using System.Text.Json;

namespace NemoLinux;

internal sealed record LinuxFocusSettings(bool Enabled, IReadOnlyList<string> Keywords);

internal sealed class LinuxFocusSettingsStore
{
    private readonly string _path;

    public LinuxFocusSettingsStore() : this(GetConfigHome()) { }
    internal LinuxFocusSettingsStore(string configHome) => _path = Path.Combine(configHome, "nemo-linux", "focus.json");

    public LinuxFocusSettings Load()
    {
        try
        {
            if (!File.Exists(_path)) return new LinuxFocusSettings(false, []);
            var value = JsonSerializer.Deserialize<LinuxFocusSettings>(File.ReadAllText(_path));
            return value is null ? new LinuxFocusSettings(false, []) : Normalize(value.Enabled, value.Keywords);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new LinuxFocusSettings(false, []);
        }
    }

    public void Save(bool enabled, string? keywords)
    {
        var terms = (keywords ?? "").Split([',', ';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (terms.Any(term => term.Length > 60 || term.Any(char.IsControl)))
            throw new ArgumentException("Chaque nom ou mot-clé doit faire au plus 60 caractères.", nameof(keywords));
        if (enabled && terms.All(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Ajoute au moins un nom d'application ou de fenêtre pour activer le rappel.", nameof(keywords));
        var normalized = Normalize(enabled, terms);

        var directory = Path.GetDirectoryName(_path)!;
        Directory.CreateDirectory(directory);
        SetMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(normalized));
        SetMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.Move(temp, _path, overwrite: true);
        SetMode(_path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    internal static LinuxFocusSettings Normalize(bool enabled, IEnumerable<string>? terms)
    {
        var normalized = (terms ?? []).Select(term => term.Trim()).Where(term => term.Length is > 0 and <= 60 && !term.Any(char.IsControl))
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(12).ToArray();
        return new LinuxFocusSettings(enabled && normalized.Length > 0, normalized);
    }

    private static void SetMode(string path, UnixFileMode mode)
    {
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(path, mode);
    }

    private static string GetConfigHome()
    {
        var root = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        return string.IsNullOrWhiteSpace(root) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config") : root;
    }
}

internal sealed class LinuxSoftBlockMonitor(LinuxNotificationService notifications)
{
    private readonly Dictionary<string, DateTimeOffset> _lastNudges = new(StringComparer.Ordinal);
    private int _checking;

    public event Action? ReturnToNemoRequested;

    public async Task CheckAsync(LinuxFocusSettings settings, LinuxActiveSession? session, DateTimeOffset now, CancellationToken ct)
    {
        if (session is null ||
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("HYPRLAND_INSTANCE_SIGNATURE")) ||
            Interlocked.Exchange(ref _checking, 1) != 0) return;
        try
        {
            var active = await ReadActiveWindowAsync(ct).ConfigureAwait(false);
            DateTimeOffset? previousNudge = _lastNudges.TryGetValue(session.ExerciseId, out var previous) ? previous : null;
            if (active is null || !LinuxSoftBlockPolicy.Matches(active.Value.Class, active.Value.Title, settings.Keywords) ||
                !LinuxSoftBlockPolicy.ShouldNudge(settings, session, now, previousNudge)) return;
            _lastNudges[session.ExerciseId] = now;
            if (!notifications.NotifyWithAction("Petit rappel Nemo", "Tu as prévu une séance. Tu peux reprendre Nemo ou continuer ta navigation.", "Revenir à Nemo",
                    () => ReturnToNemoRequested?.Invoke()))
                notifications.Notify("Petit rappel Nemo", "Tu as prévu une séance. Tu peux reprendre Nemo ou continuer ta navigation.");
        }
        finally { Volatile.Write(ref _checking, 0); }
    }

    private static async Task<(string Class, string Title)?> ReadActiveWindowAsync(CancellationToken ct)
    {
        try
        {
            var start = new ProcessStartInfo("hyprctl") { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
            start.ArgumentList.Add("activewindow");
            start.ArgumentList.Add("-j");
            using var process = Process.Start(start);
            if (process is null) return null;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
            var json = await process.StandardOutput.ReadToEndAsync(timeout.Token).ConfigureAwait(false);
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            if (process.ExitCode != 0 || json.Length > 64 * 1024) return null;
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var title = root.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() ?? "" : "";
            var appClass = root.TryGetProperty("class", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() ?? "" : "";
            return (appClass, title);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or JsonException or OperationCanceledException)
        {
            return null;
        }
    }
}

internal static class LinuxSoftBlockPolicy
{
    public static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(10);

    public static bool IsSessionActive(LinuxActiveSession session, DateTimeOffset now) =>
        now >= session.StartedAt && now < session.StartedAt.AddMinutes(session.Minutes);

    public static bool ShouldNudge(LinuxFocusSettings settings, LinuxActiveSession session, DateTimeOffset now, DateTimeOffset? lastNudge) =>
        settings.Enabled && settings.Keywords.Count > 0 && IsSessionActive(session, now) &&
        (lastNudge is null || now - lastNudge.Value >= Cooldown);

    public static bool Matches(string? appClass, string? title, IEnumerable<string> keywords)
    {
        var haystack = (appClass ?? "") + "\n" + (title ?? "");
        return keywords.Any(keyword => !string.IsNullOrWhiteSpace(keyword) && haystack.Contains(keyword.Trim(), StringComparison.OrdinalIgnoreCase));
    }
}
