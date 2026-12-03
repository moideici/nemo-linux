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
    private readonly LinuxJacobRuntime _runtime;
    private readonly StackPanel _tasks = new() { Spacing = 6 };
    private readonly StackPanel _taskActions = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
    private readonly StackPanel _steps = new() { Spacing = 4 };
    private readonly StackPanel _reviewResults = new() { Spacing = 6 };
    private readonly TextBlock _detail = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _transcript = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _reviewFileLabel = new() { Text = "Aucun fichier choisi pour la relecture." };
    private readonly TextBlock _courseFolderLabel = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBox _question = new() { AcceptsReturn = true, MinHeight = 60, TextWrapping = TextWrapping.Wrap, PlaceholderText = "Demande un indice ou explique où tu bloques…" };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ComboBox _assistantChoice = new() { Width = 260 };
    private readonly Button _openSiteAssistant = new() { Content = "Ouvrir Claude / ChatGPT", IsVisible = false };
    private readonly Button _forgetSiteAccount = new() { Content = "Oublier les sessions site", IsVisible = false };
    private readonly Button _plan = new() { Content = "Préparer un plan" };
    private readonly Button _finish = new() { Content = "J’ai fini" };
    private readonly Button _chooseReviewFile = new() { Content = "Choisir un fichier à relire" };
    private readonly Button _clearReviewFile = new() { Content = "Oublier le fichier" };
    private readonly Button _review = new() { Content = "Faire relire par Jacob", IsEnabled = false };
    private readonly CheckBox _allowScreenReview = new() { Content = "Autoriser l’écran pour le chat et les relectures" };
    private readonly CheckBox _allowClipboard = new() { Content = "Autoriser le presse-papiers dans le chat Jacob" };
    private readonly CheckBox _allowFolder = new() { Content = "Autoriser la lecture du dossier choisi dans le chat Jacob" };
    private readonly CheckBox _autoReview = new() { Content = "Relire automatiquement quand je marque un devoir comme fini (Phiby utilise seulement les sources autorisées)" };
    private readonly Button _chooseFolder = new() { Content = "Choisir le dossier de cours" };
    private readonly Button _clearFolder = new() { Content = "Oublier le dossier", IsEnabled = false };
    private readonly Button _send = new() { Content = "Demander à Jacob" };
    private readonly Button _stopChat = new() { Content = "Arrêter Jacob", IsVisible = false };
    private bool _busy;

    public LinuxJacobPanel(AppConfig config)
    {
        _runtime = new LinuxJacobRuntime(config);
        Spacing = 10;
        Children.Add(new TextBlock { Text = "Jacob · devoirs", FontSize = 20, FontWeight = FontWeight.SemiBold });
        Children.Add(new TextBlock { Text = "Jacob lit les devoirs Nemo et garde ici leur avancement local. Choisis le fournisseur actif de Phiby ou un site Claude/ChatGPT. Le site s’ouvre dans une fenêtre Nemo visible; Jacob n’approuve aucune demande d’accès à ta place.", TextWrapping = TextWrapping.Wrap });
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
        Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _chooseReviewFile, _clearReviewFile, _review } });
        Children.Add(_reviewFileLabel);
        Children.Add(_allowScreenReview);
        Children.Add(_allowClipboard);
        Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _chooseFolder, _clearFolder } });
        Children.Add(_courseFolderLabel);
        Children.Add(_allowFolder);
        var refresh = new Button { Content = "Actualiser les devoirs" };
        refresh.Click += async (_, _) => await RefreshAsync();
        Children.Add(refresh);
        Children.Add(_status);
        Children.Add(_tasks);
        Children.Add(_detail);
        _plan.Click += async (_, _) => await HandleAsync(new JacobCommand.PlanAsk(_runtime.Engine.SelectedId ?? ""));
        _finish.Click += async (_, _) =>
        {
            if (_runtime.Engine.SelectedId is { } id) await HandleAsync(new JacobCommand.Finish(id));
        };
        _send.Click += async (_, _) => await SendAsync();
        _stopChat.Click += async (_, _) => await _runtime.Engine.HandleAsync(new JacobCommand.Stop());
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.Add(_plan);
        actions.Children.Add(_finish);
        foreach (var (label, status) in new[]
        {
            ("En cours", HomeworkStatus.Doing), ("Fait (local)", HomeworkStatus.Done), ("Reporter", HomeworkStatus.Postponed)
        })
        {
            var button = new Button { Content = label };
            button.Click += async (_, _) =>
            {
                if (_runtime.Engine.SelectedId is { } id) await HandleAsync(new JacobCommand.SetStatus(id, status));
            };
            _taskActions.Children.Add(button);
        }
        Children.Add(actions);
        Children.Add(_taskActions);
        Children.Add(new TextBlock { Text = "Étapes", FontWeight = FontWeight.SemiBold });
        Children.Add(_steps);
        Children.Add(new TextBlock { Text = "Relecture", FontWeight = FontWeight.SemiBold });
        Children.Add(_reviewResults);
        Children.Add(new ScrollViewer { Content = _transcript, Height = 180 });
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
        catch (Exception ex) { _status.Text = "Impossible de choisir le fichier : " + ex.Message; }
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
        catch (Exception ex) { _status.Text = "Impossible de choisir le dossier : " + ex.Message; }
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
        _busy = true;
        _plan.IsEnabled = _send.IsEnabled = false;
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
        _stopChat.IsVisible = engine.ChatBusy;
        _stopChat.IsEnabled = engine.ChatBusy;
        _send.IsEnabled = !_busy && !engine.ChatBusy;
        _finish.IsEnabled = selected is not null && !_busy && !engine.ChatBusy;
        _tasks.Children.Clear();
        foreach (var group in view.Entries.GroupBy(e => e.Group))
        {
            _tasks.Children.Add(new TextBlock { Text = HomeworkGroups.Label(group.Key), FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 0) });
            foreach (var entry in group)
            {
                var button = new Button { Content = $"{entry.Item.Subject} · {entry.Item.Title} — {entry.Item.Due?.ToString("d MMM") ?? "sans date"} · {entry.Minutes} min · {Status(entry.Status)}", HorizontalContentAlignment = HorizontalAlignment.Left };
                button.Click += async (_, _) => await HandleAsync(new JacobCommand.Select(entry.Item.Id));
                _tasks.Children.Add(button);
            }
        }
        _detail.Text = selected is null ? "Aucun devoir affiché. Actualise la liste après avoir connecté ÉcoleDirecte dans le panneau correspondant." :
            $"{selected.Item.Subject} — {selected.Item.Title}\nÀ rendre : {HomeworkViews.DueText(selected.Item.Due, DateOnly.FromDateTime(DateTime.Now))}\n{selected.Item.Text}\nÉtat Nemo local : {Status(selected.Status)}. {JacobEngine.LocalDoneNote}";
        _steps.Children.Clear();
        _reviewResults.Children.Clear();
        var reviewBusy = view.Entries.Any(e => engine.ReviewRunning(e.Item.Id));
        _chooseReviewFile.IsEnabled = _clearReviewFile.IsEnabled = !reviewBusy && !_busy;
        _allowScreenReview.IsEnabled = _allowClipboard.IsEnabled = !reviewBusy && !_busy;
        _chooseFolder.IsEnabled = _clearFolder.IsEnabled = _allowFolder.IsEnabled = !reviewBusy && !_busy;
        _allowScreenReview.IsChecked = _runtime.ScreenReviewAllowed;
        _allowClipboard.IsChecked = _runtime.ClipboardAllowed;
        _allowFolder.IsChecked = _runtime.FolderAllowed;
        _courseFolderLabel.Text = _runtime.CourseFolder is { } folder ? $"Dossier disponible : {folder}" : "Aucun dossier de cours choisi.";
        _review.IsEnabled = selected is not null && (_runtime.ReviewFileName is not null || _runtime.ScreenReviewAllowed) && !_busy && !engine.ReviewRunning(selected.Item.Id);
        _reviewFileLabel.Text = _runtime.ReviewFileName is { } name ? $"Fichier choisi : {name}" : "Aucun fichier choisi pour la relecture.";
        if (selected is not null)
        {
            for (var i = 0; i < selected.State.Steps.Count; i++)
            {
                var index = i;
                var step = selected.State.Steps[i];
                var button = new Button { Content = $"{(step.Done ? "☑" : "☐")} {step.Label} · {step.Minutes} min", HorizontalContentAlignment = HorizontalAlignment.Left };
                button.Click += async (_, _) => await HandleAsync(new JacobCommand.StepToggle(selected.Item.Id, index));
                _steps.Children.Add(button);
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
        }
        _transcript.Text = string.Join("\n\n", engine.ChatOf(engine.SelectedId ?? "").Select(m => $"{(m.Me ? "Toi" : m.Tag ?? "Jacob")} : {m.Text}"));
        _status.Text = view.Error ?? (view.ReadAt is { } at ? $"Liste lue à {at.ToLocalTime():HH:mm}." : "Aucune liste en cache. Actualise après avoir configuré ÉcoleDirecte.");
    }

    private static string Status(HomeworkStatus value) => value switch { HomeworkStatus.Doing => "en cours", HomeworkStatus.Done => "fait", HomeworkStatus.Postponed => "reporté", _ => "à faire" };

    public void Dispose() => _runtime.Dispose();
}
