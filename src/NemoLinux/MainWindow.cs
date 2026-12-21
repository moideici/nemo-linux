using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using NemoPc.Core.Api;
using NemoPc.Core.Models;
using NemoPc.Core.Scheduling;
using NemoPc.Core.Startup;
using NemoPc.Core.Storage;

namespace NemoLinux;

internal sealed class MainWindow : Window
{
    private readonly LinuxSettingsStore _settings = new();
    private readonly LinuxAppearanceStore _appearance = new();
    private readonly LinuxScheduleStateStore _scheduleState = new();
    private readonly LinuxSessionStore _sessions = new();
    private readonly LinuxAutostartManager _autostart = new();
    private readonly LinuxScheduledServiceManager _scheduledService = new();
    private readonly LinuxNotificationService _notifications = new();
    private readonly LinuxFocusSettingsStore _focusSettings = new();
    private readonly LinuxReleaseNotesStore _releaseNotes = new();
    private readonly LinuxSoftBlockMonitor _softBlock = new(new LinuxNotificationService());
    private readonly StackPanel _settingsContent = new() { Spacing = 12 };
    private readonly StackPanel _ecoleDirecteHost = new() { Spacing = 10 };
    private readonly StackPanel _jacobHost = new() { Spacing = 10 };
    private readonly TabControl _tabs = LinuxAccessibility.Name(new TabControl(), "Sections principales de Nemo");
    private readonly LinuxPhibyPanel _phibyPanel = new();
    private readonly List<Button> _reviewListButtons = [];
    private readonly Border _planHost = new();
    private readonly Border _dashboardHost = new();
    private readonly StackPanel _sessionHost = new() { Spacing = 8 };
    private readonly TextBlock _status = LinuxAccessibility.Name(
        new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap }, "État Nemo");
    private readonly TextBlock _scheduleNotice = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBlock _connectionTitle = new() { Text = "Connexion", FontSize = 20, FontWeight = Avalonia.Media.FontWeight.SemiBold };
    private readonly TextBlock _connectionHint = new() { Text = "Relie Nemo depuis ton compte ou saisis un jeton. Il est conservé dans le trousseau Linux, jamais dans le fichier de réglages.", TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBlock _linkHint = new() { Text = "Sur le site Nemo : Réglages et outils → Relier un appareil. Saisis ici le code affiché (ou colle son lien). Le code est à usage unique et expire après 5 minutes.", TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBlock _manualLinkHint = new() { Text = "Ou relie ce PC manuellement :", FontWeight = Avalonia.Media.FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 0) };
    private readonly TextBox _linkCode = LinuxAccessibility.Name(new TextBox { PlaceholderText = "ABCD-EFGH ou lien /lier/…" }, "Code de liaison Nemo");
    private readonly DispatcherTimer _schedulerTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private AppConfig? _config;
    private Plan? _plan;
    private LinuxEcoleDirecteRuntime? _ecoleDirecteRuntime;
    private LinuxEcoleDirectePanel? _ecoleDirectePanel;
    private LinuxJacobPanel? _jacobPanel;
    private PlanSession? _offeredSession;
    private DateTimeOffset _planObtainedAt;
    private bool _startingPlannedSession;
    private bool _sessionNotesEdited;
    private bool _shutdownRequested;
    private readonly CheckBox _autostartToggle = new() { Content = "Démarrer Nemo à l'ouverture de session" };
    private readonly ComboBox _appearanceChoice = LinuxAccessibility.Name(new ComboBox { Width = 190 }, "Apparence de Nemo");
    private TextBox _server = LinuxAccessibility.Name(new TextBox { Text = AppConfig.DefaultServerUrl, PlaceholderText = AppConfig.DefaultServerUrl }, "Adresse HTTPS du serveur Nemo");
    private TextBox _token = LinuxAccessibility.Name(new TextBox { PlaceholderText = "Jeton Nemo (nm_…)", PasswordChar = '●' }, "Jeton d’accès Nemo");
    private readonly Button _linkAccount = new() { Content = "Relier ce PC avec un code" };
    private readonly Button _connect = new() { Content = "Se connecter avec un jeton" };
    private Button _sync = new() { Content = "Actualiser le planning", IsEnabled = false };
    private Button _review = new() { Content = "Démarrer la révision du jour", IsEnabled = false };
    private Button _startSession = new() { Content = "Démarrer une séance de 25 min", IsEnabled = false };
    private readonly ComboBox _sessionDuration = LinuxAccessibility.Name(new ComboBox { Width = 120, SelectedIndex = 1 }, "Durée de séance");
    private readonly TextBox _sessionTopic = LinuxAccessibility.Name(new TextBox { MaxLength = 80, PlaceholderText = "Ex. : fractions, accords du participe passé" }, "Matière ou thème de la séance");
    private readonly TextBox _sessionNotes = LinuxAccessibility.Name(new TextBox { MaxLength = 400, AcceptsReturn = true, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MinHeight = 60, PlaceholderText = "Notions du cours vues aujourd'hui (facultatif)" }, "Notes de cours facultatives");
    private readonly Button _prepareWithPhiby = new() { Content = "Préparer cette séance avec Phiby" };
    private Button _resumeSession = new() { Content = "Reprendre la séance", IsVisible = false };
    private Button _checkSession = new() { Content = "Vérifier si la séance est terminée", IsVisible = false };
    private readonly Button _startPlannedSession = new() { Content = "Démarrer le créneau actuel", IsVisible = false };
    private readonly CheckBox _autoStartPlannedSessions = new() { Content = "Démarrer automatiquement les créneaux Nemo, même si Nemo est fermé (sans verrouiller Linux)" };
    private readonly CheckBox _backgroundReminders = new() { Content = "Recevoir les rappels de créneaux et de révision quand Nemo est fermé" };
    private readonly Button _disconnect;

    public MainWindow()
    {
        Title = "Nemo";
        Width = 1180;
        Height = 820;
        MinWidth = 920;
        MinHeight = 600;

        _tabs.ItemsPanel = new Avalonia.Controls.Templates.FuncTemplate<Panel?>(() =>
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 });

        _connectionHint.Classes.Add("caption");
        _linkHint.Classes.Add("caption");
        _manualLinkHint.Classes.Add("h3");
        _connectionTitle.Classes.Add("h2");
        _status.Text = "Prêt.";
        _status.Classes.Add("caption");

        // ---- Accueil : tableau de bord -------------------------------------------------
        _dashboardHost.Classes.Add("card");
        SetDashboardPlaceholder();

        // ---- Accueil : planning --------------------------------------------------------
        _sync.Classes.Add("ghost");
        _sync.Content = "↻ Actualiser";
        _sync.VerticalAlignment = VerticalAlignment.Center;
        _sync.Click += async (_, _) => await RefreshAsync();

        var planHeading = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var planTitles = new StackPanel { Spacing = 2 };
        planTitles.Children.Add(new TextBlock { Text = "CETTE SEMAINE", Classes = { "eyebrow" } });
        planTitles.Children.Add(new TextBlock { Text = "Ton planning", Classes = { "h2" } });
        planHeading.Children.Add(planTitles);
        Grid.SetColumn(_sync, 1);
        planHeading.Children.Add(_sync);

        _planHost.Child = new TextBlock
        {
            Text = "Le planning s'affichera après la connexion à ton compte Nemo.",
            Classes = { "caption" },
            TextWrapping = Avalonia.Media.TextWrapping.Wrap
        };
        _scheduleNotice.Classes.Add("caption");
        _startPlannedSession.Classes.Add("primary");
        _startPlannedSession.HorizontalAlignment = HorizontalAlignment.Stretch;
        var planCard = Card(new StackPanel
        {
            Spacing = 14,
            Children = { planHeading, _planHost, _startPlannedSession, _scheduleNotice }
        });

        // ---- Accueil : composeur de séance --------------------------------------------
        var sessionHeading = new StackPanel { Spacing = 2 };
        sessionHeading.Children.Add(new TextBlock { Text = "DÉMARRER", Classes = { "eyebrow" } });
        sessionHeading.Children.Add(new TextBlock { Text = "Ta séance", Classes = { "h2" } });

        var durationRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        durationRow.Children.Add(new TextBlock { Text = "Durée", Classes = { "caption" }, VerticalAlignment = VerticalAlignment.Center });
        foreach (var duration in LinuxStudySessionOptions.Durations) _sessionDuration.Items.Add(duration);
        _sessionDuration.SelectedIndex = 1;
        _sessionDuration.SelectionChanged += (_, _) => _startSession.Content = $"Démarrer une séance de {SelectedSessionMinutes()} min";
        durationRow.Children.Add(_sessionDuration);

        _sessionNotes.TextChanged += (_, _) => { if (_sessionNotes.IsFocused) _sessionNotesEdited = true; };
        _prepareWithPhiby.Content = "Préparer avec Phiby";
        _prepareWithPhiby.HorizontalAlignment = HorizontalAlignment.Stretch;
        _prepareWithPhiby.Click += async (_, _) => await _phibyPanel.AskForStudyAsync(SelectedSessionMinutes(), _sessionTopic.Text, _sessionNotes.Text);
        _startSession.Classes.Add("primary");
        _startSession.Classes.Add("large");
        _startSession.HorizontalAlignment = HorizontalAlignment.Stretch;
        _startSession.Click += async (_, _) => await StartSessionAsync();
        _review.HorizontalAlignment = HorizontalAlignment.Stretch;
        _review.Click += async (_, _) => await StartReviewAsync();
        _resumeSession.Click += (_, _) => ResumeSession();
        _checkSession.Click += async (_, _) => await CheckSessionAsync();
        _sessionHost.Children.Add(_resumeSession);
        _sessionHost.Children.Add(_checkSession);

        var sessionCard = Card(new StackPanel
        {
            Spacing = 12,
            Children =
            {
                sessionHeading,
                durationRow,
                new TextBlock { Text = "Matière ou thème (facultatif)", Classes = { "caption" } },
                _sessionTopic,
                new TextBlock { Text = "Ce que tu as vu en cours (facultatif)", Classes = { "caption" } },
                _sessionNotes,
                new TextBlock
                {
                    Text = "Le cahier de texte peut préremplir ces notes. Elles restent ici jusqu'à ce que tu demandes à Phiby de préparer la séance.",
                    Classes = { "caption" },
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap
                },
                _startSession,
                _prepareWithPhiby,
                _review,
                _sessionHost
            }
        });

        // ---- Accueil : rappels ---------------------------------------------------------
        _autoStartPlannedSessions.Content = new TextBlock
        {
            Text = "Démarrer automatiquement les créneaux Nemo, même si Nemo est fermé (sans verrouiller Linux)",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap
        };
        _autoStartPlannedSessions.IsChecked = _scheduleState.AutoStartPlannedSessions;
        _autoStartPlannedSessions.Click += async (_, _) => await UpdatePlannedAutoStartAsync();
        _backgroundReminders.Content = new TextBlock
        {
            Text = "Recevoir les rappels de créneaux et de révision quand Nemo est fermé",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap
        };
        _backgroundReminders.IsChecked = _scheduleState.BackgroundReminders;
        _backgroundReminders.Click += async (_, _) => await UpdateBackgroundRemindersAsync();
        _startPlannedSession.Click += async (_, _) => await StartPlannedSessionAsync();

        var reminderHeading = new StackPanel { Spacing = 2 };
        reminderHeading.Children.Add(new TextBlock { Text = "RAPPELS", Classes = { "eyebrow" } });
        reminderHeading.Children.Add(new TextBlock { Text = "Automatisation", Classes = { "h2" } });
        var reminderCard = Card(new StackPanel
        {
            Spacing = 10,
            Children = { reminderHeading, _autoStartPlannedSessions, _backgroundReminders }
        });

        var homeGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("3*,2*"),
            ColumnSpacing = 20
        };
        var homeLeft = new StackPanel { Spacing = 20, Children = { _dashboardHost, planCard } };
        var homeRight = new StackPanel
        {
            Spacing = 20,
            Children =
            {
                sessionCard,
                reminderCard,
                new Border { Classes = { "notice" }, Child = _status }
            }
        };
        Grid.SetColumn(homeRight, 1);
        homeGrid.Children.Add(homeLeft);
        homeGrid.Children.Add(homeRight);

        // ---- Réglages -------------------------------------------------------------------
        var settingsHeading = new StackPanel { Spacing = 3 };
        settingsHeading.Children.Add(new TextBlock { Text = "RÉGLAGES", Classes = { "eyebrow" } });
        settingsHeading.Children.Add(new TextBlock { Text = "Ton compte et ton apparence", Classes = { "h1" } });
        _settingsContent.Spacing = 14;
        _settingsContent.Children.Add(_connectionTitle);
        _settingsContent.Children.Add(_connectionHint);
        _settingsContent.Children.Add(_linkHint);
        _settingsContent.Children.Add(_linkCode);
        _linkAccount.Classes.Add("primary");
        _linkAccount.Click += async (_, _) => await LinkAccountAsync();
        _settingsContent.Children.Add(_linkAccount);
        _settingsContent.Children.Add(_manualLinkHint);
        _settingsContent.Children.Add(_server);
        _settingsContent.Children.Add(_token);
        _autostartToggle.IsVisible = OperatingSystem.IsLinux();
        _autostartToggle.IsChecked = _autostart.IsEnabled;
        _autostartToggle.Click += (_, _) => UpdateAutostart();
        _autostartToggle.Content = new TextBlock
        {
            Text = "Démarrer Nemo à l'ouverture de session",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap
        };
        _settingsContent.Children.Add(_autostartToggle);
        _settingsContent.Children.Add(new TextBlock { Text = "Apparence", Classes = { "h3" } });
        _appearanceChoice.Items.Add("Selon le système");
        _appearanceChoice.Items.Add("Clair");
        _appearanceChoice.Items.Add("Sombre");
        _appearanceChoice.SelectedIndex = _appearance.Load() switch { "light" => 1, "dark" => 2, _ => 0 };
        _appearanceChoice.SelectionChanged += (_, _) => UpdateAppearance();
        _settingsContent.Children.Add(_appearanceChoice);
        _connect.Classes.Add("primary");
        _connect.Click += async (_, _) => await ConnectAsync();
        _settingsContent.Children.Add(_connect);
        _disconnect = new Button { Content = "Déconnecter et supprimer le jeton", IsVisible = false };
        _disconnect.Click += (_, _) => Disconnect();
        _settingsContent.Children.Add(_disconnect);

        var settingsPage = new StackPanel
        {
            Spacing = 20,
            Children = { settingsHeading, Card(_settingsContent) }
        };

        SetSectionPlaceholder(_ecoleDirecteHost,
            "Connecte ton compte Nemo dans Réglages pour importer l'emploi du temps, les devoirs et les notes ÉcoleDirecte. Rien ne quitte ton PC sans ton accord.");
        SetSectionPlaceholder(_jacobHost,
            "Connecte ton compte Nemo dans Réglages pour retrouver tes devoirs et l'aide progressive de Jacob, avec ton fournisseur IA préféré.");

        var ecolePage = SectionPage("ÉCOLEDIRECTE", "Ton compte scolaire", _ecoleDirecteHost);
        var phibyPage = SectionPage("PHIBY", "Ton compagnon de révision", Card(_phibyPanel));
        var jacobPage = SectionPage("JACOB", "Ton aide aux devoirs", _jacobHost);

        _tabs.Items.Add(Tab("Accueil", homeGrid));
        _tabs.Items.Add(Tab("ÉcoleDirecte", ecolePage));
        _tabs.Items.Add(Tab("Phiby", phibyPage));
        _tabs.Items.Add(Tab("Jacob", jacobPage));
        _tabs.Items.Add(Tab("Réglages", settingsPage));
        AddDiagnosticsPanel();
        AddSoftBlockPanel();
        AddReleaseNotesPanel();
        AddShortcutPanel();
        Content = _tabs;
        _phibyPanel.BringPhibyIntoViewRequested += () => Dispatcher.UIThread.Post(() => _tabs.SelectedIndex = 2);

        try
        {
            _config = _settings.Load();
            if (_config is not null)
            {
                _server.Text = _config.ServerUrl;
                SetConnected(true);
            }
        }

        catch (Exception ex)
        {
            LinuxDiagnosticLog.RecordFault("account", ex);
            SetStatus("Réglages enregistrés, mais le trousseau est indisponible : " + ex.Message);
        }
        Opened += async (_, _) =>
        {
            _schedulerTimer.Start();
            ShowSavedSession();
            if (_scheduleState.AutoStartPlannedSessions || _scheduleState.BackgroundReminders)
            {
                try { await ConfigureScheduledServiceAsync(); }
                catch (Exception ex) { LinuxDiagnosticLog.RecordFault("systemd", ex); SetStatus("Le minuteur systemd utilisateur n'est pas disponible : " + ex.Message); }
            }
            if (_config is not null) await RefreshAsync();
            try { await ShowReleaseNotesIfNeededAsync(); }
            catch (Exception ex) { LinuxDiagnosticLog.RecordFault("desktop", ex); }
            AnnounceUpdateResult();
        };
        Closed += (_, _) =>
        {
            _schedulerTimer.Stop();
            _ecoleDirectePanel?.Dispose();
            _ecoleDirecteRuntime?.Dispose();
            _phibyPanel.Dispose();
            _jacobPanel?.Dispose();
        };
        Closing += (_, e) =>
        {
            if (!LinuxTrayActions.ShouldHideOnWindowClose(_shutdownRequested, TrayAvailable)) return;
            e.Cancel = true;
            Hide();
        };
        _schedulerTimer.Tick += async (_, _) =>
        {
            EvaluateSchedule();
            await _softBlock.CheckAsync(_focusSettings.Load(), _sessions.Load(DateTimeOffset.Now), DateTimeOffset.Now, CancellationToken.None);
            if (_ecoleDirecteRuntime is null) return;
            try { await _ecoleDirecteRuntime.Service.TickAsync(CancellationToken.None); }
            catch (Exception ex) { LinuxDiagnosticLog.RecordFault("school", ex); SetStatus("Synchronisation ÉcoleDirecte en échec : " + ex.Message); }
        };
        _softBlock.ReturnToNemoRequested += () => Dispatcher.UIThread.Post(() =>
        {
            WindowState = WindowState.Normal;
            Activate();
        });
    }

    internal bool TrayAvailable { get; set; }

    private static Border Card(Control content) => new() { Classes = { "card" }, Child = content };

    private static StackPanel SectionPage(string eyebrow, string title, Control content)
    {
        var heading = new StackPanel { Spacing = 3 };
        heading.Children.Add(new TextBlock { Text = eyebrow, Classes = { "eyebrow" } });
        heading.Children.Add(new TextBlock { Text = title, Classes = { "h1" }, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        return new StackPanel { Spacing = 18, Children = { heading, content } };
    }

    private void SetSectionPlaceholder(StackPanel host, string text)
    {
        host.Children.Clear();
        var stack = new StackPanel { Spacing = 10 };
        stack.Children.Add(new TextBlock { Text = text, Classes = { "caption" }, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        var settings = new Button { Content = "Ouvrir les réglages", HorizontalAlignment = HorizontalAlignment.Left };
        settings.Click += (_, _) => _tabs.SelectedIndex = 4;
        stack.Children.Add(settings);
        host.Children.Add(Card(stack));
    }

    private static TabItem Tab(string title, Control content) => new()
    {
        Header = title,
        Content = new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            Content = new NemoPage { Padding = new Thickness(28, 28, 28, 48), Child = content }
        }
    };

    private void SetDashboardPlaceholder()
    {
        var stack = new StackPanel { Spacing = 4 };
        stack.Children.Add(new TextBlock { Text = "MON ESPACE", Classes = { "eyebrow" } });
        stack.Children.Add(new TextBlock { Text = "Bienvenue dans Nemo", Classes = { "h1" } });
        stack.Children.Add(new TextBlock
        {
            Text = "Connecte ton compte pour voir ta semaine, ton planning et tes révisions.",
            Classes = { "caption" },
            TextWrapping = Avalonia.Media.TextWrapping.Wrap
        });
        _dashboardHost.Child = stack;
    }

    internal void PrepareForShutdown() => _shutdownRequested = true;

    internal void ActivateFromTray()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
    }

    internal void OpenPhibyFromTray() => OpenSection("phiby");

    internal void OpenJacobFromTray() => OpenSection("jacob");

    internal void SelectSection(string section)
    {
        var index = LinuxInstanceIpc.TabIndex(section);
        if (index >= 0 && index < _tabs.Items.Count) _tabs.SelectedIndex = index;
    }

    internal void OpenSection(string section)
    {
        SelectSection(section);
        ActivateFromTray();
    }

    private async Task ConnectAsync()
    {
        var server = AppConfig.NormalizeServerUrl(_server.Text);
        var token = AppConfig.ExtractToken(_token.Text);
        if (server is null || token.Length == 0)
        {
            SetStatus("Vérifie l'adresse HTTPS du serveur et le jeton Nemo.");
            return;
        }

        try
        {
            SetStatus("Connexion au serveur…");
            var config = new AppConfig(server, token);
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            var api = new NemoApiClient(http, config);
            await api.GetPlanAsync(7);
            _settings.Save(config);
            _config = config;
            _token.Text = "";
            SetConnected(true);
            SetStatus("Connecté. Jeton conservé dans le trousseau Linux.");
            await RefreshAsync();
        }
        catch (NemoApiException ex) { LinuxDiagnosticLog.RecordFault("account", ex); SetStatus($"Connexion refusée (HTTP {ex.Status}) : {ex.Message}"); }
        catch (Exception ex) { LinuxDiagnosticLog.RecordFault("account", ex); SetStatus("Connexion impossible : " + ex.Message); }
    }

    private async Task LinkAccountAsync()
    {
        var code = LinkCode.Normalize(_linkCode.Text);
        if (code is null)
        {
            SetStatus("Code de liaison incorrect. Saisis les 8 caractères affichés dans les réglages Nemo.");
            return;
        }

        var serverText = string.IsNullOrWhiteSpace(_server.Text) ? AppConfig.DefaultServerUrl : _server.Text;
        var server = AppConfig.NormalizeServerUrl(serverText);
        if (server is null)
        {
            SetStatus("Adresse du serveur invalide : une adresse HTTPS est nécessaire.");
            return;
        }

        _linkAccount.IsEnabled = false;
        try
        {
            SetStatus("Liaison de ce PC au compte Nemo…");
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            var linked = await LinkCode.RedeemAsync(http, server, code);
            var config = new AppConfig(linked.ServerUrl, linked.Token);
            _settings.Save(config);
            _config = config;
            _server.Text = linked.ServerUrl;
            _linkCode.Text = "";
            _token.Text = "";
            SetConnected(true);
            SetStatus("PC relié. Jeton conservé dans le trousseau Linux.");
            await RefreshAsync();
        }
        catch (NemoApiException ex) { LinuxDiagnosticLog.RecordFault("account", ex); SetStatus($"Liaison refusée (HTTP {ex.Status}) : {ex.Message}"); }
        catch (Exception ex) { LinuxDiagnosticLog.RecordFault("account", ex); SetStatus("Liaison impossible : " + ex.Message); }
        finally { _linkAccount.IsEnabled = _config is null; }
    }

    private async Task RefreshAsync()
    {
        if (_config is null) return;
        try
        {
            SetStatus("Chargement du planning et des révisions…");
            var (plan, review, overview, taught) = await WithApiAsync(async api =>
            {
                var currentPlan = await api.GetPlanAsync(7);
                var currentReview = await api.GetReviewTodayAsync();
                Overview? currentOverview;
                IReadOnlyList<TaughtItem> currentTaught = [];
                try { currentOverview = await api.GetOverviewAsync(); }
                catch (NemoApiException ex) when (ex.Status == 404) { currentOverview = null; }
                catch (NemoApiException) { currentOverview = null; }
                try { currentTaught = await api.GetTaughtAsync(); }
                catch (NemoApiException) { /* Older servers may not expose the class-notes summary. */ }
                return (currentPlan, currentReview, currentOverview, currentTaught);
            });
            _plan = plan;
            _planObtainedAt = DateTimeOffset.Now;
            RenderPlan(plan, review);
            _dashboardHost.Child = overview is null
                ? LinuxDashboardView.Unavailable()
                : LinuxDashboardView.Build(overview, DateTimeOffset.Now);
            if (!_sessionNotesEdited && !_sessionNotes.IsFocused && string.IsNullOrWhiteSpace(_sessionNotes.Text) && taught.Count > 0)
            {
                var prefill = TaughtItem.Prefill(taught);
                _sessionNotes.Text = prefill.Length <= 400 ? prefill : prefill[..400];
            }
            EvaluateSchedule();
            SetStatus(plan.Reliable ? "Planning synchronisé." : plan.ReliableMessage ?? "Planning reçu, mais signalé comme non fiable par le serveur.");
        }
        catch (NemoApiException ex) { LinuxDiagnosticLog.RecordFault("sync", ex); SetStatus($"Erreur serveur (HTTP {ex.Status}) : {ex.Message}"); }
        catch (Exception ex) { LinuxDiagnosticLog.RecordFault("sync", ex); SetStatus("Synchronisation impossible : " + ex.Message); }
    }

    private async Task StartReviewAsync(string? listId = null)
    {
        if (_config is null) return;
        _review.IsEnabled = false;
        foreach (var button in _reviewListButtons) button.IsEnabled = false;
        try
        {
            SetStatus("Préparation de la révision…");
            var result = await WithApiAsync(api => api.StartReviewAsync(listId));
            if (string.IsNullOrWhiteSpace(result.ExerciseUrl)) throw new InvalidOperationException("Le serveur n'a pas renvoyé le lien de la révision.");
            SaveActiveSession(result.ExerciseUrl, 25, "review");
            OpenExercise(result.ExerciseUrl);
            SetStatus($"Révision prête ({result.Questions} questions). Elle s'ouvre dans ton navigateur.");
        }
        catch (NemoApiException ex) { LinuxDiagnosticLog.RecordFault("session", ex); SetStatus($"Impossible de démarrer la révision (HTTP {ex.Status}) : {ex.Message}"); }
        catch (Exception ex) { LinuxDiagnosticLog.RecordFault("session", ex); SetStatus("Impossible de démarrer la révision : " + ex.Message); }
        finally
        {
            _review.IsEnabled = _config is not null;
            foreach (var button in _reviewListButtons) button.IsEnabled = _config is not null;
        }
    }

    private async Task StartSessionAsync()
    {
        if (_config is null) return;
        _startSession.IsEnabled = false;
        try
        {
            SetStatus("Nemo prépare ta séance…");
            var result = await WithApiAsync(api => api.StartSessionAsync(SelectedSessionMinutes()));
            if (string.IsNullOrWhiteSpace(result.ExerciseUrl))
            {
                SetStatus(result.Kind == "none"
                    ? "Aucune séance n'est disponible pour le moment. Actualise ton planning ou réessaie plus tard."
                    : "Le serveur n'a pas renvoyé le lien de la séance.");
                return;
            }
            SaveActiveSession(result.ExerciseUrl, result.Minutes, result.Kind);
            OpenExercise(result.ExerciseUrl);
            SetStatus($"Séance prête ({result.Minutes} min). Elle s'ouvre dans ton navigateur.");
        }
        catch (NemoApiException ex) { LinuxDiagnosticLog.RecordFault("session", ex); SetStatus($"Impossible de préparer la séance (HTTP {ex.Status}) : {ex.Message}"); }
        catch (Exception ex) { LinuxDiagnosticLog.RecordFault("session", ex); SetStatus("Impossible de préparer la séance : " + ex.Message); }
        finally { _startSession.IsEnabled = _config is not null; }
    }

    private async Task<T> WithApiAsync<T>(Func<NemoApiClient, Task<T>> action)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        return await action(new NemoApiClient(http, _config!));
    }

    private int SelectedSessionMinutes() => LinuxStudySessionOptions.Normalize(_sessionDuration.SelectedItem is int value ? value : null);

    private void RenderPlan(Plan plan, ReviewSummary review)
    {
        _reviewListButtons.Clear();
        var culture = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
        var panel = new StackPanel { Spacing = 10 };

        panel.Children.Add(new Border
        {
            Classes = { "dueBanner" },
            Child = new StackPanel
            {
                Spacing = 2,
                Children =
                {
                    new TextBlock { Text = "À REVOIR AUJOURD'HUI", Classes = { "eyebrowInk" } },
                    new TextBlock
                    {
                        Text = review.Due == 1 ? "1 notion à réviser" : $"{review.Due} notions à réviser",
                        Classes = { "h3" }
                    }
                }
            }
        });

        if (plan.AllSessions.Any())
        {
            foreach (var session in plan.AllSessions)
            {
                var startsAt = session.StartsAt.ToLocalTime();
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12 };
                var time = new StackPanel { Spacing = 0, VerticalAlignment = VerticalAlignment.Center };
                time.Children.Add(new TextBlock { Text = startsAt.ToString("HH:mm"), Classes = { "monoStrong" } });
                time.Children.Add(new TextBlock { Text = startsAt.ToString("ddd d MMM", culture), Classes = { "caption" } });
                row.Children.Add(time);

                var middle = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
                middle.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(session.Label) ? "Séance Nemo" : session.Label,
                    FontWeight = Avalonia.Media.FontWeight.SemiBold,
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap
                });
                middle.Children.Add(new TextBlock { Text = "Séance de révision", Classes = { "caption" } });
                Grid.SetColumn(middle, 1);
                row.Children.Add(middle);

                var minutes = new Border
                {
                    Classes = { "chip" },
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = $"{session.Minutes} min", Classes = { "mono" } }
                };
                Grid.SetColumn(minutes, 2);
                row.Children.Add(minutes);

                panel.Children.Add(new Border { Classes = { "row" }, Child = row });
            }
        }
        else
        {
            panel.Children.Add(new TextBlock { Text = "Aucune séance planifiée cette semaine.", Classes = { "caption" } });
        }

        if (review.Lists.Count > 0)
        {
            panel.Children.Add(new TextBlock { Text = "Réviser une liste précise", Classes = { "h3" }, Margin = new Thickness(0, 6, 0, 0) });
            foreach (var list in review.Lists)
            {
                var content = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10 };
                var text = new StackPanel { Spacing = 1 };
                text.Children.Add(new TextBlock { Text = $"{list.Subject} · {list.Title}", FontWeight = Avalonia.Media.FontWeight.SemiBold, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
                text.Children.Add(new TextBlock { Text = "Réviser maintenant", Classes = { "caption" } });
                content.Children.Add(text);
                var due = new TextBlock { Text = list.Due.ToString(culture), Classes = { "monoStrong" }, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(due, 1);
                content.Children.Add(due);

                var button = new Button { Content = content, Classes = { "listRow" } };
                button.Click += async (_, _) => await StartReviewAsync(list.Id);
                _reviewListButtons.Add(button);
                panel.Children.Add(button);
            }
        }
        _planHost.Child = panel;
    }

    private void EvaluateSchedule()
    {
        _startPlannedSession.IsVisible = false;
        _offeredSession = null;
        if (_plan is null) return;
        if (!_plan.Reliable)
        {
            _scheduleNotice.Text = _plan.ReliableMessage ?? "Le planning est marqué non fiable par Nemo : aucun démarrage planifié ne sera proposé.";
            return;
        }

        var now = DateTimeOffset.Now;
        var handled = _scheduleState.Handled;
        var warned = _scheduleState.Warned;
        var options = new SchedulerOptions { LockEnabled = false };
        var action = SessionScheduler.Decide(_plan, _planObtainedAt, now, handled, warned, options);
        if (action.Kind == ActionKind.Warn && action.Session is { } upcoming)
        {
            _scheduleState.MarkWarned(upcoming.Id, now);
            _notifications.Notify("Créneau Nemo proche", $"{upcoming.Label ?? "Révision"} commence à {upcoming.StartsAt.ToLocalTime():HH:mm}.");
            _scheduleNotice.Text = $"Créneau proche : {upcoming.Label ?? upcoming.Id}, à {upcoming.StartsAt.ToLocalTime():HH:mm}.";
            return;
        }
        if (action.Kind == ActionKind.OfferStart && action.Session is { } active)
        {
            if (LinuxScheduledSessionPolicy.ShouldStartAutomatically(active, now, _scheduleState.AutoStartPlannedSessions, _scheduleState.AutomaticAttempted) && !_startingPlannedSession)
            {
                _offeredSession = active;
                _ = StartPlannedSessionAsync(automatic: true);
                return;
            }
            if (LinuxScheduledSessionPolicy.TryGetStartMinutes(active, now, out var remaining))
            {
                _offeredSession = active;
                _startPlannedSession.Content = $"Démarrer ce créneau ({remaining} min)";
                _startPlannedSession.IsVisible = true;
                _startPlannedSession.IsEnabled = _config is not null && !_startingPlannedSession;
            }
            _scheduleNotice.Text = $"Créneau en cours : {active.Label ?? active.Id} jusqu'à {active.EndsAt.ToLocalTime():HH:mm}. Le démarrage est manuel; aucun verrouillage du bureau n'est appliqué.";
            return;
        }

        var next = SessionScheduler.Next(_plan, now, handled, options);
        _scheduleNotice.Text = next is null
            ? "Aucun autre créneau à venir dans ce planning."
            : $"Prochain créneau : {next.StartsAt.ToLocalTime():ddd d MMM à HH:mm} ({next.Minutes} min).";
    }

    private void UpdateAutostart()
    {
        try
        {
            _autostart.SetEnabled(_autostartToggle.IsChecked == true);
            SetStatus(_autostartToggle.IsChecked == true
                ? "Nemo démarrera à l'ouverture de ta session Linux."
                : "Démarrage automatique désactivé.");
        }
        catch (Exception ex)
        {
            _autostartToggle.IsChecked = _autostart.IsEnabled;
            LinuxDiagnosticLog.RecordFault("settings", ex);
            SetStatus("Impossible de modifier le démarrage automatique : " + ex.Message);
        }
    }

    private void UpdateAppearance()
    {
        var theme = _appearanceChoice.SelectedIndex switch { 1 => "light", 2 => "dark", _ => "system" };
        try
        {
            _appearance.Save(theme);
            App.ApplyTheme(theme);
        }
        catch (Exception ex)
        {
            _appearanceChoice.SelectedIndex = _appearance.Load() switch { "light" => 1, "dark" => 2, _ => 0 };
            LinuxDiagnosticLog.RecordFault("settings", ex);
            SetStatus("Impossible d'enregistrer l'apparence : " + ex.Message);
        }
    }

    private async Task UpdatePlannedAutoStartAsync()
    {
        var enabled = _autoStartPlannedSessions.IsChecked == true;
        var previous = !enabled;
        _scheduleState.SetAutoStartPlannedSessions(enabled, DateTimeOffset.Now);
        try
        {
            await ConfigureScheduledServiceAsync();
            SetStatus(enabled
                ? "Démarrage planifié activé dans cette session utilisateur systemd. Nemo ne verrouille pas le bureau."
                : "Démarrage planifié désactivé.");
            EvaluateSchedule();
        }
        catch (Exception ex)
        {
            _scheduleState.SetAutoStartPlannedSessions(previous, DateTimeOffset.Now);
            _autoStartPlannedSessions.IsChecked = previous;
            LinuxDiagnosticLog.RecordFault("systemd", ex);
            SetStatus("Impossible de configurer systemd --user; le réglage a été annulé : " + ex.Message);
        }
    }

    private async Task UpdateBackgroundRemindersAsync()
    {
        var enabled = _backgroundReminders.IsChecked == true;
        var previous = !enabled;
        _scheduleState.SetBackgroundReminders(enabled, DateTimeOffset.Now);
        try
        {
            await ConfigureScheduledServiceAsync();
            SetStatus(enabled
                ? "Rappels en arrière-plan activés pour les créneaux et les notions à revoir."
                : "Rappels en arrière-plan désactivés.");
        }
        catch (Exception ex)
        {
            _scheduleState.SetBackgroundReminders(previous, DateTimeOffset.Now);
            _backgroundReminders.IsChecked = previous;
            LinuxDiagnosticLog.RecordFault("systemd", ex);
            SetStatus("Impossible de configurer systemd --user; le réglage a été annulé : " + ex.Message);
        }
    }

    private Task ConfigureScheduledServiceAsync() =>
        _scheduledService.SetEnabledAsync(_scheduleState.AutoStartPlannedSessions || _scheduleState.BackgroundReminders);

    private bool SaveActiveSession(string url, int minutes, string kind)
    {
        var id = NemoPc.Core.Api.SessionStatusPolicy.ExerciseIdOf(url);
        if (id is null) return false;
        _sessions.Save(new LinuxActiveSession(id, url, DateTimeOffset.Now, Math.Clamp(minutes, 1, 240), kind));
        ShowSavedSession();
        return true;
    }

    private void ShowSavedSession()
    {
        var session = _sessions.Load(DateTimeOffset.Now);
        var visible = session is not null;
        _resumeSession.IsVisible = visible;
        _checkSession.IsVisible = visible;
        if (session is not null)
            _resumeSession.Content = $"Reprendre la séance ({session.Kind}, commencée à {session.StartedAt.ToLocalTime():HH:mm})";
    }

    private void ResumeSession()
    {
        var session = _sessions.Load(DateTimeOffset.Now);
        if (session is null) { ShowSavedSession(); return; }
        try
        {
            OpenExercise(session.ExerciseUrl);
            SetStatus("Séance rouverte dans le navigateur. Nemo gardera sa reprise jusqu'à confirmation de fin par le serveur.");
        }
        catch (Exception ex) { LinuxDiagnosticLog.RecordFault("session", ex); SetStatus("Impossible de reprendre la séance : " + ex.Message); }
    }

    private async Task CheckSessionAsync()
    {
        var session = _sessions.Load(DateTimeOffset.Now);
        if (session is null || _config is null) { ShowSavedSession(); return; }
        _checkSession.IsEnabled = false;
        try
        {
            var status = await WithApiAsync(api => api.GetSessionStatusAsync(session.ExerciseId));
            if (status.Confirmed == true && status.Completed == true && status.ExerciseId == session.ExerciseId)
            {
                _sessions.Clear();
                SetStatus("Le serveur confirme la fin de la séance. La reprise a été effacée.");
                ShowSavedSession();
            }
            else SetStatus("Le serveur ne confirme pas encore la fin. Tu peux reprendre la séance ou vérifier à nouveau plus tard.");
        }
        catch (NemoApiException ex) { LinuxDiagnosticLog.RecordFault("session", ex); SetStatus($"Vérification impossible (HTTP {ex.Status}). La reprise est conservée."); }
        catch (Exception ex) { LinuxDiagnosticLog.RecordFault("session", ex); SetStatus("Vérification impossible : " + ex.Message + " La reprise est conservée."); }
        finally { _checkSession.IsEnabled = true; }
    }

    private static void OpenExercise(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException("Le lien de révision renvoyé par le serveur n'est pas une adresse HTTPS valide.");
        var start = new ProcessStartInfo("xdg-open") { UseShellExecute = false };
        start.ArgumentList.Add(uri.AbsoluteUri);
        using var process = Process.Start(start);
        if (process is null) throw new InvalidOperationException("Impossible d'ouvrir le navigateur système (xdg-open).");
    }

    private void SetConnected(bool connected)
    {
        _phibyPanel.SetNemoConfig(connected ? _config : null);
        _connectionTitle.IsVisible = !connected;
        _connectionHint.IsVisible = !connected;
        _linkHint.IsVisible = !connected;
        _linkCode.IsVisible = !connected;
        _linkAccount.IsVisible = !connected;
        _manualLinkHint.IsVisible = !connected;
        _connect.IsVisible = !connected;
        _server.IsVisible = !connected;
        _token.IsVisible = !connected;
        _disconnect.IsVisible = connected;
        ConfigureEcoleDirecte(connected);
        _startPlannedSession.IsEnabled = connected;
        _sync.IsEnabled = connected;
        _review.IsEnabled = connected;
        foreach (var button in _reviewListButtons) button.IsEnabled = connected;
        _startSession.IsEnabled = connected;
        _token.PlaceholderText = connected ? "Jeton enregistré dans le trousseau" : "Jeton Nemo (nm_…)";
    }

    private void ConfigureEcoleDirecte(bool connected)
    {
        _ecoleDirectePanel?.Dispose();
        _ecoleDirectePanel = null;
        _ecoleDirecteHost.Children.Clear();
        _ecoleDirecteRuntime?.Dispose();
        _ecoleDirecteRuntime = null;
        _jacobPanel?.Dispose();
        _jacobPanel = null;
        _jacobHost.Children.Clear();
        if (!connected || _config is null) return;
        try
        {
            _ecoleDirecteRuntime = new LinuxEcoleDirecteRuntime(_config);
            _ecoleDirectePanel = new LinuxEcoleDirectePanel(_ecoleDirecteRuntime.Service, _ecoleDirecteRuntime.EnsureSecureStorage);
            _ecoleDirecteHost.Children.Add(Card(_ecoleDirectePanel));
        }
        catch (Exception ex)
        {
            LinuxDiagnosticLog.RecordFault("school", ex);
            _ecoleDirecteHost.Children.Add(new TextBlock { Text = "ÉcoleDirecte indisponible : " + ex.Message, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        }
        try
        {
            _jacobPanel = new LinuxJacobPanel(_config);
            _jacobHost.Children.Add(Card(_jacobPanel));
        }
        catch (Exception ex)
        {
            LinuxDiagnosticLog.RecordFault("assistant", ex);
            _jacobHost.Children.Add(new TextBlock { Text = "Jacob indisponible : " + ex.Message, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        }
    }

    private void Disconnect()
    {
        try
        {
            _settings.Clear();
            _sessions.Clear();
            _config = null;
            _plan = null;
            _planHost.Child = null;
            SetDashboardPlaceholder();
            _scheduleNotice.Text = "";
            _startPlannedSession.IsVisible = false;
            _offeredSession = null;
            _token.Text = "";
            _sessionTopic.Text = "";
            _sessionNotes.Text = "";
            _sessionNotesEdited = false;
            ShowSavedSession();
            SetConnected(false);
            SetStatus("Compte déconnecté et jeton supprimé du trousseau Linux.");
        }
        catch (Exception ex) { LinuxDiagnosticLog.RecordFault("account", ex); SetStatus("Déconnexion impossible : " + ex.Message); }
    }

    private async Task StartPlannedSessionAsync(bool automatic = false)
    {
        var session = _offeredSession;
        if (_config is null || session is null || _startingPlannedSession) return;
        _startingPlannedSession = true;
        _startPlannedSession.IsEnabled = false;
        using var startLease = LinuxScheduledStartLease.TryAcquire();
        if (startLease is null)
        {
            SetStatus("Un autre démarrage de séance est déjà en cours. Nemo n'en lancera pas un second.");
            _startingPlannedSession = false;
            EvaluateSchedule();
            return;
        }
        if (!LinuxScheduledSessionPolicy.TryGetStartMinutes(session, DateTimeOffset.Now, out var minutes))
        {
            _startPlannedSession.IsVisible = false;
            _offeredSession = null;
            _startingPlannedSession = false;
            SetStatus("Il reste moins de cinq minutes à ce créneau. Aucun nouveau parcours n'a été demandé.");
            return;
        }

        _startPlannedSession.IsEnabled = false;
        try
        {
            if (automatic) _scheduleState.MarkAutomaticAttempted(session.Id, DateTimeOffset.Now);
            SetStatus(automatic ? $"Nemo démarre automatiquement ton créneau ({minutes} min)…" : $"Nemo prépare ton créneau ({minutes} min)…");
            var result = await WithApiAsync(api => api.StartSessionAsync(minutes));
            if (string.IsNullOrWhiteSpace(result.ExerciseUrl))
            {
                SetStatus(result.Kind == "none"
                    ? "Aucune séance n'est disponible pour ce créneau. Tu peux toujours démarrer une séance libre."
                    : "Le serveur n'a pas renvoyé le lien de la séance.");
                return;
            }

            if (!SaveActiveSession(result.ExerciseUrl, result.Minutes, result.Kind))
                throw new InvalidOperationException("Le lien du parcours n'a pas d'identifiant d'exercice Nemo valide.");
            _scheduleState.MarkHandled(session.Id, DateTimeOffset.Now);
            _offeredSession = null;
            _startPlannedSession.IsVisible = false;
            OpenExercise(result.ExerciseUrl);
            SetStatus($"Créneau démarré ({result.Minutes} min). Le parcours s'ouvre dans ton navigateur.");
            EvaluateSchedule();
        }
        catch (NemoApiException ex) { LinuxDiagnosticLog.RecordFault("session", ex); SetStatus($"Impossible de démarrer le créneau (HTTP {ex.Status}) : {ex.Message}"); }
        catch (Exception ex) { LinuxDiagnosticLog.RecordFault("session", ex); SetStatus("Impossible de démarrer le créneau : " + ex.Message); }
        finally
        {
            _startingPlannedSession = false;
            _startPlannedSession.IsEnabled = _config is not null;
            EvaluateSchedule();
        }
    }

    private void SetStatus(string message) => _status.Text = message;

    private void AddDiagnosticsPanel()
    {
        var report = LinuxAccessibility.Name(new TextBox { IsReadOnly = true, AcceptsReturn = true, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MinHeight = 180, FontFamily = "monospace" }, "Rapport de diagnostic Linux");
        var logSearch = LinuxAccessibility.Name(new TextBox { PlaceholderText = "Filtrer par date, catégorie ou type d'erreur" }, "Filtrer le journal de diagnostic");
        var logEntries = LinuxAccessibility.Name(new TextBox { IsReadOnly = true, AcceptsReturn = true, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MinHeight = 100, FontFamily = "monospace" }, "Entrées du journal de diagnostic");
        void RefreshLog() => logEntries.Text = LinuxDiagnosticViewer.Format(LinuxDiagnosticLog.ReadRecent(), logSearch.Text);
        logSearch.TextChanged += (_, _) => RefreshLog();
        var refreshLog = new Button { Content = "Actualiser le journal" };
        refreshLog.Click += (_, _) => RefreshLog();
        RefreshLog();
        var refresh = new Button { Content = "Générer le diagnostic" };
        var save = new Button { Content = "Enregistrer en JSON", IsEnabled = false };
        refresh.Click += (_, _) =>
        {
            report.Text = LinuxDiagnostics.Serialize(LinuxDiagnostics.Capture());
            save.IsEnabled = true;
        };
        save.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(report.Text)) return;
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Enregistrer le diagnostic Nemo Linux",
                SuggestedFileName = $"nemo-linux-diagnostic-{DateTimeOffset.Now:yyyyMMdd-HHmmss}.json",
                FileTypeChoices = [new FilePickerFileType("JSON") { Patterns = ["*.json"] }]
            });
            if (file is null) return;
            await using var stream = await file.OpenWriteAsync();
            await using var writer = new StreamWriter(stream);
            await writer.WriteAsync(report.Text);
            SetStatus("Rapport diagnostic JSON enregistré.");
        };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { refresh, save } };
        var content = new StackPanel { Spacing = 8, Children =
        {
            new TextBlock { Text = "Résumé de l'application et des capacités Linux. Les secrets, adresses, comptes et contenus personnels sont omis." },
            new TextBlock { Text = "Journal d'erreurs local · filtre sur la date, la catégorie ou le type. Aucun message, chemin ni détail de contenu n'est conservé.", FontWeight = Avalonia.Media.FontWeight.SemiBold },
            logSearch,
            logEntries,
            refreshLog,
            actions,
            report
        }};
        _settingsContent.Children.Add(new Expander { Header = "Diagnostic Linux", Content = content, IsExpanded = false });
    }

    private void AddReleaseNotesPanel()
    {
        var version = new TextBlock
        {
            Text = $"Version installée : {LinuxReleaseNotesStore.AppVersion}",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap
        };
        var show = new Button { Content = "Voir les nouveautés" };
        show.Click += async (_, _) => await ShowReleaseNotesAsync(LinuxReleaseNotesStore.LoadEmbedded());
        var check = new Button { Content = "Rechercher une mise à jour" };
        var install = new Button { Content = "Installer la mise à jour", IsVisible = false };
        var status = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        LinuxUpdateManifest? pending = null;
        check.Click += async (_, _) =>
        {
            check.IsEnabled = false;
            install.IsVisible = false;
            pending = null;
            status.Text = "Recherche d’une nouvelle version…";
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
                var manifest = await LinuxUpdater.FetchManifestAsync(http, LinuxUpdater.ManifestUri());
                if (!LinuxUpdater.IsNewer(LinuxReleaseNotesStore.AppVersion, manifest.Version))
                {
                    status.Text = $"Nemo est déjà à jour (version {LinuxReleaseNotesStore.AppVersion}).";
                    return;
                }
                if (!LinuxUpdater.IsScriptInstall(
                        AppContext.BaseDirectory,
                        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)))
                {
                    status.Text = "Cette installation est gérée par le paquet Arch/Omarchy. " +
                                  "Mets-la à jour avec « yay -Syu nemo-linux-git » (ou paru), puis relance Nemo.";
                    return;
                }
                pending = manifest;
                install.IsVisible = true;
                status.Text = $"Version {manifest.Version} disponible. " +
                              "Nemo va la télécharger, vérifier son empreinte, l’installer puis se relancer. " +
                              "Tes réglages restent en place ; en cas d’échec, l’ancienne version est remise.";
            }
            catch (UpdateFailedException ex)
            {
                LinuxDiagnosticLog.RecordFault("desktop", ex);
                status.Text = ex.StudentMessage;
            }
            catch (Exception ex)
            {
                LinuxDiagnosticLog.RecordFault("desktop", ex);
                status.Text = "La recherche de mise à jour a échoué : " + ex.Message;
            }
            finally
            {
                check.IsEnabled = true;
            }
        };
        install.Click += async (_, _) =>
        {
            if (pending is not { } manifest) return;
            install.IsEnabled = false;
            check.IsEnabled = false;
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
                var work = Path.Combine(Path.GetTempPath(), "nemo-linux-update", manifest.Version);
                var progress = new Progress<double>(value => status.Text = $"Téléchargement… {value:P0}");
                var zip = await LinuxUpdater.DownloadPackageAsync(http, manifest, work, progress);
                status.Text = "Vérification et préparation de l’installation…";
                var package = LinuxUpdater.ExtractPackage(zip, Path.Combine(work, "pkg"));
                if (!LinuxUpdater.StartUpdate(
                        package,
                        AppContext.BaseDirectory,
                        Environment.ProcessId,
                        manifest.Version))
                {
                    status.Text = "Impossible de lancer le script de mise à jour. Réessaie, ou réinstalle avec scripts/install-linux.sh.";
                    return;
                }
                status.Text = "Mise à jour lancée. Nemo se ferme, s’installe puis se relance.";
                PrepareForShutdown();
                if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                    desktop.Shutdown();
            }
            catch (UpdateFailedException ex)
            {
                LinuxDiagnosticLog.RecordFault("desktop", ex);
                status.Text = ex.StudentMessage;
            }
            catch (Exception ex)
            {
                LinuxDiagnosticLog.RecordFault("desktop", ex);
                status.Text = "La mise à jour a échoué : " + ex.Message + " Rien n’a été installé.";
            }
            finally
            {
                install.IsEnabled = true;
                check.IsEnabled = true;
            }
        };
        var update = new TextBlock
        {
            Text = "Installation par script : Nemo peut se mettre à jour lui-même, avec vérification de la taille et du SHA-256. " +
                   "Installation par paquet Arch/Omarchy : mets à jour avec « yay -Syu nemo-linux-git » (ou paru).",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap
        };
        var content = new StackPanel { Spacing = 8, Children = { version, show, check, install, status, update } };
        _settingsContent.Children.Add(new Expander { Header = "Nouveautés et mise à jour", Content = content, IsExpanded = false });
    }

    private void AddShortcutPanel()
    {
        const string phibyBind = "bind = SUPER, P, exec, nemo-linux --phiby";
        const string jacobBind = "bind = SUPER, J, exec, nemo-linux --jacob";
        var hint = new TextBlock
        {
            Text = "Sur Omarchy/Hyprland, ajoute ces lignes à ta configuration Hyprland " +
                   "(par exemple ~/.config/hypr/bindings.conf), puis recharge Hyprland. " +
                   "Si tu as installé par script, remplace « nemo-linux » par " +
                   "~/.local/opt/nemo-linux/NemoLinux. Une relance avec --phiby ou --jacob " +
                   "réveille Nemo déjà ouvert et affiche la bonne section.",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap
        };
        var binds = new TextBox
        {
            Text = phibyBind + "\n" + jacobBind,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = Avalonia.Media.TextWrapping.NoWrap,
            FontFamily = new Avalonia.Media.FontFamily("monospace"),
            MinHeight = 58
        };
        var copy = new Button { Content = "Copier les raccourcis" };
        var status = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        copy.Click += async (_, _) =>
        {
            try
            {
                if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
                {
                    await clipboard.SetTextAsync(binds.Text ?? "");
                    status.Text = "Raccourcis copiés. Colle-les dans ta configuration Hyprland.";
                }
                else
                {
                    status.Text = "Le presse-papiers n’est pas disponible : sélectionne le texte ci-dessus.";
                }
            }
            catch (Exception ex)
            {
                LinuxDiagnosticLog.RecordFault("desktop", ex);
                status.Text = "Impossible de copier : sélectionne le texte ci-dessus.";
            }
        };
        var content = new StackPanel { Spacing = 8, Children = { hint, binds, copy, status } };
        _settingsContent.Children.Add(new Expander
        {
            Header = "Raccourci clavier (Hyprland)",
            Content = content,
            IsExpanded = false
        });
    }

    /// <summary>Le script de mise à jour écrit son résultat : on l'annonce une fois, au démarrage suivant.</summary>
    private void AnnounceUpdateResult()
    {
        if (LinuxUpdater.TakeResult() is not { } result) return;
        var title = result.Ok ? "Nemo Linux est à jour" : "Mise à jour annulée";
        var text = result.Ok
            ? (string.IsNullOrWhiteSpace(result.Version)
                ? "La dernière version est installée."
                : $"Version {result.Version.Split(' ')[0]} installée.")
            : (string.IsNullOrWhiteSpace(result.Message)
                ? "L’ancienne version a été remise en place."
                : result.Message);
        SetStatus(title + " : " + text);
        _notifications.Notify(title, text);
    }

    private async Task ShowReleaseNotesIfNeededAsync()
    {
        var notes = LinuxReleaseNotesStore.LoadEmbedded();
        var firstInstall = _config is null && !File.Exists(_releaseNotes.FilePath);
        var decision = ReleaseNotes.Decide(notes, _releaseNotes.LoadLastSeenId(), firstInstall);
        if (decision.MarkSeen is { Length: > 0 } markSeen) _releaseNotes.SaveLastSeenId(markSeen);
        if (decision.Show.Count > 0) await ShowReleaseNotesAsync(decision.Show);
    }

    private async Task ShowReleaseNotesAsync(IReadOnlyList<ReleaseNote> notes)
    {
        if (notes.Count == 0)
        {
            SetStatus("Aucune note de version n’est disponible dans cette installation.");
            return;
        }

        var dialog = new Window
        {
            Title = "Nemo Linux · quoi de neuf",
            Width = 680,
            Height = 560,
            MinWidth = 480,
            MinHeight = 360,
            CanResize = true,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var list = new StackPanel { Spacing = 16, Margin = new Thickness(20) };
        foreach (var note in notes.Take(ReleaseNotes.MaxShown))
        {
            list.Children.Add(new TextBlock
            {
                Text = note.Title,
                FontSize = 19,
                FontWeight = Avalonia.Media.FontWeight.SemiBold,
                TextWrapping = Avalonia.Media.TextWrapping.Wrap
            });
            if (!string.IsNullOrWhiteSpace(note.Date))
                list.Children.Add(new TextBlock { Text = note.Date, Opacity = 0.7 });
            foreach (var highlight in note.Highlights)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
                if (!string.IsNullOrWhiteSpace(highlight.Icon))
                    row.Children.Add(new TextBlock { Text = highlight.Icon, FontSize = 24 });
                var text = new StackPanel { Spacing = 2 };
                if (!string.IsNullOrWhiteSpace(highlight.Title))
                    text.Children.Add(new TextBlock { Text = highlight.Title, FontWeight = Avalonia.Media.FontWeight.SemiBold, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
                if (!string.IsNullOrWhiteSpace(highlight.Text))
                    text.Children.Add(new TextBlock { Text = highlight.Text, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
                row.Children.Add(text);
                list.Children.Add(row);
            }
        }
        var close = new Button { Content = "Fermer", HorizontalAlignment = HorizontalAlignment.Right };
        close.Click += (_, _) => dialog.Close();
        list.Children.Add(close);
        dialog.Content = new ScrollViewer
        {
            Content = list,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
        };
        await dialog.ShowDialog(this);
        _releaseNotes.SaveLastSeenId(notes[0].Id);
    }

    private void AddSoftBlockPanel()
    {
        var saved = _focusSettings.Load();
        var enabled = new CheckBox { Content = "Activer les rappels doux pendant une séance", IsChecked = saved.Enabled };
        var keywords = LinuxAccessibility.Name(new TextBox
        {
            Text = string.Join(", ", saved.Keywords),
            PlaceholderText = "Ex. Discord, YouTube",
            AcceptsReturn = false
        }, "Mots-clés des rappels doux");
        var save = new Button { Content = "Enregistrer le rappel" };
        save.Click += (_, _) =>
        {
            try
            {
                _focusSettings.Save(enabled.IsChecked == true, keywords.Text);
                SetStatus(enabled.IsChecked == true
                    ? "Rappel doux activé pour les fenêtres indiquées pendant une séance. Tu peux toujours continuer à les utiliser."
                    : "Rappel doux désactivé.");
            }
            catch (Exception ex) { LinuxDiagnosticLog.RecordFault("settings", ex); SetStatus("Réglage du rappel impossible : " + ex.Message); }
        };
        var content = new StackPanel { Spacing = 8, Children =
        {
            new TextBlock { Text = "Omarchy/Hyprland uniquement. Nemo compare localement les mots-clés avec le nom de la fenêtre active pendant une séance et affiche au plus un rappel toutes les 10 minutes. Aucune fenêtre n'est fermée, déplacée ou bloquée; fermer la notification permet de continuer." , TextWrapping = Avalonia.Media.TextWrapping.Wrap },
            enabled,
            new TextBlock { Text = "Noms d'applications ou mots-clés dans le titre (séparés par des virgules)" },
            keywords,
            save
        }};
        _settingsContent.Children.Add(new Expander { Header = "Blocage léger · rappel de concentration", Content = content, IsExpanded = false });
    }

}
