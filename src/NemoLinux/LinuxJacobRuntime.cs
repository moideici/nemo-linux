using NemoPc.Core.Ai;
using NemoPc.Core.Assistants;
using NemoPc.Core.Homework;
using NemoPc.Core.Storage;

namespace NemoLinux;

internal sealed class LinuxJacobRuntime : IDisposable
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(60) };
    private readonly AppConfig _config;
    private readonly LinuxPhibySettingsStore _phiby = new();
    private readonly LinuxJacobPreferencesStore _preferences = new();
    private readonly LinuxNotificationService _notifications = new();
    private string _courseFolder = "";
    private readonly HomeworkStore _store;
    private readonly McpClient _mcp;
    private readonly McpClient _notionMcp;
    private readonly HomeworkService _homework;
    private JacobPrefs _prefs;
    private readonly NativeJacobAssistant _assistant;
    private readonly LinuxPhibyEnvironment _environment = new();

    public JacobEngine Engine { get; }
    public event Action<string>? StatusChanged;
    public event Action<string>? ReviewFocusRequested;

    public LinuxJacobRuntime(AppConfig config)
    {
        _config = config;
        _prefs = JacobPrefs.Default with { Rights = JacobRights.None with { Courses = true }, AutoReview = _preferences.Load().AutoReview };
        var dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        var root = string.IsNullOrWhiteSpace(dataHome)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share")
            : dataHome;
        var directory = Path.Combine(root, "nemo-linux");
        Directory.CreateDirectory(directory);
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        _store = new HomeworkStore(Path.Combine(directory, "jacob-devoirs.json"));
        _mcp = new McpClient(_http, ChatGptConnector.McpUrl(config), PhibyPrompt.IsReadOnlyNemoTool);
        // Cet outil d’écriture est appelé uniquement par le bouton « Bloqué » du moteur, jamais exposé au modèle.
        _notionMcp = new McpClient(_http, ChatGptConnector.McpUrl(config), name => name == "devoirs_pistes_revision");
        _homework = new HomeworkService(new McpHomeworkSource(_mcp), _store);
        _assistant = new NativeJacobAssistant(BuildAttempts, () => _prefs.Rights, _environment, () => _courseFolder, () => _mcp);
        Engine = new JacobEngine(_homework, _store, () => _assistant, () => _prefs, update => _prefs = update(_prefs).Normalized(), new LinuxJacobHost(this),
            () => DateTimeOffset.Now, AddNotionAsync);
    }

    public string? ReviewFileName => _environment.Document?.Name;
    public bool ScreenReviewAllowed => _environment.ScreenAllowed;
    public bool ClipboardAllowed => _environment.ClipboardAllowed;
    public bool FolderAllowed => _prefs.Rights.Folder;
    public string? CourseFolder => Directory.Exists(_courseFolder) ? _courseFolder : null;
    public bool AutoReview => _prefs.AutoReview;

    public void SetAutoReview(bool enabled)
    {
        var prior = _prefs;
        _prefs = _prefs with { AutoReview = enabled };
        try { _preferences.Save(new LinuxJacobPreferences(enabled)); }
        catch
        {
            _prefs = prior;
            throw;
        }
    }

    public void SetReviewFile(string? path)
    {
        _environment.SetDocument(path);
    }

    public void SetScreenAllowed(bool allowed)
    {
        _environment.ScreenAllowed = allowed;
        _prefs = _prefs with { Rights = _prefs.Rights with { Screen = allowed } };
    }

    public void SetClipboardAllowed(bool allowed)
    {
        _environment.ClipboardAllowed = allowed;
        _prefs = _prefs with { Rights = _prefs.Rights with { Clipboard = allowed } };
    }

    public void SetCourseFolder(string? path)
    {
        _courseFolder = path is not null && Directory.Exists(path) ? Path.GetFullPath(path) : "";
        if (_courseFolder.Length == 0) _prefs = _prefs with { Rights = _prefs.Rights with { Folder = false } };
    }

    public void SetFolderAllowed(bool allowed)
    {
        _prefs = _prefs with { Rights = _prefs.Rights with { Folder = allowed && CourseFolder is not null } };
    }

    public async Task StartReviewAsync(string id)
    {
        _prefs = _prefs with { Rights = _prefs.Rights with { OpenFile = _environment.Document is not null } };
        try { await Engine.HandleAsync(new JacobCommand.Review(id)); }
        finally { _prefs = _prefs with { Rights = _prefs.Rights with { OpenFile = false } }; }
    }

    public async Task RefreshAsync(bool force)
    {
        try
        {
            await _mcp.ConnectAsync(CancellationToken.None);
            await _notionMcp.ConnectAsync(CancellationToken.None);
            await Engine.RefreshAsync(force);
            StatusChanged?.Invoke(Engine.View().Error ?? $"Devoirs lus à {Engine.View().ReadAt?.ToLocalTime():HH:mm}.");
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke("Lecture des devoirs impossible : " + ex.Message);
        }
    }

    private async Task<string?> AddNotionAsync(string subject, string notion, string? note, CancellationToken ct)
    {
        try
        {
            static string Cut(string value, int max) => value.Length <= max ? value : value[..max];
            var fields = new Dictionary<string, string> { ["subject"] = Cut(subject, 60), ["notion"] = Cut(notion, 60) };
            if (!string.IsNullOrWhiteSpace(note)) fields["note"] = Cut(note, 200);
            var outcome = await _notionMcp.CallAsync("devoirs_pistes_revision", System.Text.Json.JsonSerializer.Serialize(fields), ct);
            return outcome.IsError ? "le serveur Nemo a refusé l’ajout : " + outcome.Text : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return "impossible de joindre Nemo : " + ex.Message;
        }
    }

    private IReadOnlyList<BuildAttempt> BuildAttempts()
    {
        return CreateAssistantAttempts(_phiby, _http);
    }

    internal static IReadOnlyList<BuildAttempt> CreateAssistantAttempts(LinuxPhibySettingsStore settings, HttpClient http)
    {
        var account = settings.Load();
        if (account is null) return [];
        try
        {
            var client = settings.CreateClient(http, account);
            var name = account.Settings.Provider switch
            {
                AiProviders.ClaudeApi => "Claude",
                AiProviders.OpenAi => "OpenAI",
                _ => "Gemini"
            };
            return [new BuildAttempt(account.Settings.Provider, name, client, new ModelEffort(account.Settings.Model, "auto"))];
        }
        catch { return []; }
    }

    public void Dispose()
    {
        Engine.CancelAll();
        _http.Dispose();
        _phiby.Dispose();
    }

    private sealed class LinuxJacobHost : IJacobHost
    {
        private readonly LinuxJacobRuntime _runtime;
        public LinuxJacobHost(LinuxJacobRuntime runtime) => _runtime = runtime;
        public bool IsLocked => false;
        public bool WindowFocused => true;
        public void NotifyReview(ReviewNotice.Message message, string taskId)
        {
            if (!_runtime._notifications.NotifyWithAction(message.Title, message.Text, "Ouvrir", () => FocusReview(taskId)))
                _runtime._notifications.Notify(message.Title, message.Text);
            _runtime.StatusChanged?.Invoke(message.Title + " — " + message.Text);
        }
        public void FocusReview(string taskId) => _runtime.ReviewFocusRequested?.Invoke(taskId);
    }

}
