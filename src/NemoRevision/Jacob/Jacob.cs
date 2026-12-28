using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using NemoPc.Core.Ai;
using NemoPc.Core.Api;
using NemoPc.Core.Assistants;
using NemoPc.Core.Homework;
using NemoPc.Core.Homework.Bridge;
using NemoPc.Core.Storage;
using NemoRevision.Systeme;

namespace NemoRevision.Jacob;

/// <summary>Les réglages de Jacob sur ce PC, et la clé d'API (chiffrée) de l'IA choisie.</summary>
public sealed record ReglagesJacob(JacobPrefs Prefs, string Fournisseur, string? CleChiffree);

public sealed class Reglages(string chemin, ISecretProtector protecteur)
{
    private ReglagesJacob _valeur = Lire(chemin);

    private static ReglagesJacob Lire(string chemin)
    {
        try
        {
            if (File.Exists(chemin) && JsonSerializer.Deserialize<ReglagesJacob>(File.ReadAllText(chemin)) is { Prefs: not null } lu)
                return lu with { Prefs = lu.Prefs.Normalized() };
        }
        catch (Exception ex) when (ex is JsonException or IOException) { Journal.Ecrire("Jacob : réglages illisibles : " + ex.Message); }
        return new ReglagesJacob(JacobPrefs.Default, AiProviders.ClaudeApi, null);
    }

    public ReglagesJacob Valeur => _valeur;

    public string? CleIa => _valeur.CleChiffree is { } c ? System.Text.Encoding.UTF8.GetString(protecteur.Unprotect(Convert.FromBase64String(c))) : null;

    public void Ecrire(Func<ReglagesJacob, ReglagesJacob> changement)
    {
        _valeur = changement(_valeur);
        File.WriteAllText(chemin, JsonSerializer.Serialize(_valeur));
    }

    public void ChoisirIa(string fournisseur, string cle) => Ecrire(r => r with
    {
        Fournisseur = fournisseur,
        CleChiffree = cle.Length == 0 ? null : Convert.ToBase64String(protecteur.Protect(System.Text.Encoding.UTF8.GetBytes(cle))),
    });
}

/// <summary>Ce que les outils locaux de l'IA voient du PC : seulement le titre de la fenêtre active.</summary>
internal sealed class Environnement : IPhibyEnvironment
{
    public Task<ImagePart?> CaptureScreenAsync(CancellationToken ct) => Task.FromResult<ImagePart?>(null);
    public string? ActiveWindowTitle() => Fenetres.Lister().FirstOrDefault(f => f.Active)?.Titre;
    public string? ClipboardText() => null;
    public OpenDocument? OpenDocument() => null;
}

/// <summary>
/// Jacob, le mode Devoirs : le moteur et la page sont ceux de Windows (<c>NemoPc.Core/Homework</c> et
/// <c>Assets/Jacob</c>) ; l'IA est celle dont l'élève a mis la clé d'API.
/// </summary>
public sealed class Jacob : IJacobHost
{
    private readonly Reglages _reglages;
    private readonly ResilientToolSource _nemo;
    private readonly JacobEngine _moteur;
    private readonly Func<bool> _verrouille;
    private readonly Action<string, string> _prevenir;
    private readonly string _page;
    private readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private readonly DispatcherTimer _envoi = new() { Interval = TimeSpan.FromMilliseconds(60) };
    private readonly HashSet<string> _conversations = [];
    private bool _etat, _prete;
    private Window? _fenetre;
    private NativeWebView? _web;

    public Jacob(AppConfig config, Dossiers dossiers, ISecretProtector protecteur, Func<bool> verrouille, Action<string, string> prevenir)
    {
        (_verrouille, _prevenir) = (verrouille, prevenir);
        _reglages = new Reglages(Path.Combine(dossiers.Racine, "jacob.json"), protecteur);
        _page = PreparerPage(Path.Combine(dossiers.Racine, "jacob-page"));
        _nemo = new ResilientToolSource(async ct =>
        {
            var mcp = new McpClient(_http, ChatGptConnector.McpUrl(config), nom => !PcBridgeProtocol.IsBridgeMcpTool(nom)
                && (PhibyPrompt.IsReadOnlyNemoTool(nom) || nom == "devoirs_pistes_revision"));
            await mcp.ConnectAsync(ct);
            return mcp;
        });
        var assistant = new NativeJacobAssistant(Essais, () => _reglages.Valeur.Prefs.Rights, new Environnement(), () => "", () => _nemo);
        var store = new HomeworkStore(Path.Combine(dossiers.Racine, "jacob-devoirs.json"));
        _moteur = new JacobEngine(new HomeworkService(new McpHomeworkSource(_nemo), store), store, () => assistant, () => _reglages.Valeur.Prefs,
            changement => _reglages.Ecrire(r => r with { Prefs = changement(r.Prefs).Normalized() }), this, () => DateTimeOffset.Now, NoterAsync,
            layout: () => new JacobLayoutInfo("quart", false, false, null), look: () => new JacobLook(false, "#2563EB", false), hotkey: () => "");
        _moteur.Changed += () => Dispatcher.UIThread.Post(() => { _etat = true; _envoi.Start(); });
        _moteur.ChatChanged += id => Dispatcher.UIThread.Post(() => { _conversations.Add(id); _envoi.Start(); });
        _envoi.Tick += async (_, _) => await EnvoyerAsync();
    }

