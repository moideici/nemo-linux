using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using NemoPc.Core.Homework;
using NemoPc.Core.Storage;

namespace NemoLinux;

internal sealed class LinuxJacobPanel : StackPanel, IDisposable
{
    private const int MaxStepLabelLength = 80;
    private readonly LinuxJacobRuntime _runtime;
    private readonly StackPanel _tasks = new() { Spacing = 6 };
    private readonly StackPanel _taskActions = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
    private readonly StackPanel _steps = new() { Spacing = 4 };
    private readonly StackPanel _ladderActions = new() { Spacing = 6 };
    private readonly List<Button> _ladderButtons = [];
    private readonly TextBlock _ladderHeading = new() { Text = "Aide progressive", FontWeight = FontWeight.SemiBold };
    private readonly StackPanel _reviewResults = new() { Spacing = 6 };
    private readonly StackPanel _journal = new() { Spacing = 4 };
    private readonly StackPanel _attachments = new() { Spacing = 4 };
    private readonly TextBox _stepLabel = LinuxAccessibility.Name(new TextBox { MaxLength = MaxStepLabelLength, PlaceholderText = "Nom de l’étape" }, "Nom de la nouvelle étape");
    private readonly Button _addStep = new() { Content = "Ajouter l’étape" };
    private readonly LinuxJacobFocusTimer _focusTimer = new();
    private readonly DispatcherTimer _focusTimerTicker = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly StackPanel _focusTimerRow = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
    private readonly TextBlock _focusTimerText = new() { FontWeight = FontWeight.SemiBold };
    private readonly Button _focusTimerToggle = new();
    private readonly Button _focusTimerReset = new() { Content = "Arrêter", IsVisible = false };
    private readonly TextBlock _detail = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _transcript = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ScrollViewer _transcriptViewer = new() { Height = 180 };
    private string? _lastTranscriptHomeworkId;
    private readonly TextBlock _reviewFileLabel = new() { Text = "Aucun fichier choisi pour la relecture." };
    private readonly TextBlock _courseFolderLabel = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBox _question = LinuxAccessibility.Name(new TextBox { AcceptsReturn = true, MinHeight = 60, TextWrapping = TextWrapping.Wrap, PlaceholderText = "Demande un indice ou explique où tu bloques…" }, "Message pour Jacob");
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ComboBox _assistantChoice = LinuxAccessibility.Name(new ComboBox { Width = 260 }, "Fournisseur IA de Jacob");
    private readonly Button _openSiteAssistant = new() { Content = "Ouvrir Claude / ChatGPT", IsVisible = false };
    private readonly Button _forgetSiteAccount = new() { Content = "Oublier les sessions site", IsVisible = false };
    private readonly Button _plan = new() { Content = "Préparer un plan" };
    private readonly Button _finish = new() { Content = "J’ai fini" };
    private readonly Button _blocked = new() { Content = "Je suis bloqué", IsEnabled = false };
    private readonly CheckBox _tried = new() { Content = "J’ai essayé par moi-même" };
    private readonly Button _chooseReviewFile = new() { Content = "Choisir un fichier à relire" };
    private readonly Button _clearReviewFile = new() { Content = "Oublier le fichier" };
    private readonly Button _review = new() { Content = "Faire relire par Jacob", IsEnabled = false };
    private readonly Button _submitAnyway = new() { Content = "Rendre quand même" };
    private readonly Button _unseenReviews = new() { Content = "Relectures à voir" };
    private readonly CheckBox _allowScreenReview = new() { Content = "Autoriser l’écran pour le chat et les relectures" };
    private readonly CheckBox _allowClipboard = new() { Content = "Autoriser le presse-papiers dans le chat Jacob" };
    private readonly CheckBox _allowFolder = new() { Content = "Autoriser la lecture du dossier choisi dans le chat Jacob" };
    private readonly CheckBox _allowFileEdits = new() { Content = "Autoriser les modifications de fichiers texte (confirmation obligatoire pour chaque modification)" };
    private readonly CheckBox _autoReview = new() { Content = "Relire automatiquement quand je marque un devoir comme fini (Phiby utilise seulement les sources autorisées)" };
    private readonly Button _chooseFolder = new() { Content = "Choisir le dossier de cours" };
    private readonly Button _clearFolder = new() { Content = "Oublier le dossier", IsEnabled = false };
    private readonly Button _send = new() { Content = "Demander à Jacob" };
    private readonly Button _stopChat = new() { Content = "Arrêter Jacob", IsVisible = false };
    private bool _busy;

