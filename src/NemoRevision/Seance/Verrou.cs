using NemoPc.Core.Api;
using NemoPc.Core.Locking;
using NemoPc.Core.Storage;

namespace NemoRevision.Seance;

/// <summary>Ce que la page dit à l'application (voir le « pont » de <c>Pont</c>).</summary>
public sealed record MessagePage(string Type, string? ExerciseId = null, bool? Completed = null);

/// <summary>
/// Un verrou en cours, sans interface : seule une fin CONFIRMÉE par le serveur, ou l'heure de fin,
/// libère le PC. Mêmes règles que la version Windows (LockController).
/// </summary>
public sealed class Verrou
{
    private static readonly TimeSpan Reessai = TimeSpan.FromSeconds(15);
    private const int AttentesMax = 12;

    private readonly NemoApiClient _api;
    private readonly StateStore _etat;
    private readonly Func<DateTimeOffset> _now;
    private readonly Func<bool> _autorise;
    private readonly string? _exerciceRepris;
    private DateTimeOffset _prochaineVerification;
    private string? _aConfirmer;
    private int _attentes;

    /// <summary>Délai laissé au composant web pour démarrer : au-delà, il n'y a rien à montrer.</summary>
    public static readonly TimeSpan DemarrageMax = TimeSpan.FromSeconds(20);
    /// <summary>Un chargement qui ne répond ni oui ni non est relancé après ce délai.</summary>
    public static readonly TimeSpan ChargementMax = TimeSpan.FromSeconds(30);
    private bool _composant;
    private bool _pageChargee;
    private int _echecs;
    private DateTimeOffset? _rechargerA;
    private DateTimeOffset _regarderAilleurs;

    public Verrou(NemoApiClient api, StateStore etat, LockSession session, string url, Func<DateTimeOffset> now,
        Func<bool>? autorise = null, bool reprise = false)
    {
        _api = api;
        _etat = etat;
        _now = now;
        _autorise = autorise ?? (() => true);
        Session = session;
        Url = url;
        _regarderAilleurs = now() + SlotPolicy.DoneCheck;
        _exerciceRepris = reprise ? SessionStatusPolicy.ExerciseIdOf(url) : null;
    }

    public LockSession Session { get; }
    public LockPause Pause { get; } = new();
    public string Url { get; }
    public string? ExerciceFini { get; private set; }
    /// <summary>Vrai tant que la page n'a pas pu être chargée.</summary>
    public bool PageInjoignable => _echecs > 0 && !_pageChargee;

    public string Libelle() => Pause.Active
        ? $"Sortie d'urgence : reprise dans {ReleaseRule.Mmss(Pause.Remaining(_now()))}"
        : PageInjoignable ? $"Pas de connexion : nouvel essai en cours. Le verrou tient jusqu'à {Session.EndsAt.ToLocalTime():HH:mm}."
        : Session.Refused ? ReleaseRule.RefusedLabel(Session.EndsAt) : Session.ExitLabel(_now());

    /// <summary>Le composant web a démarré.</summary>
    public void ComposantPret()
    {
        _composant = true;
        _rechargerA ??= _now() + ChargementMax;
    }

    /// <summary>Résultat d'un chargement. Une page injoignable ne libère jamais : on réessaie (5 s, puis jusqu'à 30 s).</summary>
    public void PageChargee(bool reussie)
    {
        _composant = true;
        _pageChargee = reussie;
        if (reussie)
        {
            _echecs = 0;
            _rechargerA = null;
            return;
        }
        _echecs++;
        _rechargerA = _now() + TimeSpan.FromSeconds(Math.Min(30, 5 * _echecs));
    }

    /// <summary>Le processus de la page s'est arrêté : à recharger.</summary>
    public void PagePerdue() => PageChargee(false);

    /// <summary>Vrai une fois quand il faut redemander la page.</summary>
    public bool DoitRecharger()
    {
        if (_rechargerA is not { } quand || _now() < quand) return false;
        _rechargerA = _now() + ChargementMax;
        return true;
    }

    public void Recevoir(MessagePage message, string? urlAffichee)
    {
        if (message.Type is not ("resultPosted" or "localResult")) return;
        var affiche = SessionStatusPolicy.ExerciseIdOf(urlAffichee ?? Url);
        if (message.ExerciseId is { } annonce && affiche is not null && annonce != affiche)
        {
            Journal.Ecrire($"Fin annoncée pour {annonce} alors que {affiche} est affiché : ignorée.");
            return;
        }
        var exercice = message.ExerciseId ?? affiche;
        if (exercice is null || !Session.OnPageFinished(message.Completed, _now())) return;
        _aConfirmer = exercice;
        _attentes = 0;
        _prochaineVerification = _now();
    }

    /// <summary>À appeler chaque seconde ; rend autre chose que <c>None</c> quand le verrou tombe.</summary>
    public async Task<LockEnd> AvancerAsync()
    {
        if (!_autorise()) return Session.ReleaseAuthority();
        Pause.Tick(_now());
        if (!_composant && _now() - Session.StartedAt >= DemarrageMax)
        {
            Journal.Ecrire("Le composant web n'a pas démarré : PC libéré.");
            return Session.Abort();
        }
        if (_now() >= _regarderAilleurs)
        {
            _regarderAilleurs = _now() + SlotPolicy.DoneCheck;
            var creneau = await Slots.GetAsync(_api, Session.Session.Id, _etat.DeviceId);
            // Seule une fin CONFIRMÉE par le serveur libère, jamais un simple « fait » annoncé.
            if (creneau is not null && Slots.ConfirmedDone(creneau) && creneau.DoneBy != _etat.DeviceId)
                return Session.ReleaseFromElsewhere(SessionStatusPolicy.FinishedAt(_now(), creneau.SinceConfirmedMs), _now());
        }
        if (_aConfirmer is { } exercice && _now() >= _prochaineVerification)
        {
            _prochaineVerification = _now() + Reessai;
            var statut = await SessionStatuses.GetAsync(_api, exercice);
            if (SessionStatusPolicy.Releases(statut, exercice, Session.Session.Id, Session.StartedAt)
                || (exercice == _exerciceRepris && statut is { Confirmed: true, SinceCompletedMs: not null } && statut.ExerciseId == exercice))
            {
                _aConfirmer = null;
                ExerciceFini = exercice;
                return Session.OnServerConfirmed(SessionStatusPolicy.FinishedAt(_now(), statut!.SinceCompletedMs), _now());
            }
            if (statut is not null && (SessionStatusPolicy.Definitive(statut) || statut.Confirmed == true || ++_attentes > AttentesMax))
            {
                Journal.Ecrire($"Séance {exercice} non confirmée ({statut.Reason ?? "pas la séance de ce verrou"}).");
                _aConfirmer = null;
                Session.OnServerRefused();
            }
        }
        return Session.Tick(_now());
    }

    /// <summary>Sortie d'urgence du profil (5 minutes, 2 par jour). Rend la phrase à montrer.</summary>
    public async Task<string?> SortieUrgenceAsync()
    {
        if (!Pause.TryBeginRequest(Session, _now())) return null;
        try
        {
            var now = _now();
            var issue = await EmergencyExits.UseAsync(_api, _etat, _etat.DeviceId, $"{Session.Session.Id}@{now:yyyyMMddHHmm}", now);
            if (!issue.Allowed) return EmergencyOutcome.DeniedMessage;
            Pause.Grant(Session, _now(), issue.Minutes);
            return null;
        }
        finally { Pause.EndRequest(); }
    }
}
