using System.Net.Http;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using NemoPc.Core.Ai;

namespace NemoLinux;

internal sealed class LinuxPhibyPanel : StackPanel, IDisposable
{
    private readonly LinuxPhibySettingsStore _store = new();
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(60) };
    private readonly ComboBox _provider = new() { ItemsSource = new[] { "Gemini (clé d'API)", "Claude (clé d'API)" }, SelectedIndex = 0 };
    private readonly TextBox _model = new() { Text = "gemini-2.5-flash", PlaceholderText = "Identifiant du modèle" };
    private readonly TextBox _apiKey = new() { PasswordChar = '●', PlaceholderText = "Clé d'API (laisse vide pour la conserver)" };
    private readonly TextBox _question = new() { AcceptsReturn = true, MinHeight = 70, TextWrapping = TextWrapping.Wrap, PlaceholderText = "Pose ta question à Phiby…" };
    private readonly TextBox _transcript = new() { IsReadOnly = true, AcceptsReturn = true, MinHeight = 160, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button _save = new() { Content = "Enregistrer le fournisseur" };
    private readonly Button _send = new() { Content = "Envoyer", IsEnabled = false };
    private readonly Button _reset = new() { Content = "Nouvelle conversation", IsEnabled = false };
    private LinuxPhibyAccount? _account;
    private PhibyChat _chat = new([]);
    private bool _busy;

    public LinuxPhibyPanel()
    {
        Spacing = 10;
        Children.Add(new TextBlock { Text = "Phiby, ton compagnon de révision", FontSize = 20, FontWeight = FontWeight.SemiBold });
        Children.Add(new TextBlock
        {
            Text = "Pose une question de cours à Phiby. Cette première version n'accède pas à tes fichiers, à ton écran ou à ton presse-papiers. Utilise une clé Gemini ou Claude API; son coût dépend du fournisseur.",
            TextWrapping = TextWrapping.Wrap
        });
        Children.Add(new TextBlock { Text = "Fournisseur" });
        Children.Add(_provider);
        Children.Add(new TextBlock { Text = "Modèle" });
        Children.Add(_model);
        Children.Add(new TextBlock { Text = "Clé d'API" });
        Children.Add(_apiKey);
        _save.Click += (_, _) => SaveSettings();
        Children.Add(_save);
        Children.Add(_status);
        Children.Add(new TextBlock { Text = "Conversation", FontWeight = FontWeight.SemiBold });
        Children.Add(new ScrollViewer { Content = _transcript, Height = 220 });
        Children.Add(_question);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _send.Click += async (_, _) => await SendAsync();
        _reset.Click += (_, _) => ResetConversation();
        actions.Children.Add(_send);
        actions.Children.Add(_reset);
        Children.Add(actions);
        _provider.SelectionChanged += (_, _) => UpdateDefaultModel();
        LoadSettings();
    }

    private void LoadSettings()
    {
        try
        {
            _account = _store.Load();
            if (_account is null)
            {
                _status.Text = "Choisis un fournisseur et enregistre sa clé dans le trousseau Linux.";
                return;
            }
            _provider.SelectedIndex = _account.Settings.Provider == AiProviders.ClaudeApi ? 1 : 0;
            _model.Text = _account.Settings.Model;
            _status.Text = $"{ProviderName(_account.Settings.Provider)} est prêt; la clé reste dans Secret Service.";
            UpdateActions();
        }
        catch (Exception ex) { _status.Text = "Impossible de lire la clé dans le trousseau Linux : " + ex.Message; }
    }

    private void UpdateDefaultModel()
    {
        _model.Text = ProviderId() == AiProviders.ClaudeApi ? "claude-sonnet-5-5" : "gemini-2.5-flash";
    }

    private string ProviderId() => _provider.SelectedIndex == 1 ? AiProviders.ClaudeApi : AiProviders.Gemini;

    private static string ProviderName(string provider) => provider == AiProviders.ClaudeApi ? "Claude" : "Gemini";

    private void SaveSettings()
    {
        try
        {
            _store.Save(ProviderId(), _model.Text ?? "", _apiKey.Text);
            _apiKey.Text = "";
            _account = _store.Load();
            _chat = new PhibyChat([]);
            _transcript.Text = "";
            _status.Text = $"{ProviderName(_account!.Settings.Provider)} est prêt. Clé conservée dans Secret Service.";
            UpdateActions();
        }
        catch (Exception ex) { _status.Text = "Impossible d'enregistrer Phiby : " + ex.Message; }
    }

    private void UpdateActions()
    {
        _send.IsEnabled = _account is not null && !_busy;
        _reset.IsEnabled = _account is not null && !_busy;
        _save.IsEnabled = !_busy;
    }

    private async Task SendAsync()
    {
        var text = (_question.Text ?? "").Trim();
        if (_account is null || _busy || text.Length == 0) return;
        if (text.Length > 20_000)
        {
            _status.Text = "Ta question est trop longue (maximum 20 000 caractères).";
            return;
        }

        _busy = true;
        UpdateActions();
        _question.Text = "";
        _transcript.Text += $"Toi : {text}\nPhiby : ";
        var answer = new StringBuilder();
        _status.Text = "Phiby réfléchit…";
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        try
        {
            ILlmClient client = _account.Settings.Provider switch
            {
                AiProviders.ClaudeApi => new AnthropicClient(_http, () => _account.ApiKey),
                _ => new GeminiClient(_http, () => _account.ApiKey)
            };
            var system = "Tu es Phiby, un compagnon de révision pour un lycéen. Réponds en français, avec des explications courtes, exactes et adaptées au lycée. " +
                "Aide l'élève à comprendre, pose une question ou donne un indice avant la solution complète, sauf s'il demande explicitement la réponse. " +
                "Tu n'as aucun outil dans cette version : tu ne peux pas voir l'écran, accéder à Internet, lire des fichiers ni des cours personnels.";
            var choice = new ModelEffort(_account.Settings.Model, "auto");
            await _chat.AskAsync(client, choice, system, text, evt =>
            {
                if (evt is not AgentText delta) return;
                answer.Append(delta.Text);
                Dispatcher.UIThread.Post(() => _transcript.Text = _transcript.Text + delta.Text);
            }, cts.Token);
            _status.Text = "Réponse terminée.";
        }
        catch (Exception ex)
        {
            _status.Text = "Phiby n'a pas pu répondre : " + ex.Message;
            _transcript.Text += "\n";
        }
        finally
        {
            if (answer.Length > 0) _transcript.Text += "\n\n";
            _busy = false;
            UpdateActions();
        }
    }

    private void ResetConversation()
    {
        _chat.Reset();
        _transcript.Text = "";
        _status.Text = "Nouvelle conversation.";
    }

    public void Dispose() => _http.Dispose();
}