    private IReadOnlyList<BuildAttempt> Essais()
    {
        var r = _reglages.Valeur;
        if (r.CleChiffree is null || AiProviders.Find(r.Fournisseur) is not { } ia) return [];
        ILlmClient client = ia.Id == AiProviders.Gemini
            ? new GeminiClient(_http, () => _reglages.CleIa)
            : new AnthropicClient(_http, () => _reglages.CleIa);
        return [new BuildAttempt(ia.Id, ia.Label, client, new ModelEffort(ia.DefaultModel, ia.DefaultEffort))];
    }

    private async Task<string?> NoterAsync(string matiere, string notion, string? note, CancellationToken ct)
    {
        static string Coupe(string t, int max) => t.Length <= max ? t : t[..max];
        var champs = new Dictionary<string, string> { ["subject"] = Coupe(matiere, 60), ["notion"] = Coupe(notion, 60) };
        if (!string.IsNullOrWhiteSpace(note)) champs["note"] = Coupe(note, 200);
        try
        {
            var reponse = await _nemo.CallAsync("devoirs_pistes_revision", JsonSerializer.Serialize(champs), ct);
            return reponse.IsError ? "le serveur Nemo a refusé." : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { return UserMessage.From(ex); }
    }

    /// <summary>La page de Windows, copiée avec un adaptateur à la place du pont WebView2.</summary>
    private static string PreparerPage(string cible)
    {
        var source = Path.Combine(AppContext.BaseDirectory, "jacob");
        foreach (var fichier in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var vers = Path.Combine(cible, Path.GetRelativePath(source, fichier));
            Directory.CreateDirectory(Path.GetDirectoryName(vers)!);
            File.Copy(fichier, vers, overwrite: true);
        }
        var index = Path.Combine(cible, "index.html");
        File.WriteAllText(index, File.ReadAllText(index).Replace("<script src=\"jacob.js\"></script>",
            "<script src=\"pont.js\"></script>\n  <script src=\"jacob.js\"></script>"));
        File.WriteAllText(Path.Combine(cible, "pont.js"), """
            (function () {
              var ecoute = [];
              window.chrome = { webview: {
                postMessage: function (o) { invokeCSharpAction(JSON.stringify(o)); },
                addEventListener: function (nom, f) { if (nom === 'message') ecoute.push(f); }
              } };
              window.__nemoRecoit = function (d) { ecoute.forEach(function (f) { f({ data: d }); }); };
            })();
            """);
        return index;
    }

    public void Ouvrir()
    {
        if (IsLocked) return;
        if (_fenetre is null) Creer();
        _fenetre!.Show();
        _fenetre.Activate();
        _ = _moteur.RefreshAsync(false);
    }

    private void Creer()
    {
        _web = new NativeWebView();
        _fenetre = new Window { Title = "Jacob · Devoirs", Width = 460, Height = 800, Content = _web };
        var page = new Uri(_page);
        _web.NavigationStarted += (_, e) =>
        {
            // La page ne part jamais ailleurs : un lien s'ouvre dans le navigateur.
            if (e.Request is { } vers && vers.Scheme != "file" && vers.Scheme != "about") e.Cancel = true;
        };
        _web.NewWindowRequested += (_, e) => e.Handled = true;
        _web.WebMessageReceived += (_, e) => Recevoir(e.Body);
        _fenetre.Closed += (_, _) => { _fenetre = null; _web = null; _prete = false; };
        _fenetre.Opened += (_, _) =>
        {
            if (_fenetre.Screens.ScreenFromWindow(_fenetre) is not { } ecran) return;
            var zone = ecran.WorkingArea;
            _fenetre.Height = zone.Height / ecran.Scaling - 40;
            _fenetre.Position = new PixelPoint(zone.Right - (int)(_fenetre.Width * ecran.Scaling), zone.Y);
        };
        _web.Source = page;
    }

    private void Recevoir(string? corps)
    {
        var commande = JacobBridge.Parse(corps ?? "");
        switch (commande)
        {
            case null: Journal.Ecrire($"Jacob : message refusé ({corps?.Length} caractères)."); return;
            case JacobCommand.Hide: _fenetre?.Close(); return;
            case JacobCommand.OpenSettings: _ = ReglerAsync(); return;
            case JacobCommand.Link lien: OuvrirLien(lien.Url); return;
            case JacobCommand.ResizeStart or JacobCommand.ResizeEnd or JacobCommand.SetLayout or JacobCommand.ShowSite: return;
            case JacobCommand.Ready: _prete = true; break;
        }
        _ = _moteur.HandleAsync(commande);
    }

    private static void OuvrirLien(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https")
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("xdg-open") { ArgumentList = { u.AbsoluteUri } });
    }

