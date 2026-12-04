using Avalonia.Controls;
using NemoPc.Core.Ai;
using NemoPc.Core.Assistants;
using NemoPc.Core.Homework;
using NemoPc.Core.Homework.Bridge;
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
    private readonly LinuxJacobFileEditApprover _editApprover;
    private readonly IReadOnlyDictionary<string, IJacobAssistant> _siteAssistants;
    private readonly LinuxPhibyEnvironment _environment = new();
    private readonly SiteExchange _siteExchange = new();
    private readonly LinuxJacobSiteWindow _siteWindow;
    private readonly PcBridgeExecutor _bridgeExecutor;
    private PcBridgeClient? _bridge;
    private string? _bridgeHalt;

    public JacobEngine Engine { get; }
    public event Action<string>? StatusChanged;
    public event Action<string>? ReviewFocusRequested;

    public LinuxJacobRuntime(AppConfig config, Func<Window?> owner)
    {
        _config = config;
        var savedPreferences = _preferences.Load();
        _prefs = JacobPrefs.Default with
        {
            Rights = JacobRights.None with { Courses = true },
            AutoReview = savedPreferences.AutoReview,
            Assistant = savedPreferences.Assistant switch { "claude-site" => JacobSites.Claude, "chatgpt-site" => JacobSites.ChatGpt, _ => "auto" }
        };
        var dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        var root = string.IsNullOrWhiteSpace(dataHome)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share")
            : dataHome;
        var directory = Path.Combine(root, "nemo-linux");
        Directory.CreateDirectory(directory);
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var backups = Path.Combine(directory, "jacob-backups");
        Directory.CreateDirectory(backups);
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(backups, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        _editApprover = new LinuxJacobFileEditApprover(owner);
        _store = new HomeworkStore(Path.Combine(directory, "jacob-devoirs.json"));
        _mcp = new McpClient(_http, ChatGptConnector.McpUrl(config), PhibyPrompt.IsReadOnlyNemoTool);
        // Cet outil d’écriture est appelé uniquement par le bouton « Bloqué » du moteur, jamais exposé au modèle.
        _notionMcp = new McpClient(_http, ChatGptConnector.McpUrl(config), name => name == "devoirs_pistes_revision");
        _homework = new HomeworkService(new McpHomeworkSource(_mcp), _store);
        _assistant = new NativeJacobAssistant(BuildAttempts, () => _prefs.Rights, _environment, () => _courseFolder, () => _mcp,
            approver: _editApprover, backupFolder: () => backups);
        _siteWindow = new LinuxJacobSiteWindow(SelectedSite);
        _siteWindow.OnNeedsStudent += OnSiteNeedsStudent;
        _siteWindow.OnNavigationBlocked += host => StatusChanged?.Invoke("Nemo a bloqué une navigation vers " + host + ", hors des domaines du fournisseur autorisés.");
        _siteAssistants = JacobSites.All.ToDictionary(s => s.Id, s => (IJacobAssistant)new SiteJacobAssistant(s.Id, BridgeStatus, _siteWindow, _siteExchange,
            () => _prefs.Rights, () => Directory.Exists(_courseFolder), question => Engine!.ItemOfPlanQuestion(question)));
        Engine = new JacobEngine(_homework, _store, SelectedAssistant, () => _prefs, update => _prefs = update(_prefs).Normalized(), new LinuxJacobHost(this),
            () => DateTimeOffset.Now, AddNotionAsync);
        _bridgeExecutor = new PcBridgeExecutor(() => _prefs.Rights, () => false,
            permissions => LinuxPhibyToolSource.Create(_environment, permissions, () => _courseFolder, _editApprover, () => backups), _siteExchange,
            rights => new { jacob = Engine.BridgeState(rights), demandes = _siteExchange.Describe() }, LinuxBridgeImage.Shrink,
            (who, what) => Engine.BridgeActivity(who, what));
        UpdateBridge();
    }

    public string? ReviewFileName => _environment.Document?.Name;
    public bool ScreenReviewAllowed => _environment.ScreenAllowed;
    public bool ClipboardAllowed => _environment.ClipboardAllowed;
    public bool FolderAllowed => _prefs.Rights.Folder;
    public bool EditAllowed => _prefs.Rights.Edit;
    public string? CourseFolder => Directory.Exists(_courseFolder) ? _courseFolder : null;
    public bool AutoReview => _prefs.AutoReview;
    public int FocusMinutes => _prefs.FocusMinutes;
    public string AssistantChoice => _prefs.Assistant switch { JacobSites.Claude => JacobSites.Claude, JacobSites.ChatGpt => JacobSites.ChatGpt, _ => "native" };

    public void SetAssistant(string choice)
    {
        var normalized = choice is JacobSites.Claude or JacobSites.ChatGpt ? choice : "native";
        var prior = _prefs;
        _prefs = _prefs with { Assistant = normalized == "native" ? "auto" : normalized };
        try { SavePreferences(); }
        catch { _prefs = prior; throw; }
        _bridgeHalt = null;
        UpdateBridge();
        StatusChanged?.Invoke(normalized == "native" ? "Jacob utilise le fournisseur actif de Phiby." : "Jacob utilise le site sélectionné. Le pont Nemo se connecte en arrière-plan.");
    }

    public async Task OpenSiteAsync(CancellationToken ct = default)
    {
        try { await _siteWindow.OpenForStudentAsync(ct); }
        catch (Exception ex) { LinuxDiagnosticLog.RecordFault("browser", ex); StatusChanged?.Invoke("Impossible d’ouvrir le site de Jacob : " + ex.Message); }
    }

    public async Task ForgetSiteAccountAsync(CancellationToken ct = default)
    {
        Engine.CancelAll();
        try
        {
            await _siteWindow.ForgetAccountAsync(ct);
            StatusChanged?.Invoke("Les sessions Claude/ChatGPT enregistrées par Nemo ont été supprimées.");
        }
        catch (Exception ex) { LinuxDiagnosticLog.RecordFault("browser", ex); StatusChanged?.Invoke("Impossible d’effacer les sessions du site : " + ex.Message); }
    }

    public void SetAutoReview(bool enabled)
    {
        var prior = _prefs;
        _prefs = _prefs with { AutoReview = enabled };
        try { SavePreferences(); }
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
        if (_courseFolder.Length == 0) _prefs = _prefs with { Rights = _prefs.Rights with { Folder = false, Edit = false } };
    }

    public void SetFolderAllowed(bool allowed)
    {
        _prefs = _prefs with { Rights = _prefs.Rights with { Folder = allowed && CourseFolder is not null } };
        if (!_prefs.Rights.Folder) _prefs = _prefs with { Rights = _prefs.Rights with { Edit = false } };
    }

    public void SetEditAllowed(bool allowed)
    {
        _prefs = _prefs with { Rights = _prefs.Rights with { Edit = allowed && FolderAllowed && CourseFolder is not null } };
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
            LinuxDiagnosticLog.RecordFault("sync", ex);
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
            LinuxDiagnosticLog.RecordFault("sync", ex);
            return "impossible de joindre Nemo : " + ex.Message;
        }
    }

    private IReadOnlyList<BuildAttempt> BuildAttempts()
    {
        return CreateAssistantAttempts(_phiby, _http);
    }

    private IJacobAssistant SelectedAssistant() => _siteAssistants.TryGetValue(_prefs.Assistant, out var site) ? site : _assistant;

    private AssistantSite SelectedSite() => _prefs.Assistant == JacobSites.ChatGpt ? AssistantSite.ChatGpt : AssistantSite.Claude;

    private (bool Ready, string? Problem) BridgeStatus()
    {
        if (_bridgeHalt is { Length: > 0 } halt) return (false, halt);
        return _bridge?.State == BridgeState.Connected
            ? (true, null)
            : (false, _bridge?.Problem ?? "Connexion au pont Nemo en cours. Vérifie que le compte Nemo est relié et que le serveur accepte le pont.");
    }

    private void SavePreferences() => _preferences.Save(new LinuxJacobPreferences(_prefs.AutoReview, AssistantChoice));

    private void UpdateBridge()
    {
        var siteSelected = _prefs.Assistant is JacobSites.Claude or JacobSites.ChatGpt;
        if (!siteSelected)
        {
            _bridge?.Dispose();
            _bridge = null;
            _siteWindow.Close();
            return;
        }
        if (_bridge is not null || _bridgeHalt is not null) return;
        var uri = PcBridgeProtocol.BridgeUri(_config.ServerUrl);
        var client = new PcBridgeClient(ct => PcBridgeClient.ConnectAsync(uri, _config.Token, ct),
            (call, ct) => _bridgeExecutor.ExecuteAsync(call, ct), () => PcBridgeProtocol.Hello(_prefs.Rights, locked: false));
        client.Changed += () => Avalonia.Threading.Dispatcher.UIThread.Post(() => OnBridgeChanged(client));
        _bridge = client;
        client.Start();
    }

    private void OnBridgeChanged(PcBridgeClient client)
    {
        if (!ReferenceEquals(client, _bridge)) return;
        if (client.State is BridgeState.Refused or BridgeState.Replaced)
        {
            _bridgeHalt = client.Problem ?? "Le serveur a fermé le pont Nemo.";
            _bridge = null;
            client.Dispose();
        }
        StatusChanged?.Invoke(BridgeStatus().Ready ? "Pont Nemo connecté pour Jacob." : BridgeStatus().Problem ?? "Pont Nemo indisponible.");
    }

    private void OnSiteNeedsStudent(SiteNeed why, string site)
    {
        var message = why switch
        {
            SiteNeed.Permission => site + " demande une autorisation. Vérifie sa demande dans la fenêtre ouverte; Nemo ne valide rien à ta place.",
            SiteNeed.SignIn => "Connecte-toi à " + site + " dans la fenêtre Jacob, puis relance ta demande si nécessaire.",
            _ => "Jacob n’arrive pas à lire la réponse de " + site + ". Vérifie sa fenêtre."
        };
        Engine.SiteNeedsStudent(message);
        StatusChanged?.Invoke(message);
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
        _bridge?.Dispose();
        _siteWindow.Dispose();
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
