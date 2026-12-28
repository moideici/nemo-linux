using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using NemoPc.Core.Api;
using NemoPc.Core.EcoleDirecte;
using NemoPc.Core.Locking;
using NemoPc.Core.Storage;
using NemoRevision.Blocage;
using NemoRevision.Seance;
using NemoRevision.Systeme;
using NemoRevision.Ui;

namespace NemoRevision;

public sealed class Application : Avalonia.Application, IEcran
{
    private readonly Dossiers _dossiers = Program.Dossiers;
    private readonly HttpClient _http = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30) };
    private readonly DispatcherTimer _battement = new() { Interval = TimeSpan.FromSeconds(15) };
    private FenetreAccueil _accueil = null!;
    private CleLocale _cle = null!;
    private StateStore _etat = null!;
    private readonly DispatcherTimer _synchro = new() { Interval = TimeSpan.FromSeconds(10) };
    private int _libres;
    private Chef? _chef;
    private AppConfig? _config;
    private LectureEcole? _ecole;
    private Concentration? _concentration;
    private IClassicDesktopStyleApplicationLifetime _bureau = null!;

    public override void Initialize()
    {
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light;
        Styles.Add(new FluentTheme());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime bureau) return;
        _bureau = bureau;
        _bureau.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        _cle = new CleLocale(_dossiers.Cle);
        _etat = new StateStore(_dossiers.Etat, _cle);
        // Créée ici et pas plus tôt : une fenêtre bâtie avant le thème reste sans champs ni boutons.
        _accueil = new FenetreAccueil { Dev = Program.Dev, Relier = RelierAsync, ChoixEcole = _dossiers.ChoixEcole };
        InstallerIcone();
        _battement.Tick += async (_, _) => await Garde(() => _chef?.BattreAsync() ?? Task.CompletedTask);
        // À part : un verrou occupe le chef jusqu'à 30 minutes, la lecture continue.
        _battement.Tick += async (_, _) => await Garde(() => _ecole?.BattreAsync() ?? Task.CompletedTask);
        // Toutes les 5 s : le temps passé sur une application se compte finement.
        var surveillance = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        surveillance.Tick += async (_, _) => await Garde(ConcentrerAsync);
        surveillance.Start();
        var version = typeof(Application).Assembly.GetName().Version!.ToString(3) + "-linux";
        _synchro.Tick += async (_, _) => await Garde(() => _chef?.SynchroniserAsync(version) ?? Task.CompletedTask);
        Dispatcher.UIThread.Post(async () => await Garde(DemarrerAsync));
        base.OnFrameworkInitializationCompleted();
    }

    private static async Task Garde(Func<Task> travail)
    {
        try { await travail(); }
        catch (Exception ex) { Journal.Ecrire(ex.ToString()); }
    }

    private async Task DemarrerAsync()
    {
        _config = new ConfigStore(_dossiers.Config, _cle, allowHttp: Program.Dev).Load();
        _accueil.Config = _config;
        if (_config is null || !Program.Fond) _accueil.Show();
        if (_config is not null) await BrancherAsync(_config);
        _accueil.Dessiner();
    }

    private async Task BrancherAsync(AppConfig config)
    {
        // Verrou repris : le serveur est celui du début du verrou, pas celui réécrit depuis.
        if (AppConfig.PinnedServerForResume(config.ServerUrl, _etat.LoadResumable(), DateTimeOffset.Now) is { } epingle)
            config = config with { ServerUrl = epingle };
        _config = config;
        var api = new NemoApiClient(_http, config);
        _ecole = new LectureEcole(new EdService(() => new EdClient(),
            new EdAccountStore(_dossiers.Ecole, _cle),
            (json, ct) => api.PushEcoleDirecteAsync(json, ct), ct => api.ForgetEcoleDirecteAsync(ct)), Prevenir);
        _accueil.Ecole = _ecole;
        _chef = new Chef(api, config, _etat, new PlanCache(_dossiers.Planning), this);
        _concentration = new Concentration(api, _etat, d => Client.EnvoyerAsync(Chemins.Systeme.Prise, d),
            () => _chef?.Verrouille == true, config.ServerUrl, Prevenir,
            bureau: new Bureautique(Fenetres.Lister, Fenetres.Fermer, () => File.Exists(_dossiers.ChoixEcole)));
        _chef.ConcentrationChangee += _concentration.Relire;
        _accueil.Concentration = _concentration;
        _jacob?.Retirer();
        _jacob = new Jacob.Jacob(config, _dossiers, _cle, () => _chef?.Verrouille == true, Prevenir);
        _accueil.Devoirs = _jacob.Ouvrir;
        _accueil.Chef = _chef;
        _accueil.Config = config;
        _battement.Start();
        _synchro.Start();
        await _chef.RelireAsync();
        await _chef.ReprendreAsync();
        await _chef.BattreAsync();
    }

    private Jacob.Jacob? _jacob;

    private async Task<string?> RelierAsync(string serveur, string jeton)
    {
        if (_chef?.Verrouille == true) return "Impossible pendant un verrou.";
        if (AppConfig.NormalizeServerUrl(serveur, Program.Dev) is not { } url) return "Adresse invalide (https:// attendu).";
        var cle = AppConfig.ExtractToken(jeton);
        if (cle.Length == 0) return "Colle ton jeton.";
        var config = new AppConfig(url, cle);
        try { await new NemoApiClient(_http, config).GetPlanAsync(1); }
        catch (NemoApiException ex) { return UserMessage.From(ex); }
        new ConfigStore(_dossiers.Config, _cle, allowHttp: Program.Dev).Save(config);
        _battement.Stop();
        await BrancherAsync(config);
        return null;
    }

    private async Task ConcentrerAsync()
    {
        if (_concentration is not { } c) return;
        var avant = c.Etat;
        await c.BattreAsync();
        if (avant != c.Etat) _accueil.Actualiser();
    }

    private void InstallerIcone()
    {
        var ouvrir = new NativeMenuItem("Ouvrir Nemo");
        ouvrir.Click += (_, _) => Montrer();
        var quitter = new NativeMenuItem("Quitter");
        quitter.Click += (_, _) =>
        {
            if (_chef?.Verrouille == true) return;
            _accueil.Quitter = true;
            // Sans application, pas de blocage : le service l'apprend tout de suite.
            _ = Client.EnvoyerAsync(Chemins.Systeme.Prise, []).ContinueWith(_ => Dispatcher.UIThread.Post(() => _bureau.Shutdown()));
        };
        using var image = typeof(Application).Assembly.GetManifestResourceStream("NemoRevision.icone.png")!;
        var icone = new TrayIcon { Icon = new WindowIcon(new Bitmap(image)), ToolTipText = "Nemo", Menu = new NativeMenu { ouvrir, quitter } };
        icone.Clicked += (_, _) => Montrer();
        TrayIcon.SetIcons(this, [icone]);
    }

    private void Montrer()
    {
        _accueil.Dessiner();
        _accueil.Show();
        _accueil.Activate();
    }

    public void Prevenir(string titre, string texte) => Bureau.Notifier(titre, texte);

    public Task<LockEnd> VerrouillerAsync(Verrou verrou)
    {
        _jacob?.Retirer();
        return new FenetreSeance(_config!.ServerUrl, _config.Token, _dossiers, Program.Dev).VerrouillerAsync(verrou);
    }

    public bool SeanceLibre => _libres > 0;

    public Task<bool> PrechargerAsync(string url) =>
        new FenetreSeance(_config!.ServerUrl, _config.Token, _dossiers, Program.Dev).PrechargerAsync(url);

    public void Ouvrir(string url, int minutes, Action<string> fini)
    {
        var fenetre = new FenetreSeance(_config!.ServerUrl, _config.Token, _dossiers, Program.Dev);
        _libres++;
        fenetre.Closed += (_, _) => _libres--;
        fenetre.Libre(url, minutes, fini);
    }

    public void Rafraichir() => _accueil.Actualiser();
}
