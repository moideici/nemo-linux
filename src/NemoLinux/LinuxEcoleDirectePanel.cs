using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using NemoPc.Core.EcoleDirecte;

namespace NemoLinux;

internal sealed class LinuxEcoleDirectePanel : StackPanel, IDisposable
{
    private readonly EdService _service;
    private readonly Action _ensureSecureStorage;
    private string? _feedback;

    public LinuxEcoleDirectePanel(EdService service, Action ensureSecureStorage)
    {
        _service = service;
        _ensureSecureStorage = ensureSecureStorage;
        Spacing = 10;
        _service.Changed += OnServiceChanged;
        Render();
    }

    private void OnServiceChanged() => Dispatcher.UIThread.Post(Render);

    private void Render()
    {
        Children.Clear();
        Children.Add(new TextBlock { Text = "ÉcoleDirecte", FontSize = 20, FontWeight = FontWeight.SemiBold });
        Children.Add(new TextBlock
        {
            Text = "Ce PC lit l'emploi du temps, les devoirs et les notes ÉcoleDirecte, puis envoie ces données au serveur Nemo. Ton identifiant et ton mot de passe restent chiffrés dans le trousseau Linux et ne sont jamais envoyés à Nemo. Réservé au compte administrateur Nemo. Nemo se présente sous son propre nom, lit au plus toutes les six heures et respecte les délais d'attente imposés après un refus. Si ÉcoleDirecte arrête l'accès ou demande une vérification, Nemo suspend la lecture et te le signale.",
            TextWrapping = TextWrapping.Wrap
        });

        EdView view;
        try { view = _service.View(); }
        catch (Exception ex)
        {
            LinuxDiagnosticLog.RecordFault("school", ex);
            Children.Add(new TextBlock { Text = "Trousseau indisponible : déverrouille le trousseau Secret Service puis relance Nemo. " + ex.Message, TextWrapping = TextWrapping.Wrap });
            return;
        }

        if (view.Busy)
        {
            Children.Add(new TextBlock { Text = "Lecture en cours chez ÉcoleDirecte, un appel à la fois…", TextWrapping = TextWrapping.Wrap });
            return;
        }

        if (view.HasAccount)
        {
            var last = view.State.LastSuccess is { } at ? "Dernière lecture réussie : " + EdSyncPolicy.Clock(at) + "." : "Aucune lecture réussie pour l'instant.";
            Children.Add(new TextBlock { Text = $"Compte : {view.Identifier}. {last}", TextWrapping = TextWrapping.Wrap });
            if (view.State.Message is { Length: > 0 } message)
                Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
            if (view.State.NextAllowed is { } next)
                Children.Add(new TextBlock { Text = "Prochain essai autorisé à partir du " + EdSyncPolicy.Clock(next) + ".", TextWrapping = TextWrapping.Wrap });
            if (view.PushProblem is { Length: > 0 } pushProblem)
                Children.Add(new TextBlock { Text = "Envoi au serveur Nemo en attente : " + pushProblem, TextWrapping = TextWrapping.Wrap });
        }

        if (_feedback is { Length: > 0 } feedback)
            Children.Add(new TextBlock { Text = feedback, TextWrapping = TextWrapping.Wrap });

        if (view.Question is { } question)
        {
            RenderQuestion(question);
            return;
        }

        if (!view.HasAccount || view.State.Halt is not null) RenderLogin(view.Identifier);
        if (!view.HasAccount) return;

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (view.State.Halt is null)
        {
            var read = new Button { Content = "Lire maintenant" };
            read.Click += async (_, _) =>
            {
                try { _feedback = await _service.ReadNowAsync(CancellationToken.None); }
                catch (Exception ex) { LinuxDiagnosticLog.RecordFault("school", ex); _feedback = "Lecture impossible : " + ex.Message; }
                Render();
            };
            actions.Children.Add(read);
        }
        var forget = new Button { Content = "Oublier le compte et ses données" };
        forget.Click += async (_, _) => await ForgetAsync();
        actions.Children.Add(forget);
        Children.Add(actions);
    }