    public LinuxJacobPanel(AppConfig config)
    {
        _runtime = new LinuxJacobRuntime(config, () => TopLevel.GetTopLevel(this) as Window);
        Spacing = 10;
        _focusTimerText.Text = LinuxJacobFocusTimer.Format(_runtime.FocusMinutes * 60);
        _focusTimerToggle.Content = $"Minuteur {_runtime.FocusMinutes} min";
        _focusTimerRow.Children.Add(_focusTimerText);
        _focusTimerRow.Children.Add(_focusTimerToggle);
        _focusTimerRow.Children.Add(_focusTimerReset);
        _focusTimerToggle.Click += async (_, _) => await ToggleFocusTimerAsync();
        _focusTimerReset.Click += async (_, _) => await ResetFocusTimerAsync();
        _focusTimerTicker.Tick += async (_, _) => await TickFocusTimerAsync();
        Children.Add(new TextBlock { Text = "Jacob · devoirs", FontSize = 20, FontWeight = FontWeight.SemiBold });
        Children.Add(new TextBlock { Text = "Jacob lit les devoirs Nemo et garde ici leur avancement local. Choisis le fournisseur actif de Phiby ou un site Claude/ChatGPT. Le site s’ouvre dans une fenêtre Nemo visible; Jacob n’approuve aucune demande d’accès à ta place. Si tu es bloqué, indique-le pour ajouter une notion à revoir dans Nemo.", TextWrapping = TextWrapping.Wrap });
        _assistantChoice.Items.Add("Fournisseur actif de Phiby");
        _assistantChoice.Items.Add("Site de Claude");
        _assistantChoice.Items.Add("Site de ChatGPT");
        _assistantChoice.SelectedIndex = _runtime.AssistantChoice switch { "claude-site" => 1, "chatgpt-site" => 2, _ => 0 };
        _assistantChoice.SelectionChanged += (_, _) =>
        {
            var choice = _assistantChoice.SelectedIndex switch { 1 => "claude-site", 2 => "chatgpt-site", _ => "native" };
            try
            {
                _runtime.SetAssistant(choice);
                _openSiteAssistant.IsVisible = choice != "native";
                _forgetSiteAccount.IsVisible = choice != "native";
                _status.Text = choice == "native" ? "Jacob utilise le fournisseur actif de Phiby." : "Connecte-toi au site dans la fenêtre visible. La conversation et les réponses restent affichées chez le fournisseur.";
            }
            catch (Exception ex)
            {
                _assistantChoice.SelectedIndex = _runtime.AssistantChoice switch { "claude-site" => 1, "chatgpt-site" => 2, _ => 0 };
                LinuxDiagnosticLog.RecordFault("assistant", ex);
                _status.Text = "Impossible d’enregistrer le fournisseur Jacob : " + ex.Message;
            }
        };
        _openSiteAssistant.Click += async (_, _) => await _runtime.OpenSiteAsync();
        _forgetSiteAccount.Click += async (_, _) => await ForgetSiteAccountAsync();
        Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _assistantChoice, _openSiteAssistant, _forgetSiteAccount } });
        Children.Add(new TextBlock { Text = "Relecture : choisis explicitement un fichier; il n’est exposé qu’à la relecture. L’écran peut être autorisé pour le chat et les relectures. Les sources ne sont lues qu’à la demande ou au lancement explicite de la relecture.", TextWrapping = TextWrapping.Wrap });
        _autoReview.IsChecked = _runtime.AutoReview;
        _autoReview.Click += (_, _) =>
        {
            try
            {
                _runtime.SetAutoReview(_autoReview.IsChecked == true);
                _status.Text = _autoReview.IsChecked == true ? "La relecture automatique est activée. Elle ne voit que les sources déjà autorisées." : "La relecture automatique est désactivée.";
            }
            catch (Exception ex)
            {
                _autoReview.IsChecked = _runtime.AutoReview;
                LinuxDiagnosticLog.RecordFault("settings", ex);
                _status.Text = "Impossible d'enregistrer ce réglage : " + ex.Message;
            }
        };
        Children.Add(_autoReview);
        _chooseReviewFile.Click += async (_, _) => await ChooseReviewFileAsync();
        _clearReviewFile.Click += (_, _) =>
        {
            _runtime.SetReviewFile(null);
            Render();
            _status.Text = "Le fichier a été retiré; Jacob n’y a plus accès.";
        };
        _review.Click += async (_, _) =>
        {
            if (_runtime.Engine.SelectedId is { } id) await HandleReviewAsync(id);
        };
        _submitAnyway.Click += async (_, _) =>
        {
            if (SubmitAnywayCommand(_runtime.Engine.SelectedId) is { } command)
                await HandleAsync(command);
        };
        _allowScreenReview.Click += (_, _) =>
        {
            _runtime.SetScreenAllowed(_allowScreenReview.IsChecked == true);
            _status.Text = _allowScreenReview.IsChecked == true ? "Écran autorisé pour le chat et les relectures de cette session." : "Accès à l’écran désactivé.";
            Render();
        };
        _allowClipboard.Click += (_, _) =>
        {
            _runtime.SetClipboardAllowed(_allowClipboard.IsChecked == true);
            _status.Text = _allowClipboard.IsChecked == true ? "Presse-papiers autorisé pour le chat de cette session." : "Accès au presse-papiers désactivé.";
            Render();
        };
        _chooseFolder.Click += async (_, _) => await ChooseFolderAsync();
        _clearFolder.Click += (_, _) =>
        {
            _runtime.SetCourseFolder(null);
            _allowFolder.IsChecked = false;
            Render();
            _status.Text = "Le dossier a été retiré; Jacob n’y a plus accès.";
        };
        _allowFolder.Click += (_, _) =>
        {
            _runtime.SetFolderAllowed(_allowFolder.IsChecked == true);
            Render();
        };
        _allowFileEdits.Click += (_, _) =>
        {
            _runtime.SetEditAllowed(_allowFileEdits.IsChecked == true);
            Render();
        };
        Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _chooseReviewFile, _clearReviewFile, _review } });
        Children.Add(_reviewFileLabel);
        Children.Add(_allowScreenReview);
        Children.Add(_allowClipboard);
        Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _chooseFolder, _clearFolder } });
        Children.Add(_courseFolderLabel);
        Children.Add(_allowFolder);
        Children.Add(_allowFileEdits);
        var refresh = new Button { Content = "Actualiser les devoirs" };
        refresh.Click += async (_, _) => await RefreshAsync();
        Children.Add(refresh);
        _unseenReviews.Click += async (_, _) => await OpenUnseenReviewAsync();
        Children.Add(_unseenReviews);
        Children.Add(_status);
        Children.Add(_tasks);
        Children.Add(_detail);
        Children.Add(_attachments);
        Children.Add(_journal);
        _plan.Click += async (_, _) => await HandleAsync(new JacobCommand.PlanAsk(_runtime.Engine.SelectedId ?? ""));
        _finish.Click += async (_, _) =>
        {
            if (_runtime.Engine.SelectedId is { } id) await HandleAsync(new JacobCommand.Finish(id));
        };
        _send.Click += async (_, _) => await SendAsync();
        _blocked.Click += async (_, _) =>
        {
            var selected = _runtime.Engine.View().Entries.FirstOrDefault(e => e.Item.Id == _runtime.Engine.SelectedId);
            if (BlockedCommand(selected?.Item.Id, selected?.State.BlockedSent == true) is { } command)
                await HandleAsync(command);
        };
        _stopChat.Click += async (_, _) => await _runtime.Engine.HandleAsync(new JacobCommand.Stop());
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.Add(_plan);
        actions.Children.Add(_finish);
        foreach (var (label, status) in new[]
        {
            ("À faire", HomeworkStatus.Todo), ("En cours", HomeworkStatus.Doing), ("Reporter", HomeworkStatus.Postponed), ("Fait (local)", HomeworkStatus.Done)
        })
        {
            var button = new Button { Content = label };
            button.Click += async (_, _) =>
            {
                if (StatusCommand(_runtime.Engine.SelectedId, status) is { } command)
                    await HandleAsync(command);
            };
            _taskActions.Children.Add(button);
        }
        _taskActions.Children.Add(_blocked);
        Children.Add(actions);
        Children.Add(_taskActions);
        Children.Add(_focusTimerRow);
        var addStep = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _stepLabel, _addStep } };
        _addStep.Click += async (_, _) =>
        {
            var command = StepAddCommand(_runtime.Engine.SelectedId, _stepLabel.Text);
            if (command is null)
            {
                _status.Text = "Choisis un devoir et saisis une étape d’au moins 3 caractères.";
                return;
            }
            await HandleAsync(command);
            _stepLabel.Text = "";
        };
        Children.Add(addStep);
        Children.Add(_ladderHeading);
        _tried.Click += async (_, _) =>
        {
            if (TriedCommand(_runtime.Engine.SelectedId, _tried.IsChecked == true) is { } command)
                await HandleAsync(command);
        };
        Children.Add(_tried);
        for (var level = 0; level < JacobLadder.Labels.Length; level++)
        {
            var requestedLevel = level;
            var button = new Button { Content = $"{level + 1} · {JacobLadder.Labels[level]}" };
            button.Click += async (_, _) =>
            {
                if (LadderCommand(_runtime.Engine.SelectedId, requestedLevel, _tried.IsChecked == true) is { } command)
                    await HandleAsync(command);
            };
            _ladderButtons.Add(button);
            _ladderActions.Children.Add(button);
        }
        Children.Add(_ladderActions);
        Children.Add(new TextBlock { Text = "Étapes", FontWeight = FontWeight.SemiBold });
        Children.Add(_steps);
        Children.Add(new TextBlock { Text = "Relecture", FontWeight = FontWeight.SemiBold });
        Children.Add(_reviewResults);
        _transcriptViewer.Content = _transcript;
        Children.Add(_transcriptViewer);
        Children.Add(_question);
        actions.Children.Add(_send);
        actions.Children.Add(_stopChat);
        _runtime.Engine.Changed += Render;
        _runtime.Engine.ChatChanged += _ => Dispatcher.UIThread.Post(Render);
        _runtime.StatusChanged += value => Dispatcher.UIThread.Post(() => _status.Text = value);
        _runtime.ReviewFocusRequested += id => Dispatcher.UIThread.Post(async () =>
        {
            await HandleAsync(new JacobCommand.Select(id));
            _status.Text = "Relecture prête : résultat affiché pour ce devoir.";
        });
    }

    /// <summary>La « cloche » de la page Windows : ouvrir la première relecture qui n'a pas encore été lue.</summary>
    private async Task OpenUnseenReviewAsync()
    {
        var engine = _runtime.Engine;
        var target = FirstUnseenReviewId(engine.View().Entries);
        if (target is null)
        {
            _status.Text = "Aucune relecture en attente.";
            return;
        }
        await HandleAsync(new JacobCommand.OpenReview(target));
        _status.Text = "Relecture ouverte : le résultat est affiché pour ce devoir.";
    }

    /// <summary>Le premier devoir dont la relecture existe mais n'a pas encore été lue.</summary>
    internal static string? FirstUnseenReviewId(IEnumerable<HomeworkEntry> entries) =>
        entries.FirstOrDefault(e => e.State.Review is { Result: not null, Seen: false })?.Item.Id;

    private async Task RefreshAsync()
    {
        _status.Text = "Lecture des devoirs depuis Nemo…";
        await _runtime.RefreshAsync(true);
        Render();
    }

    private async Task ForgetSiteAccountAsync()
    {
        var owner = TopLevel.GetTopLevel(this) as Window;
        if (owner is null) return;
        var dialog = new Window { Title = "Oublier les sessions du site ?", Width = 440, Height = 190, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var content = new StackPanel { Margin = new Thickness(20), Spacing = 14 };
        content.Children.Add(new TextBlock
        {
            Text = "Nemo va fermer ses fenêtres Claude/ChatGPT et supprimer les cookies, l'historique et les autres données de navigation enregistrés dans son profil privé. Cela ne déconnecte pas les autres navigateurs.",
            TextWrapping = TextWrapping.Wrap
        });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
        var cancel = new Button { Content = "Annuler" };
        cancel.Click += (_, _) => dialog.Close(false);
        var confirm = new Button { Content = "Oublier les sessions" };
        confirm.Click += (_, _) => dialog.Close(true);
        buttons.Children.Add(cancel);
        buttons.Children.Add(confirm);
        content.Children.Add(buttons);
        dialog.Content = content;
        if (await dialog.ShowDialog<bool>(owner) == true) await _runtime.ForgetSiteAccountAsync();
    }

    private async Task ChooseReviewFileAsync()
    {
        var top = TopLevel.GetTopLevel(this);
        if (top?.StorageProvider is not { CanOpen: true } storage)
        {
            _status.Text = "Le sélecteur de fichiers Linux n’est pas disponible dans cette session graphique.";
            return;
        }
        try
        {
            var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Choisir le devoir à relire",
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType("Documents pris en charge")
                    {
                        Patterns = ["*.txt", "*.md", "*.csv", "*.docx", "*.odt", "*.rtf", "*.pdf", "*.html", "*.htm", "*.xhtml", "*.epub", "*.ipynb"]
                    }
                ]
            });
            var path = files.FirstOrDefault()?.Path.LocalPath;
            if (string.IsNullOrWhiteSpace(path)) return;
            _runtime.SetReviewFile(path);
            Render();
            _status.Text = "Fichier choisi. Son contenu ne sera lu qu’au lancement explicite de la relecture.";
        }
        catch (Exception ex) { LinuxDiagnosticLog.RecordFault("file", ex); _status.Text = "Impossible de choisir le fichier : " + ex.Message; }
    }

    private async Task ChooseFolderAsync()
    {
        var top = TopLevel.GetTopLevel(this);
        if (top?.StorageProvider is not { CanPickFolder: true } storage)
        {
            _status.Text = "Le sélecteur de dossiers Linux n’est pas disponible dans cette session graphique.";
            return;
        }
        try
        {
            var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choisir le dossier de cours de Jacob", AllowMultiple = false });
            var path = folders.FirstOrDefault()?.Path.LocalPath;
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return;
            _runtime.SetCourseFolder(path);
            Render();
            _status.Text = "Dossier choisi. Active l’autorisation pour que Jacob le consulte dans le chat.";
        }
        catch (Exception ex) { LinuxDiagnosticLog.RecordFault("file", ex); _status.Text = "Impossible de choisir le dossier : " + ex.Message; }
    }

    private async Task SendAsync()
    {
        var id = _runtime.Engine.SelectedId;
        var text = (_question.Text ?? "").Trim();
        if (id is null || text.Length == 0 || _busy) return;
        _question.Text = "";
        await HandleAsync(new JacobCommand.Chat(id, text));
    }

    private async Task HandleAsync(JacobCommand command)
    {
        if (command is JacobCommand.PlanAsk && string.IsNullOrEmpty(((JacobCommand.PlanAsk)command).Id))
        {
            _status.Text = "Choisis d’abord un devoir.";
            return;
        }
        if (command is JacobCommand.Finish)
            await ReportFocusAsync(_focusTimer.Flush());
        _busy = true;
        _plan.IsEnabled = _send.IsEnabled = false;
        _submitAnyway.IsEnabled = false;
        _tried.IsEnabled = false;
        foreach (var button in _ladderButtons) button.IsEnabled = false;
        try { await _runtime.Engine.HandleAsync(command); }
        finally { _busy = false; _plan.IsEnabled = _send.IsEnabled = true; Render(); }
    }

    private async Task HandleReviewAsync(string id)
    {
        if (_busy) return;
        _busy = true;
        _plan.IsEnabled = _send.IsEnabled = _chooseReviewFile.IsEnabled = _clearReviewFile.IsEnabled = _allowScreenReview.IsEnabled = false;
        try { await _runtime.StartReviewAsync(id); }
        finally { _busy = false; Render(); }
    }

    private void Render()
    {
        if (!Dispatcher.UIThread.CheckAccess()) { Dispatcher.UIThread.Post(Render); return; }
        var engine = _runtime.Engine;
        _assistantChoice.IsEnabled = !_busy && !engine.ChatBusy;
        _openSiteAssistant.IsEnabled = !_busy && !engine.ChatBusy;
        _forgetSiteAccount.IsEnabled = !_busy && !engine.ChatBusy;
        var view = engine.View();
        var selected = view.Entries.FirstOrDefault(e => e.Item.Id == engine.SelectedId);
        RenderFocusTimer(selected?.Item.Id);
        _journal.Children.Clear();
        _journal.IsVisible = selected?.State.Journal.Count > 0;
        if (selected is not null && selected.State.Journal.Count > 0)
        {
            _journal.Children.Add(new TextBlock { Text = "Journal du devoir", FontWeight = FontWeight.SemiBold });
            foreach (var line in JournalLines(selected.State.Journal))
                _journal.Children.Add(new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap });
        }
        _stopChat.IsVisible = engine.ChatBusy;
        _stopChat.IsEnabled = engine.ChatBusy;
        _send.IsEnabled = !_busy && !engine.ChatBusy;
        _finish.IsVisible = selected is not null && selected.Status != HomeworkStatus.Done;
        _finish.IsEnabled = CanFinishHomework(selected?.Status, _busy, engine.ChatBusy);
        var blockedSent = selected?.State.BlockedSent == true;
        _blocked.Content = blockedSent ? "Ajouté à tes révisions" : "Je suis bloqué";
        _blocked.IsEnabled = BlockedCommand(selected?.Item.Id, blockedSent) is not null && !_busy && !engine.ChatBusy;
        _tried.IsChecked = selected?.State.Tried == true;
        _ladderHeading.IsVisible = ShowProgressiveHelp(selected?.Item.Id);
        _ladderActions.IsVisible = _ladderHeading.IsVisible;
        _tried.IsVisible = ShowTriedConfirmation(selected?.Item.Id, selected?.State.Tried == true);
        _tried.IsEnabled = _tried.IsVisible && !_busy && !engine.ChatBusy;
        var canEditSteps = selected is not null && !_busy && !engine.ChatBusy;
        _stepLabel.IsEnabled = _addStep.IsEnabled = canEditSteps && selected!.State.Steps.Count < 12;
        for (var level = 0; level < _ladderButtons.Count; level++)
            _ladderButtons[level].IsEnabled = selected is not null && !_busy && !engine.ChatBusy
                && JacobLadder.CanRequest(level, selected.State.Tried);
        _tasks.Children.Clear();
        foreach (var group in view.Entries.GroupBy(e => e.Group))
        {
            _tasks.Children.Add(new TextBlock { Text = HomeworkGroups.Label(group.Key), FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 0) });
            var groupEntries = group.ToList();
            for (var index = 0; index < groupEntries.Count; index++)
            {
                var entry = groupEntries[index];
                var flag = HomeworkListFlag(engine.ReviewOf(entry.Item.Id), entry.Status, entry.ExamLabel);
                var flagText = flag is null ? "" : " · " + flag;
                var button = new Button { Content = $"{entry.Item.Subject} · {entry.Item.Title} — {entry.Item.Due?.ToString("d MMM") ?? "sans date"} · {entry.Minutes} min · {Status(entry.Status)}{flagText}", HorizontalContentAlignment = HorizontalAlignment.Left };
                button.Click += async (_, _) => await HandleAsync(new JacobCommand.Select(entry.Item.Id));
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                row.Children.Add(button);
                var column = 1;
                if (MoveCommand(entry.Item.Id, -1) is { } moveUp && index > 0)
                {
                    row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
                    var up = LinuxAccessibility.Name(new Button { Content = "▲" }, "Monter");
                    Grid.SetColumn(up, column++);
                    up.Click += async (_, _) => await HandleAsync(moveUp);
                    row.Children.Add(up);
                }
                if (MoveCommand(entry.Item.Id, 1) is { } moveDown && index < groupEntries.Count - 1)
                {
                    row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
                    var down = LinuxAccessibility.Name(new Button { Content = "▼" }, "Descendre");
                    Grid.SetColumn(down, column);
                    down.Click += async (_, _) => await HandleAsync(moveDown);
                    row.Children.Add(down);
                }
                _tasks.Children.Add(row);
            }
        }
        _detail.Text = selected is null ? "Aucun devoir affiché. Actualise la liste après avoir connecté ÉcoleDirecte dans le panneau correspondant." :
            $"{selected.Item.Subject} — {selected.Item.Title}\nÀ rendre : {HomeworkViews.DueText(selected.Item.Due, DateOnly.FromDateTime(DateTime.Now))}\n{HomeworkMeta(selected.Minutes, selected.ExamLabel)}\n{HomeworkTextOrAttachmentHint(selected.Item.Text)}\nÉtat Nemo local : {Status(selected.Status)}{RemoteDoneNote(selected.Status, selected.Item.RemoteDone)}. {JacobEngine.LocalDoneNote}{OnlineSubmissionNote(selected.Item.SubmitOnline)}";
        _attachments.Children.Clear();
        _attachments.IsVisible = selected?.Item.Attachments.Count > 0;
        if (selected is not null && selected.Item.Attachments.Count > 0)
        {
            _attachments.Children.Add(new TextBlock { Text = "Pièces jointes", FontWeight = FontWeight.SemiBold });
            foreach (var attachmentName in AttachmentNames(selected.Item.Attachments))
                _attachments.Children.Add(new TextBlock { Text = attachmentName, TextWrapping = TextWrapping.Wrap });
        }
        _steps.Children.Clear();
        _reviewResults.Children.Clear();
        var reviewBusy = view.Entries.Any(e => engine.ReviewRunning(e.Item.Id));
        var unseen = engine.UnseenReviews;
        _unseenReviews.Content = unseen > 0 ? $"Relectures à voir ({unseen})" : "Relectures à voir";
        _unseenReviews.IsEnabled = unseen > 0 && !_busy && !engine.ChatBusy;
        _chooseReviewFile.IsEnabled = _clearReviewFile.IsEnabled = !reviewBusy && !_busy;
        _allowScreenReview.IsEnabled = _allowClipboard.IsEnabled = !reviewBusy && !_busy;
        _chooseFolder.IsEnabled = _clearFolder.IsEnabled = _allowFolder.IsEnabled = _allowFileEdits.IsEnabled = !reviewBusy && !_busy;
        _allowScreenReview.IsChecked = _runtime.ScreenReviewAllowed;
        _allowClipboard.IsChecked = _runtime.ClipboardAllowed;
        _allowFolder.IsChecked = _runtime.FolderAllowed;
        _allowFileEdits.IsChecked = _runtime.EditAllowed;
        _allowFileEdits.IsEnabled = _allowFileEdits.IsEnabled && _runtime.FolderAllowed && _runtime.CourseFolder is not null;
        _courseFolderLabel.Text = _runtime.CourseFolder is { } folder ? $"Dossier disponible : {folder}" : "Aucun dossier de cours choisi.";
        _review.IsEnabled = selected is not null && (_runtime.ReviewFileName is not null || _runtime.ScreenReviewAllowed) && !_busy && !engine.ReviewRunning(selected.Item.Id);
        _reviewFileLabel.Text = _runtime.ReviewFileName is { } name ? $"Fichier choisi : {name}" : "Aucun fichier choisi pour la relecture.";
        if (selected is not null)
        {
            for (var i = 0; i < selected.State.Steps.Count; i++)
            {
                var index = i;
                var step = selected.State.Steps[i];
                var button = new Button { Content = $"{(step.Done ? "☑" : "☐")} {step.Minutes} min", IsEnabled = canEditSteps };
                button.Click += async (_, _) => await HandleAsync(new JacobCommand.StepToggle(selected.Item.Id, index));
                var label = LinuxAccessibility.Name(new TextBox { Text = step.Label, MaxLength = MaxStepLabelLength, Width = 180, IsEnabled = canEditSteps }, $"Nom de l’étape {index + 1}");
                var rename = new Button { Content = "Renommer", IsEnabled = canEditSteps };
                rename.Click += async (_, _) =>
                {
                    if (StepRenameCommand(selected.Item.Id, index, label.Text) is { } command)
                        await HandleAsync(command);
                    else
                        _status.Text = "Le nom d’une étape doit contenir entre 3 et 80 caractères.";
                };
                var remove = new Button { Content = "Retirer", IsEnabled = canEditSteps };
                remove.Click += async (_, _) =>
                {
                    if (StepRemoveCommand(selected.Item.Id, index) is { } command)
                        await HandleAsync(command);
                };
                _steps.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { button, label, rename, remove } });
            }
            var review = engine.ReviewOf(selected.Item.Id);
            if (engine.ReviewRunning(selected.Item.Id))
                _reviewResults.Children.Add(new TextBlock { Text = "Jacob relit les sources autorisées…" });
            else if (review is { State: "result", Stored.Result: { } result })
            {
                _reviewResults.Children.Add(new TextBlock { Text = $"{result.Summary(review.Stored.Resolved)} · {review.Stored.At.ToLocalTime():g}", FontWeight = FontWeight.SemiBold });
                foreach (var source in result.Sources)
                    _reviewResults.Children.Add(new TextBlock { Text = $"Source · {source.Label} : {source.State}{(string.IsNullOrWhiteSpace(source.Detail) ? "" : " · " + source.Detail)}", TextWrapping = TextWrapping.Wrap });
                foreach (var criterion in result.Criteria) _reviewResults.Children.Add(new TextBlock { Text = "• " + criterion, TextWrapping = TextWrapping.Wrap });
                for (var i = 0; i < result.Remarks.Count; i++)
                {
                    var index = i;
                    var remark = result.Remarks[i];
                    var kind = remark.Kind switch { RemarkKind.Fix => "À corriger", RemarkKind.Improve => "À améliorer", _ => "Réussi" };
                    var resolved = review.Stored.Resolved.Contains(i);
                    var box = new StackPanel { Spacing = 2 };
                    box.Children.Add(new TextBlock { Text = $"{kind} · {remark.Where}{(remark.Uncertain ? " · incertain" : "")}{(resolved ? " · indiqué comme corrigé" : "")}", FontWeight = FontWeight.SemiBold });
                    if (!string.IsNullOrWhiteSpace(remark.Quote)) box.Children.Add(new TextBlock { Text = "« " + remark.Quote + " »", TextWrapping = TextWrapping.Wrap });
                    box.Children.Add(new TextBlock { Text = remark.Why, TextWrapping = TextWrapping.Wrap });
                    if (!string.IsNullOrWhiteSpace(remark.Hint)) box.Children.Add(new TextBlock { Text = "Piste : " + remark.Hint, TextWrapping = TextWrapping.Wrap });
                    if (remark.Kind != RemarkKind.Good)
                    {
                        var toggle = new CheckBox { Content = "J’ai corrigé", IsChecked = resolved };
                        toggle.PropertyChanged += async (_, change) =>
                        {
                            if (change.Property == ToggleButton.IsCheckedProperty)
                                await HandleAsync(new JacobCommand.Resolve(selected.Item.Id, index, toggle.IsChecked == true));
                        };
                        box.Children.Add(toggle);
                    }
                    _reviewResults.Children.Add(new Border { Padding = new Thickness(8), BorderThickness = new Thickness(1), BorderBrush = Brushes.Gray, Child = box });
                }
            }
            else if (review is { Message: { Length: > 0 } message }) _reviewResults.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
            if (CanSubmitAnyway(selected.Item.Id, review, selected.Status))
            {
                _submitAnyway.IsEnabled = !_busy && !engine.ChatBusy;
                _reviewResults.Children.Add(_submitAnyway);
            }
        }
        var selectedHomeworkId = engine.SelectedId;
        var shouldScrollTranscript = ShouldScrollTranscript(selectedHomeworkId, _lastTranscriptHomeworkId,
            _transcriptViewer.Extent.Height, _transcriptViewer.Offset.Y, _transcriptViewer.Viewport.Height);
        _transcript.Text = FormatTranscript(engine.ChatOf(selectedHomeworkId ?? ""));
        _lastTranscriptHomeworkId = selectedHomeworkId;
        if (shouldScrollTranscript)
            Dispatcher.UIThread.Post(() => _transcriptViewer.Offset = new Vector(
                _transcriptViewer.Offset.X,
                Math.Max(0, _transcriptViewer.Extent.Height - _transcriptViewer.Viewport.Height)));
        _status.Text = view.Error ?? (view.ReadAt is { } at ? $"Liste lue à {at.ToLocalTime():HH:mm}." : "Aucune liste en cache. Actualise après avoir configuré ÉcoleDirecte.");
    }

    private static string Status(HomeworkStatus value) => value switch { HomeworkStatus.Doing => "en cours", HomeworkStatus.Done => "fait", HomeworkStatus.Postponed => "reporté", _ => "à faire" };

    private async Task ToggleFocusTimerAsync()
    {
        if (_runtime.Engine.SelectedId is not { } id) return;
        var report = _focusTimer.Toggle(id, _runtime.FocusMinutes);
        if (_focusTimer.IsRunning) _focusTimerTicker.Start();
        else _focusTimerTicker.Stop();
        await ReportFocusAsync(report);
        RenderFocusTimer(_runtime.Engine.SelectedId);
    }

    private async Task ResetFocusTimerAsync()
    {
        var report = _focusTimer.Reset();
        _focusTimerTicker.Stop();
        await ReportFocusAsync(report);
        RenderFocusTimer(_runtime.Engine.SelectedId);
    }

    private async Task TickFocusTimerAsync()
    {
        var report = _focusTimer.Tick();
        if (!_focusTimer.IsRunning) _focusTimerTicker.Stop();
        await ReportFocusAsync(report);
        RenderFocusTimer(_runtime.Engine.SelectedId);
    }

    private async Task ReportFocusAsync(LinuxJacobFocusTimer.FocusReport? report)
    {
        if (report is null) return;
        try { await _runtime.Engine.HandleAsync(new JacobCommand.Focus(report.HomeworkId, report.Seconds)); }
        catch (Exception ex)
        {
            LinuxDiagnosticLog.RecordFault("session", ex);
            _status.Text = "Impossible d’enregistrer le temps de concentration : " + ex.Message;
        }
    }

    private void RenderFocusTimer(string? selectedId)
    {
        _focusTimerRow.IsVisible = !string.IsNullOrWhiteSpace(selectedId);
        _focusTimerText.Text = LinuxJacobFocusTimer.Format(_focusTimer.RemainingFor(selectedId, _runtime.FocusMinutes));
        _focusTimerToggle.Content = _focusTimer.IsRunningFor(selectedId) ? "Pause" : $"Minuteur {_runtime.FocusMinutes} min";
        _focusTimerToggle.IsEnabled = !string.IsNullOrWhiteSpace(selectedId);
        _focusTimerReset.IsVisible = _focusTimer.CanResetFor(selectedId);
    }

    internal static JacobCommand? BlockedCommand(string? selectedId, bool blockedSent) =>
        string.IsNullOrWhiteSpace(selectedId) || blockedSent ? null : new JacobCommand.Blocked(selectedId);

    internal static JacobCommand? MoveCommand(string? homeworkId, int direction) =>
        string.IsNullOrWhiteSpace(homeworkId) || direction is not (-1 or 1)
            ? null
            : new JacobCommand.Move(homeworkId, direction);

    internal static JacobCommand? StatusCommand(string? homeworkId, HomeworkStatus status) =>
        string.IsNullOrWhiteSpace(homeworkId) ? null : new JacobCommand.SetStatus(homeworkId, status);

    internal static IReadOnlyList<string> JournalLines(IEnumerable<JournalEntry> journal) =>
        journal.Select(entry => $"{entry.At.ToLocalTime():g} · {entry.Text}").ToArray();

    internal static IReadOnlyList<string> AttachmentNames(IEnumerable<HomeworkAttachment> attachments) =>
        attachments.Select(attachment => attachment.Name).ToArray();

    internal static string OnlineSubmissionNote(bool submitOnline) =>
        submitOnline ? " Ce devoir se rend en ligne, là-bas." : "";

    internal static string RemoteDoneNote(HomeworkStatus status, bool remoteDone) =>
        status == HomeworkStatus.Done && remoteDone ? " (aussi dans EcoleDirecte)" : "";

    internal static string HomeworkMeta(int minutes, string? examLabel) =>
        $"Durée estimée : {DurationEstimator.Format(minutes)}{(string.IsNullOrWhiteSpace(examLabel) ? "" : " · " + examLabel)}";

    internal static string HomeworkTextOrAttachmentHint(string? text) =>
        string.IsNullOrEmpty(text) ? "(pas de texte : voir les pièces jointes sur EcoleDirecte)" : text;

    internal static string? HomeworkListFlag(ReviewUi? review, HomeworkStatus status, string? examLabel)
    {
        if (review?.State == "running") return "relecture…";

        var stored = review?.Stored;
        if (status != HomeworkStatus.Done && review?.State == "result" && stored?.Result is { } result)
        {
            var fixes = result.Count(RemarkKind.Fix, stored.Resolved);
            return fixes > 0 ? $"{fixes} à corriger" : "presque prêt";
        }

        return string.IsNullOrWhiteSpace(examLabel) ? null : examLabel;
    }

    internal static bool CanFinishHomework(HomeworkStatus? status, bool busy, bool chatBusy) =>
        status.HasValue && status.Value != HomeworkStatus.Done && !busy && !chatBusy;

    internal static string FormatTranscript(IEnumerable<JacobChatMessage> messages)
    {
        var formatted = messages.Select(message => $"{(message.Me ? "Toi" : message.Tag ?? "Jacob")} : {message.Text}").ToArray();
        return formatted.Length > 0
            ? string.Join("\n\n", formatted)
            : "Dis-moi où tu bloques, ou choisis une aide en bas. Je t'aide à le faire toi-même.";
    }

    internal static bool ShouldScrollTranscript(string? selectedId, string? lastSelectedId, double extentHeight, double offsetY, double viewportHeight) =>
        selectedId != lastSelectedId || extentHeight - offsetY - viewportHeight < 80;

    internal static JacobCommand? LadderCommand(string? selectedId, int level, bool tried) =>
        string.IsNullOrWhiteSpace(selectedId) || !JacobLadder.CanRequest(level, tried)
            ? null
            : new JacobCommand.Ladder(selectedId, level);

    internal static JacobCommand? TriedCommand(string? selectedId, bool value) =>
        string.IsNullOrWhiteSpace(selectedId) ? null : new JacobCommand.Tried(selectedId, value);

    internal static bool ShowTriedConfirmation(string? selectedId, bool tried) =>
        !string.IsNullOrWhiteSpace(selectedId) && !tried;

    internal static bool ShowProgressiveHelp(string? selectedId) =>
        !string.IsNullOrWhiteSpace(selectedId);

    internal static JacobCommand? StepAddCommand(string? selectedId, string? label)
    {
        var normalizedLabel = label?.Trim();
        return string.IsNullOrWhiteSpace(selectedId) || normalizedLabel is not { Length: >= 3 and <= MaxStepLabelLength }
            ? null
            : new JacobCommand.StepAdd(selectedId, normalizedLabel, 10);
    }

    internal static JacobCommand? StepRemoveCommand(string? selectedId, int index) =>
        string.IsNullOrWhiteSpace(selectedId) || index < 0 ? null : new JacobCommand.StepRemove(selectedId, index);

    internal static JacobCommand? StepRenameCommand(string? selectedId, int index, string? label)
    {
        var normalizedLabel = label?.Trim();
        return string.IsNullOrWhiteSpace(selectedId) || index < 0
            || normalizedLabel is not { Length: >= 3 and <= MaxStepLabelLength }
            ? null
            : new JacobCommand.StepRename(selectedId, index, normalizedLabel);
    }

    internal static JacobCommand? SubmitAnywayCommand(string? selectedId) =>
        string.IsNullOrWhiteSpace(selectedId) ? null : new JacobCommand.SubmitAnyway(selectedId);

    internal static bool CanSubmitAnyway(string? selectedId, ReviewUi? review, HomeworkStatus status) =>
        !string.IsNullOrWhiteSpace(selectedId)
        && review is not null
        && review.State != "running"
        && status != HomeworkStatus.Done;

    public void Dispose()
    {
        _focusTimerTicker.Stop();
        _runtime.Dispose();
    }
}
