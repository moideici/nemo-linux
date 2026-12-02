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
    private readonly HomeworkStore _store;
    private readonly McpClient _mcp;
    private readonly HomeworkService _homework;
    private readonly JacobPrefs _prefs = JacobPrefs.Default with { Rights = JacobRights.None with { Courses = true }, AutoReview = false };
    private readonly NativeJacobAssistant _assistant;

    public JacobEngine Engine { get; }
    public event Action<string>? StatusChanged;

    public LinuxJacobRuntime(AppConfig config)
    {
        _config = config;
        var dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        var root = string.IsNullOrWhiteSpace(dataHome)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share")
            : dataHome;
        var directory = Path.Combine(root, "nemo-linux");
        Directory.CreateDirectory(directory);
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        _store = new HomeworkStore(Path.Combine(directory, "jacob-devoirs.json"));
        _mcp = new McpClient(_http, ChatGptConnector.McpUrl(config), PhibyPrompt.IsReadOnlyNemoTool);
        _homework = new HomeworkService(new McpHomeworkSource(_mcp), _store);
        _assistant = new NativeJacobAssistant(BuildAttempts, () => _prefs.Rights, new LinuxPhibyEnvironment(), () => "", () => _mcp);
        Engine = new JacobEngine(_homework, _store, () => _assistant, () => _prefs, _ => { }, new LinuxJacobHost(),
            () => DateTimeOffset.Now, (_, _, _, _) => Task.FromResult<string?>(null));
    }

    public async Task RefreshAsync(bool force)
    {
        try
        {
            await _mcp.ConnectAsync(CancellationToken.None);
            await Engine.RefreshAsync(force);
            StatusChanged?.Invoke(Engine.View().Error ?? $"Devoirs lus à {Engine.View().ReadAt?.ToLocalTime():HH:mm}.");
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke("Lecture des devoirs impossible : " + ex.Message);
        }
    }

    private IReadOnlyList<BuildAttempt> BuildAttempts()
    {
        var account = _phiby.Load();
        if (account is null || string.IsNullOrWhiteSpace(account.ApiKey)) return [];
        ILlmClient client = account.Settings.Provider switch
        {
            AiProviders.ClaudeApi => new AnthropicClient(_http, () => account.ApiKey),
            _ => new GeminiClient(_http, () => account.ApiKey)
        };
        return [new BuildAttempt(account.Settings.Provider, account.Settings.Provider == AiProviders.ClaudeApi ? "Claude" : "Gemini", client, new ModelEffort(account.Settings.Model, "auto"))];
    }

    public void Dispose() => _http.Dispose();

    private sealed class LinuxJacobHost : IJacobHost
    {
        public bool IsLocked => false;
        public bool WindowFocused => true;
        public void NotifyReview(ReviewNotice.Message message, string taskId) { }
        public void FocusReview(string taskId) { }
    }

    private sealed class LinuxPhibyEnvironment : IPhibyEnvironment
    {
        public Task<ImagePart?> CaptureScreenAsync(CancellationToken ct) => Task.FromResult<ImagePart?>(null);
        public string? ActiveWindowTitle() => null;
        public string? ClipboardText() => null;
        public OpenDocument? OpenDocument() => null;
    }
}