    private void RenderLogin(string? knownIdentifier)
    {
        Children.Add(new TextBlock { Text = "Identifiant ÉcoleDirecte" });
        var identifier = LinuxAccessibility.Name(new TextBox { Text = knownIdentifier ?? "", PlaceholderText = "Identifiant", MinWidth = 280 }, "Identifiant ÉcoleDirecte");
        Children.Add(identifier);
        Children.Add(new TextBlock { Text = "Mot de passe ÉcoleDirecte" });
        var password = LinuxAccessibility.Name(new TextBox { PasswordChar = '●', PlaceholderText = "Mot de passe", MinWidth = 280 }, "Mot de passe ÉcoleDirecte");
        Children.Add(password);
        var connect = new Button { Content = "Se connecter et synchroniser" };
        connect.Click += async (_, _) =>
        {
            var secret = password.Text ?? "";
            password.Text = "";
            try
            {
                _ensureSecureStorage();
                _feedback = await _service.ConnectAsync(identifier.Text ?? "", secret, CancellationToken.None);
            }
            catch (Exception ex) { LinuxDiagnosticLog.RecordFault("school", ex); _feedback = "Connexion impossible : " + ex.Message; }
            Render();
        };
        Children.Add(connect);
    }

    private void RenderQuestion(EdQuestion question)
    {
        Children.Add(new TextBlock { Text = "ÉcoleDirecte demande cette question de sécurité : " + question.Question, TextWrapping = TextWrapping.Wrap });
        var answer = new Button { Content = "Répondre", IsEnabled = false };
        var selected = -1;
        for (var i = 0; i < question.Choices.Count; i++)
        {
            var index = i;
            var choice = new RadioButton { GroupName = "ecoledirecte-security", Content = question.Choices[i] };
            choice.PropertyChanged += (_, change) =>
            {
                if (change.Property == RadioButton.IsCheckedProperty && choice.IsChecked == true)
                {
                    selected = index;
                    answer.IsEnabled = true;
                }
            };
            Children.Add(choice);
        }
        answer.Click += async (_, _) =>
        {
            answer.IsEnabled = false;
            try { _feedback = await _service.AnswerAsync(selected, CancellationToken.None); }
            catch (Exception ex) { LinuxDiagnosticLog.RecordFault("school", ex); _feedback = "Réponse impossible : " + ex.Message; }
            Render();
        };
        Children.Add(answer);
        Children.Add(new TextBlock { Text = "Un seul essai est autorisé. Choisis toi-même la bonne réponse : Nemo ne la devine pas. En cas d'erreur, il faudra attendre ou reconnecter le compte selon la réponse d'ÉcoleDirecte.", TextWrapping = TextWrapping.Wrap });
    }

    private async Task ForgetAsync()
    {
        var owner = TopLevel.GetTopLevel(this) as Window;
        if (owner is null) return;
        var dialog = new Window
        {
            Title = "Oublier ÉcoleDirecte ?",
            Width = 440,
            Height = 190,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var content = new StackPanel { Margin = new Thickness(20), Spacing = 14 };
        content.Children.Add(new TextBlock { Text = "Cela supprime les identifiants de ce PC et demande au serveur Nemo d'effacer les données ÉcoleDirecte envoyées par cet appareil.", TextWrapping = TextWrapping.Wrap });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
        var cancel = new Button { Content = "Annuler" };
        cancel.Click += (_, _) => dialog.Close(false);
        var confirm = new Button { Content = "Oublier et effacer" };
        confirm.Click += (_, _) => dialog.Close(true);
        buttons.Children.Add(cancel);
        buttons.Children.Add(confirm);
        content.Children.Add(buttons);
        dialog.Content = content;
        if (await dialog.ShowDialog<bool>(owner) != true) return;
        try { _feedback = await _service.ForgetAsync(CancellationToken.None); }
        catch (Exception ex) { LinuxDiagnosticLog.RecordFault("school", ex); _feedback = "Suppression impossible : " + ex.Message; }
        Render();
    }

    public void Dispose() => _service.Changed -= OnServiceChanged;
}
