using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using NemoPc.Core.Ai;

namespace NemoLinux;

/// <summary>
/// Le mode « /teste-moi » de Phiby : un petit contrôle QCM généré par le fournisseur actif, corrigé dans le panneau.
/// Les questions libres et numériques du modèle Windows ne sont pas encore exposées ici; seules les QCM sont lues.
/// </summary>
internal sealed class LinuxPhibyTestPanel : StackPanel
{
    private const string SystemPrompt =
        "Tu es un professeur de lycée qui prépare un contrôle de révision. Respecte strictement le format JSON demandé, " +
        "sans texte autour. Chaque question doit être une QCM avec une seule bonne réponse et trois distracteurs plausibles.";

    private readonly Func<ILlmClient> _client;
    private readonly Func<ModelEffort> _choice;
    private readonly Func<string?> _subject;
    private readonly Func<string> _historyPath;

    private readonly ComboBox _minutes = LinuxAccessibility.Name(
        new ComboBox { ItemsSource = new[] { 5, 10, 15, 20, 30 }, SelectedIndex = 1, Width = 110 }, "Durée du test");
    private readonly ComboBox _count = LinuxAccessibility.Name(
        new ComboBox { ItemsSource = new[] { 5, 8, 10, 15 }, SelectedIndex = 1, Width = 110 }, "Nombre de questions");
    private readonly ComboBox _level = LinuxAccessibility.Name(
        new ComboBox { ItemsSource = new[] { "facile", "contrôle", "difficile" }, SelectedIndex = 1, Width = 140 }, "Niveau du test");
    private readonly TextBox _topic = LinuxAccessibility.Name(
        new TextBox { PlaceholderText = "Thèmes à réviser (facultatif)", MaxLength = TestSpec.MaxTopic }, "Thèmes du test");
    private readonly Button _start = new() { Content = "Créer le test" };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };

    private readonly StackPanel _setup = new() { Spacing = 6 };
    private readonly StackPanel _runHost = new() { Spacing = 8, IsVisible = false };
    private readonly StackPanel _questionHost = new() { Spacing = 6 };
    private readonly StackPanel _resultHost = new() { Spacing = 8, IsVisible = false };
    private readonly TextBlock _progress = new() { FontWeight = FontWeight.SemiBold };
    private readonly TextBlock _timer = new() { FontWeight = FontWeight.SemiBold };
    private readonly TextBlock _feedback = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _hintText = new() { TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly CheckBox _sure = new() { Content = "Je suis sûr de ma réponse" };
    private readonly Button _hint = new() { Content = "Indice" };
    private readonly Button _validate = new() { Content = "Valider" };
    private readonly Button _next = new() { Content = "Question suivante", IsVisible = false };
    private readonly Button _newTest = new() { Content = "Nouveau test" };
    private readonly TextBlock _resultText = new() { TextWrapping = TextWrapping.Wrap };
    private readonly DispatcherTimer _ticker = new() { Interval = TimeSpan.FromSeconds(1) };

    private readonly List<RadioButton> _radios = [];
    private LinuxPhibyTestRun? _run;
    private int _remainingSeconds;
    private int _elapsedSeconds;
    private int _hintNumber;
    private bool _busy;

    public event Action<string>? StatusChanged;
    public event Action<bool>? BusyChanged;

    public LinuxPhibyTestPanel(Func<ILlmClient> client, Func<ModelEffort> choice, Func<string?> subject, Func<string> historyPath)
    {
        _client = client;
        _choice = choice;
        _subject = subject;
        _historyPath = historyPath;
        Spacing = 8;

        var options = new WrapPanel { Orientation = Orientation.Horizontal };
        options.Children.Add(new TextBlock { Text = "Durée", Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
        options.Children.Add(_minutes);
        options.Children.Add(new TextBlock { Text = "Questions", Margin = new Thickness(12, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
        options.Children.Add(_count);
        options.Children.Add(new TextBlock { Text = "Niveau", Margin = new Thickness(12, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
        options.Children.Add(_level);
        _setup.Children.Add(options);
        _setup.Children.Add(_topic);
        _setup.Children.Add(_start);
        _setup.Children.Add(_status);
        Children.Add(_setup);

        _runHost.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 16,
            Children = { _progress, _timer }
        });
        _runHost.Children.Add(_questionHost);
        _runHost.Children.Add(_sure);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _hint, _validate, _next } };
        _runHost.Children.Add(actions);
        _runHost.Children.Add(_hintText);
        _runHost.Children.Add(_feedback);
        Children.Add(_runHost);

        _resultHost.Children.Add(_resultText);
        _resultHost.Children.Add(_newTest);
        Children.Add(_resultHost);

        _start.Click += async (_, _) => await StartAsync();
        _validate.Click += (_, _) => Validate();
        _next.Click += (_, _) => Next();
        _hint.Click += async (_, _) => await RequestHintAsync();
        _newTest.Click += (_, _) => ShowSetup();
        _ticker.Tick += (_, _) => Tick();
    }

    public bool IsBusy => _busy;
    public bool IsRunning => _run is not null;

    public static string HistoryPath(string? dataHome = null)
    {
        var root = string.IsNullOrWhiteSpace(dataHome)
            ? Environment.GetEnvironmentVariable("XDG_DATA_HOME")
            : dataHome;
        if (string.IsNullOrWhiteSpace(root))
            root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        return Path.Combine(root, "nemo-linux", "tests.json");
    }

    public static int NormalizeMinutes(object? value) => value is int minutes ? Math.Clamp(minutes, 5, 30) : 10;

    public static int NormalizeQuestionCount(object? value) => value is int count ? Math.Clamp(count, 5, TestSpec.MaxQuestions) : 8;

    public static string NormalizeLevel(object? value) => value is string level && level is "facile" or "difficile" ? level : "contrôle";

    public async Task StartAsync(string? topic = null)
    {
        if (_busy) return;
        if (_run is not null) return;
        var spec = new TestSpec(
            Minutes: NormalizeMinutes(_minutes.SelectedItem),
            Questions: NormalizeQuestionCount(_count.SelectedItem),
            Form: TestForm.Qcm,
            Level: NormalizeLevel(_level.SelectedItem),
            Hints: true,
            Topic: (topic ?? _topic.Text ?? "").Trim());
        if (spec.Topic.Length > TestSpec.MaxTopic) spec = spec with { Topic = spec.Topic[..TestSpec.MaxTopic] };

        _busy = true;
        BusyChanged?.Invoke(true);
        _start.IsEnabled = false;
        _status.Text = "Phiby prépare le test…";
        StatusChanged?.Invoke(_status.Text);
        try
        {
            var reply = new StringBuilder();
            using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var chat = new PhibyChat([]);
            await chat.AskAsync(_client(), _choice(), SystemPrompt,
                PhibyTestPrompt.Build(spec, _subject(), hasContext: false), evt =>
                {
                    if (evt is AgentText delta) reply.Append(delta.Text);
                }, cts.Token);

            var (title, questions) = PhibyTestPrompt.Parse(reply.ToString());
            var qcm = questions.Where(question => question.Kind == "qcm").ToList();
            if (qcm.Count == 0)
            {
                _status.Text = "Phiby n’a pas renvoyé de questions QCM valides. Réessaie dans un instant.";
                StatusChanged?.Invoke(_status.Text);
                return;
            }

            _run = new LinuxPhibyTestRun(string.IsNullOrWhiteSpace(title) ? "Test" : title, spec, qcm);
            _remainingSeconds = spec.Minutes * 60;
            _elapsedSeconds = 0;
            _hintNumber = 0;
            _status.Text = "";
            _setup.IsVisible = false;
            _resultHost.IsVisible = false;
            _runHost.IsVisible = true;
            RenderQuestion();
            _ticker.Start();
        }
        catch (OperationCanceledException)
        {
            _status.Text = "La création du test a été interrompue.";
            StatusChanged?.Invoke(_status.Text);
        }
        catch (Exception ex)
        {
            LinuxDiagnosticLog.RecordFault("assistant", ex);
            _status.Text = "Impossible de créer le test : " + ex.Message;
            StatusChanged?.Invoke(_status.Text);
        }
        finally
        {
            _busy = false;
            _start.IsEnabled = true;
            BusyChanged?.Invoke(false);
        }
    }

    private void RenderQuestion()
    {
        if (_run is null) return;
        var question = _run.CurrentQuestion;
        _questionHost.Children.Clear();
        _radios.Clear();
        _hintText.IsVisible = false;
        _hintText.Text = "";
        _feedback.Text = "";
        _progress.Text = $"Question {_run.CurrentIndex + 1} / {_run.Questions.Count}";
        UpdateTimerText();
        _questionHost.Children.Add(new TextBlock { Text = question.Prompt, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        foreach (var data in question.Data)
            _questionHost.Children.Add(new TextBlock { Text = data, TextWrapping = TextWrapping.Wrap });

        var group = "phiby-test-" + _run.CurrentIndex;
        for (var index = 0; index < question.Choices.Count; index++)
        {
            var radio = new RadioButton
            {
                Content = question.Choices[index],
                GroupName = group,
                Tag = index,
                IsEnabled = !_run.CurrentAnswered,
                IsChecked = _run.CurrentAnswered && _run.CurrentAnswer?.Choice == index
            };
            _radios.Add(radio);
            _questionHost.Children.Add(radio);
        }

        _sure.IsChecked = false;
        _sure.IsEnabled = !_run.CurrentAnswered;
        _hint.IsVisible = _run.CanRequestHint;
        _hint.IsEnabled = _run.CanRequestHint && !_busy;
        _validate.IsVisible = !_run.CurrentAnswered;
        _validate.IsEnabled = !_run.CurrentAnswered && !_busy;
        _next.IsVisible = _run.CurrentAnswered;
        _next.IsEnabled = _run.CurrentAnswered && !_busy;
        if (_run.CurrentAnswer is { } answer) ShowVerdict(answer);
    }

    private void Validate()
    {
        if (_run is null || _run.CurrentAnswered || _busy) return;
        var selected = _radios.FirstOrDefault(radio => radio.IsChecked == true);
        if (selected?.Tag is not int choice)
        {
            _feedback.Text = "Choisis une réponse avant de valider.";
            return;
        }

        var answer = _run.Submit(choice, _sure.IsChecked == true);
        ShowVerdict(answer);
        foreach (var radio in _radios) radio.IsEnabled = false;
        _sure.IsEnabled = false;
        _hint.IsVisible = false;
        _validate.IsVisible = false;
        _next.IsVisible = true;
        _next.IsEnabled = true;
    }

    private void ShowVerdict(LinuxPhibyTestAnswer answer)
    {
        var prefix = answer.Correct ? "Juste." : $"Faux. La bonne réponse était : {answer.Expected}.";
        _feedback.Text = prefix + (string.IsNullOrWhiteSpace(answer.Explanation) ? "" : " " + answer.Explanation);
    }

    private void Next()
    {
        if (_run is null || _busy) return;
        if (_run.Advance()) RenderQuestion();
        else Finish(timeUp: false);
    }

    private async Task RequestHintAsync()
    {
        if (_run is null || _busy || !_run.CanRequestHint) return;
        _busy = true;
        BusyChanged?.Invoke(true);
        _hint.IsEnabled = false;
        _validate.IsEnabled = false;
        try
        {
            _run.RecordHint();
            _hintNumber++;
            var reply = new StringBuilder();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            var chat = new PhibyChat([]);
            await chat.AskAsync(_client(), _choice(), "Tu es un professeur bienveillant qui donne un indice, jamais la réponse.",
                PhibyTestPrompt.Hint(_run.CurrentQuestion, _hintNumber), evt =>
                {
                    if (evt is AgentText delta) reply.Append(delta.Text);
                }, cts.Token);
            _hintText.Text = reply.ToString().Trim();
            _hintText.IsVisible = _hintText.Text.Length > 0;
        }
        catch (OperationCanceledException)
        {
            _hintText.Text = "L’indice n’est pas arrivé à temps.";
            _hintText.IsVisible = true;
        }
        catch (Exception ex)
        {
            LinuxDiagnosticLog.RecordFault("assistant", ex);
            _hintText.Text = "Impossible d’obtenir un indice : " + ex.Message;
            _hintText.IsVisible = true;
        }
        finally
        {
            _busy = false;
            _hint.IsEnabled = _run.CanRequestHint;
            _validate.IsEnabled = !_run.CurrentAnswered;
            BusyChanged?.Invoke(false);
        }
    }

    private void Tick()
    {
        if (_run is null) return;
        _elapsedSeconds++;
        _remainingSeconds = Math.Max(0, _remainingSeconds - 1);
        UpdateTimerText();
        if (_remainingSeconds == 0) Finish(timeUp: true);
    }

    private void UpdateTimerText() => _timer.Text = "Temps : " + LinuxJacobFocusTimer.Format(_remainingSeconds);

    private void Finish(bool timeUp)
    {
        if (_run is null) return;
        _ticker.Stop();
        var result = _run.Finish(timeUp);
        _run = null;
        _runHost.IsVisible = false;
        _resultHost.IsVisible = true;
        _setup.IsVisible = true;
        _resultText.Text = BuildSummary(result);
        StatusChanged?.Invoke("Test terminé.");
        SaveHistory(result);
    }

    private static string BuildSummary(LinuxPhibyTestResult result)
    {
        var lines = new List<string>
        {
            result.TimeUp ? $"Temps écoulé — {result.Title}" : result.Title,
            $"{result.Correct} bonne(s) réponse(s) sur {result.Total} · {result.Points:0.#} point(s) · meilleure série {result.BestStreak} · {result.Hints} indice(s)."
        };
        foreach (var question in result.Questions.Where(question => !question.Answered || question.Answer?.Correct != true))
        {
            var number = result.Questions.ToList().IndexOf(question) + 1;
            var given = question.Answer is null ? "sans réponse" : question.Question.Choices[question.Answer.Choice];
            lines.Add($"{number}. {question.Question.Prompt} — ta réponse : {given} ; attendu : {question.Question.Choices[question.Question.CorrectIndex]}.");
        }
        return string.Join("\n", lines);
    }

    private void SaveHistory(LinuxPhibyTestResult result)
    {
        try
        {
            var report = new TestReport(DateTimeOffset.Now, result.Title, _subject() ?? TestHistory.NoSubject,
                result.Total, result.Correct, result.Points, result.Hints, result.BestStreak, _elapsedSeconds,
                result.Questions.Select((entry, index) => new TestReportItem(
                    index + 1,
                    entry.Question.Kind,
                    entry.Question.Prompt,
                    entry.Question.Data,
                    entry.Answer is null ? "" : entry.Question.Choices[entry.Answer.Choice],
                    entry.Question.Choices[entry.Question.CorrectIndex],
                    entry.Answered,
                    entry.Answer?.Correct == true,
                    "",
                    entry.Question.Explanation)).ToList());
            new TestHistory(_historyPath()).Add(report);
        }
        catch (Exception ex)
        {
            LinuxDiagnosticLog.RecordFault("file", ex);
        }
    }

    private void ShowSetup()
    {
        _ticker.Stop();
        _run = null;
        _runHost.IsVisible = false;
        _resultHost.IsVisible = false;
        _setup.IsVisible = true;
        _status.Text = "";
    }
}
