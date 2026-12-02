using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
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
    private readonly TextBlock _detail = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _transcript = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _question = new() { AcceptsReturn = true, MinHeight = 60, TextWrapping = TextWrapping.Wrap, PlaceholderText = "Demande un indice ou explique où tu bloques…" };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button _plan = new() { Content = "Préparer un plan" };
    private readonly Button _send = new() { Content = "Demander à Jacob" };
    private bool _busy;

    public LinuxJacobPanel(AppConfig config)
    {
        _runtime = new LinuxJacobRuntime(config);
        Spacing = 10;
        Children.Add(new TextBlock { Text = "Jacob · devoirs", FontSize = 20, FontWeight = FontWeight.SemiBold });
        Children.Add(new TextBlock { Text = "Jacob lit les devoirs Nemo et garde ici leur avancement local. Il réutilise la clé Gemini ou Claude de Phiby. L’écran et les fichiers de ton ordinateur ne sont pas accessibles.", TextWrapping = TextWrapping.Wrap });
        var refresh = new Button { Content = "Actualiser les devoirs" };
        refresh.Click += async (_, _) => await RefreshAsync();
        Children.Add(refresh);
        Children.Add(_status);
        Children.Add(_tasks);
        Children.Add(_detail);
        _plan.Click += async (_, _) => await HandleAsync(new JacobCommand.PlanAsk(_runtime.Engine.SelectedId ?? ""));
        _send.Click += async (_, _) => await SendAsync();
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.Add(_plan);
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
        Children.Add(new ScrollViewer { Content = _transcript, Height = 180 });
        Children.Add(_question);
        actions.Children.Add(_send);
        _runtime.Engine.Changed += Render;
        _runtime.Engine.ChatChanged += _ => Dispatcher.UIThread.Post(Render);
        _runtime.StatusChanged += value => Dispatcher.UIThread.Post(() => _status.Text = value);
    }

    private async Task RefreshAsync()
    {
        _status.Text = "Lecture des devoirs depuis Nemo…";
        await _runtime.RefreshAsync(true);
        Render();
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

    private void Render()
    {
        if (!Dispatcher.UIThread.CheckAccess()) { Dispatcher.UIThread.Post(Render); return; }
        var engine = _runtime.Engine;
        var view = engine.View();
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
        var selected = view.Entries.FirstOrDefault(e => e.Item.Id == engine.SelectedId);
        _detail.Text = selected is null ? "Aucun devoir affiché. Actualise la liste après avoir connecté ÉcoleDirecte dans le panneau correspondant." :
            $"{selected.Item.Subject} — {selected.Item.Title}\nÀ rendre : {HomeworkViews.DueText(selected.Item.Due, DateOnly.FromDateTime(DateTime.Now))}\n{selected.Item.Text}\nÉtat Nemo local : {Status(selected.Status)}. {JacobEngine.LocalDoneNote}";
        _steps.Children.Clear();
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
        }
        _transcript.Text = string.Join("\n\n", engine.ChatOf(engine.SelectedId ?? "").Select(m => $"{(m.Me ? "Toi" : m.Tag ?? "Jacob")} : {m.Text}"));
        _status.Text = view.Error ?? (view.ReadAt is { } at ? $"Liste lue à {at.ToLocalTime():HH:mm}." : "Aucune liste en cache. Actualise après avoir configuré ÉcoleDirecte.");
    }

    private static string Status(HomeworkStatus value) => value switch { HomeworkStatus.Doing => "en cours", HomeworkStatus.Done => "fait", HomeworkStatus.Postponed => "reporté", _ => "à faire" };

    public void Dispose() => _runtime.Dispose();
}
