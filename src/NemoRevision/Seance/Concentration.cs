using NemoPc.Core.Api;
using NemoPc.Core.Focus;
using NemoPc.Core.Locking;
using NemoPc.Core.Storage;

namespace NemoRevision.Seance;

/// <summary>
/// Le mode « maison » : pendant les créneaux réglés sur le site, les sites de la liste sont bloqués.
/// Rien pendant un verrou de révision, ni pendant la pause d'urgence.
/// </summary>
public sealed class Concentration(
    NemoApiClient api, StateStore etat, Func<IReadOnlyList<string>, Task<bool>> appliquer, Func<bool> verrouille,
    string serveur, Action<string, string> prevenir, Func<DateTimeOffset>? horloge = null)
{
    private static readonly TimeSpan Relecture = TimeSpan.FromMinutes(15);
    /// <summary>Le service oublie le blocage après 10 minutes : on le lui redit avant.</summary>
    private static readonly TimeSpan Rappel = TimeSpan.FromMinutes(4);

    private readonly Func<DateTimeOffset> _now = horloge ?? (() => DateTimeOffset.Now);
    private FocusConfig _config = new();
    private DateTimeOffset _lue, _envoyee;
    private DateTimeOffset? _pauseJusqua;
    private string? _envoi;
    private bool _enCours;

    /// <summary>Le mode maison est en cours (même en pause).</summary>
    public bool Active { get; private set; }
    /// <summary>Ce que l'accueil affiche ; null quand il n'y a rien à dire.</summary>
    public string? Etat { get; private set; }
    public bool EnPause => _pauseJusqua is { } fin && _now() < fin;

    public void Relire() => _lue = default;

    private List<string> Voulus()
    {
        var hote = Uri.TryCreate(serveur, UriKind.Absolute, out var uri) ? uri.Host : "";
        return _config.Rules.Exclusion.SelectMany(r => LimitTargets.Domains(r.Value))
            // Nemo lui-même n'est jamais bloqué, ni la lecture d'EcoleDirecte.
            .Where(d => d.Length > 0 && !d.Equals(hote, StringComparison.OrdinalIgnoreCase) && !d.Equals("www." + hote, StringComparison.OrdinalIgnoreCase) && !d.EndsWith("ecoledirecte.com", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal).ToList();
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
            Active = FocusPlan.ActiveMode(_config.Zones, _now()) == "exclusion";
            var domaines = Active && !verrouille() && !EnPause ? Voulus() : [];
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
                : domaines.Count == 0 ? null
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