    private async Task EnvoyerAsync()
    {
        _envoi.Stop();
        if (!_prete || _web is null) return;
        try
        {
            if (_etat)
            {
                _etat = false;
                _conversations.Clear();
                await _web.InvokeScript($"window.__nemoRecoit({JacobStateBuilder.Serialize(_moteur.BuildState())})");
                return;
            }
            foreach (var id in _conversations.ToList())
            {
                _conversations.Remove(id);
                var message = new { v = JacobBridge.Version, type = "chat", id, busy = _moteur.ChatBusy, messages = _moteur.ChatOf(id).Select(m => new { me = m.Me, tag = m.Tag, text = m.Text }).ToList() };
                await _web.InvokeScript($"window.__nemoRecoit({JacobStateBuilder.Serialize(message)})");
            }
        }
        catch (Exception ex) { Journal.Ecrire("Jacob : page : " + ex.Message); }
    }

    private async Task ReglerAsync()
    {
        if (_fenetre is null) return;
        var ia = new ComboBox { ItemsSource = new[] { "Claude (clé d'API)", "Gemini (clé d'API)" }, SelectedIndex = _reglages.Valeur.Fournisseur == AiProviders.Gemini ? 1 : 0 };
        var cle = new TextBox { PasswordChar = '•', PlaceholderText = _reglages.Valeur.CleChiffree is null ? "Colle ta clé d'API" : "Clé enregistrée (vide = garder)" };
        var ok = new Button { Content = "Enregistrer" };
        var oublier = new Button { Content = "Oublier la clé" };
        var dialogue = new Window
        {
            Title = "Jacob · IA", Width = 420, SizeToContent = SizeToContent.Height,
            Content = new StackPanel
            {
                Margin = new Thickness(16), Spacing = 10,
                Children =
                {
                    new TextBlock { Text = "La clé reste sur ce PC, chiffrée. Elle est facturée par le fournisseur.", TextWrapping = TextWrapping.Wrap },
                    ia, cle, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { ok, oublier } },
                },
            },
        };
        string Choix() => ia.SelectedIndex == 1 ? AiProviders.Gemini : AiProviders.ClaudeApi;
        ok.Click += (_, _) =>
        {
            var saisie = cle.Text?.Trim() ?? "";
            if (saisie.Length > 0) _reglages.ChoisirIa(Choix(), saisie);
            else if (Choix() != _reglages.Valeur.Fournisseur) _reglages.ChoisirIa(Choix(), "");
            dialogue.Close();
        };
        oublier.Click += (_, _) => { _reglages.ChoisirIa(Choix(), ""); dialogue.Close(); };
        await dialogue.ShowDialog(_fenetre);
        _etat = true;
        _envoi.Start();
    }

    /// <summary>Un verrou commence : Jacob se retire et ses IA s'arrêtent.</summary>
    public void Retirer()
    {
        _moteur.CancelAll();
        _fenetre?.Close();
    }

    public bool IsLocked => _verrouille();
    public bool WindowFocused => _fenetre?.IsActive == true;
    public void NotifyReview(ReviewNotice.Message message, string taskId) => Dispatcher.UIThread.Post(() => _prevenir(message.Title, message.Text));
    public void FocusReview(string taskId) => Dispatcher.UIThread.Post(Ouvrir);
}
