using System.Text.Json;

namespace NemoLinux;

internal sealed class LinuxScheduleStateStore
{
    private static readonly TimeSpan Retention = TimeSpan.FromDays(7);
    private static readonly TimeSpan BackgroundErrorCooldown = TimeSpan.FromMinutes(15);
    private readonly string _path;
    private readonly object _gate = new();
    private State _state;

    public LinuxScheduleStateStore() : this(GetStateHome()) { }

    internal LinuxScheduleStateStore(string stateHome)
    {
        _path = Path.Combine(stateHome, "nemo-linux", "schedule.json");
        _state = Load(_path);
    }

    public IReadOnlySet<string> Handled { get { lock (_gate) return _state.Handled.Keys.ToHashSet(StringComparer.Ordinal); } }
    public IReadOnlySet<string> Warned { get { lock (_gate) return _state.Warned.Keys.ToHashSet(StringComparer.Ordinal); } }
    public IReadOnlySet<string> AutomaticAttempted { get { lock (_gate) return _state.AutomaticAttempted.Keys.ToHashSet(StringComparer.Ordinal); } }
    public bool AutoStartPlannedSessions { get { lock (_gate) return _state.AutoStartPlannedSessions; } }
    public bool BackgroundReminders { get { lock (_gate) return _state.BackgroundReminders; } }
    public string? LastReviewNotifiedDay { get { lock (_gate) return _state.LastReviewNotifiedDay; } }

    public void MarkHandled(string id, DateTimeOffset now) => Mutate(state => state.Handled[id] = now, now);
    public void MarkWarned(string id, DateTimeOffset now) => Mutate(state => state.Warned[id] = now, now);
    public void MarkAutomaticAttempted(string id, DateTimeOffset now) => Mutate(state => state.AutomaticAttempted[id] = now, now);
    public void SetAutoStartPlannedSessions(bool enabled, DateTimeOffset now) => Mutate(state => state.AutoStartPlannedSessions = enabled, now);
    public void SetBackgroundReminders(bool enabled, DateTimeOffset now) => Mutate(state => state.BackgroundReminders = enabled, now);
    public void MarkReviewNotified(string localDay, DateTimeOffset now) => Mutate(state => state.LastReviewNotifiedDay = localDay, now);

    public bool TryMarkBackgroundErrorNotified(DateTimeOffset now)
    {
        lock (_gate)
        {
            if (_state.LastBackgroundErrorNotifiedAt is { } last && now - last < BackgroundErrorCooldown) return false;
            _state.LastBackgroundErrorNotifiedAt = now;
            Prune(_state, now);
            Save();
            return true;
        }
    }

    private void Mutate(Action<State> change, DateTimeOffset now)
    {
        lock (_gate)
        {
            change(_state);
            Prune(_state, now);
            Save();
        }
    }

    private void Save()
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(_path))!;
        Directory.CreateDirectory(directory);
        SetMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(_state));
        SetMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.Move(temp, _path, overwrite: true);
        SetMode(_path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    private static State Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return new State();
            return JsonSerializer.Deserialize<State>(File.ReadAllText(path)) ?? new State();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new State();
        }
    }

    private static void Prune(State state, DateTimeOffset now)
    {
        foreach (var values in new[] { state.Handled, state.Warned, state.AutomaticAttempted })
            foreach (var id in values.Where(item => now - item.Value > Retention).Select(item => item.Key).ToArray())
                values.Remove(id);
    }

    private static void SetMode(string path, UnixFileMode mode)
    {
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(path, mode);
    }

    private static string GetStateHome()
    {
        var root = Environment.GetEnvironmentVariable("XDG_STATE_HOME");
        return string.IsNullOrWhiteSpace(root)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "state")
            : root;
    }

    private sealed class State
    {
        public Dictionary<string, DateTimeOffset> Handled { get; set; } = new(StringComparer.Ordinal);
        public Dictionary<string, DateTimeOffset> Warned { get; set; } = new(StringComparer.Ordinal);
        public Dictionary<string, DateTimeOffset> AutomaticAttempted { get; set; } = new(StringComparer.Ordinal);
        public bool AutoStartPlannedSessions { get; set; }
        public bool BackgroundReminders { get; set; }
        public string? LastReviewNotifiedDay { get; set; }
        public DateTimeOffset? LastBackgroundErrorNotifiedAt { get; set; }
    }
}
