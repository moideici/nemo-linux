using NemoPc.Core.Api;
using NemoPc.Core.Focus;
using NemoPc.Core.Locking;
using NemoPc.Core.Storage;
using NemoRevision.Systeme;

namespace NemoRevision.Seance;

/// <summary>Ce que la concentration sait faire aux fenêtres ; <c>Ecole</c> est le choix local du mode « école ».</summary>
public sealed record Bureautique(Func<IReadOnlyList<FenetreOuverte>> Lister, Action<FenetreOuverte> Fermer, Func<bool> Ecole);

/// <summary>
/// Le mode « maison » (sites bloqués), le mode « école » (applications hors liste fermées, si activé sur
/// ce PC) et les limites de temps du jour, réglés sur le site. Rien pendant un verrou de révision, ni
/// pendant la pause d'urgence.
/// </summary>
public sealed class Concentration(
    NemoApiClient api, StateStore etat, Func<IReadOnlyList<string>, Task<bool>> appliquer, Func<bool> verrouille,
    string serveur, Action<string, string> prevenir, Func<DateTimeOffset>? horloge = null, Bureautique? bureau = null)
{
    private LimitTracker? _compteur;
    private DateTimeOffset _sauve;
    private readonly Dictionary<nint, DateTimeOffset> _fermees = [];
    private static readonly TimeSpan Relecture = TimeSpan.FromMinutes(15);
    /// <summary>Le service oublie le blocage après 10 minutes : on le lui redit avant.</summary>
    private static readonly TimeSpan Rappel = TimeSpan.FromMinutes(4);

    private readonly Func<DateTimeOffset> _now = horloge ?? (() => DateTimeOffset.Now);
    private FocusConfig _config = new();
    private DateTimeOffset _lue, _envoyee;
    private DateTimeOffset? _pauseJusqua;
    private string? _envoi;
    private bool _enCours;

    /// <summary>Un blocage est en cours, mode ou limite atteinte (même en pause).</summary>
    public bool Active { get; private set; }
    /// <summary>Ce que l'accueil affiche ; null quand il n'y a rien à dire.</summary>
    public string? Etat { get; private set; }
    public bool EnPause => _pauseJusqua is { } fin && _now() < fin;

    public void Relire() => _lue = default;

    private List<string> Voulus()
    {
        var hote = Uri.TryCreate(serveur, UriKind.Absolute, out var uri) ? uri.Host : "";
        var epuisees = _compteur?.ExhaustedIds(_config.Limits) ?? [];
        var regles = _mode == "exclusion" ? _config.Rules.Exclusion.Select(r => r.Value) : [];
        return regles.Concat(_config.Limits.Where(l => l.IsSite && epuisees.Contains(l.Id)).Select(l => l.Value))
            .SelectMany(LimitTargets.Domains)
            // Nemo lui-même n'est jamais bloqué, ni la lecture d'EcoleDirecte.
            .Where(d => d.Length > 0 && !d.Equals(hote, StringComparison.OrdinalIgnoreCase) && !d.Equals("www." + hote, StringComparison.OrdinalIgnoreCase) && !d.EndsWith("ecoledirecte.com", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal).ToList();
    }

    private string? _mode;

    /// <summary>Compte le temps passé et ferme ce qui doit l'être.</summary>
    private void Surveiller()
    {
        if (bureau is null) return;
        var maintenant = _now();
        _compteur ??= new LimitTracker(etat.LoadLimitUsage(), maintenant);
        var limites = _config.Limits;
        var suspendu = verrouille() || EnPause;
        var ecole = _mode == "inclusion" && bureau.Ecole();
        var fenetres = !suspendu && (limites.Count > 0 || ecole) ? bureau.Lister() : [];
        foreach (var e in _compteur.Update(limites, Applications.Actives(limites, fenetres), maintenant, suspendu))
            prevenir("Limite de temps", e.Kind == LimitEventKind.Warning
                ? $"Il te reste {e.RemainingMinutes} min sur {e.Limit.DisplayName} aujourd'hui."
                : $"{e.Limit.DisplayName} : temps du jour écoulé.");
        if (limites.Count > 0 && maintenant - _sauve >= TimeSpan.FromSeconds(15))
        {
            etat.SaveLimitUsage(_compteur.Snapshot());
            _sauve = maintenant;
        }
        if (suspendu) return;

        var epuisees = _compteur.ExhaustedIds(limites);
        var aFermer = fenetres.Where(f => !Applications.Protegee(f)
            && limites.Any(l => l.IsApp && epuisees.Contains(l.Id) && Applications.Correspond(f, l.Value)));
        if (ecole) aFermer = aFermer.Concat(Applications.HorsListe(fenetres, _config.Rules.Inclusion.Select(r => r.Value).ToList()));
        foreach (var f in aFermer.DistinctBy(f => f.Id))
        {
            // Une fenêtre qui demande à enregistrer reste ouverte : on ne la harcèle pas.
            if (_fermees.TryGetValue(f.Id, out var quand) && maintenant - quand < TimeSpan.FromSeconds(30)) continue;
            _fermees[f.Id] = maintenant;
            Journal.Ecrire($"Concentration : fermeture de {f.Noms.LastOrDefault()}.");
            prevenir("Nemo ferme une application", f.Noms.LastOrDefault() ?? f.Titre);
            bureau.Fermer(f);
        }
    }

    public async Task BattreAsync()
    {
        if (_enCours) return;
        _enCours = true;
        try
        {
            if (_now() - _lue >= Relecture)
            {
                _lue = _now();
                try { _config = await api.GetFocusConfigAsync(); }
                catch (NemoApiException ex) { Journal.Ecrire("Concentration non relue : " + ex.Message); }
            }
            var etaitActive = Active;
            _mode = FocusPlan.ActiveMode(_config.Zones, _now());
            Surveiller();
            var tous = Voulus();
            Active = _mode == "exclusion" || tous.Count > 0 || (_mode == "inclusion" && bureau?.Ecole() == true);
            var domaines = Active && !verrouille() && !EnPause ? tous : [];
            var cle = string.Join('\n', domaines);
            var rappel = domaines.Count > 0 && _now() - _envoyee >= Rappel;
            var fait = true;
            if (cle != _envoi || rappel)
            {
                fait = await appliquer(domaines);
                _envoi = fait ? cle : null;
                _envoyee = _now();
            }
            Etat = !Active ? null
                : EnPause ? $"Concentration en pause jusqu'à {_pauseJusqua!.Value.ToLocalTime():HH:mm}."
                : domaines.Count == 0 ? (_mode == "inclusion" && !verrouille() ? "Mode école : les applications hors liste sont fermées." : null)
                : fait ? $"Concentration : {domaines.Count} sites bloqués."
                : "Concentration : pour bloquer les sites, installe le paquet nemo-revision-blocage.";
            if (Active && !etaitActive && Etat is not null) prevenir("Mode concentration", Etat);
        }
        finally { _enCours = false; }
    }

    /// <summary>La pause d'urgence du profil (5 minutes, 2 par jour). Rend la phrase à montrer si refusée.</summary>
    public async Task<string?> PauseAsync()
    {
        if (!Active || EnPause) return null;
        var now = _now();
        var issue = await EmergencyExits.UseAsync(api, etat, etat.DeviceId, $"focus-{now:yyyyMMddHHmm}", now);
        if (!issue.Allowed) return "Plus de pause pour aujourd'hui.";
        _pauseJusqua = _now() + TimeSpan.FromMinutes(issue.Minutes);
        await BattreAsync();
        return null;
    }
}
