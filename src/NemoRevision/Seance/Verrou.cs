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

    public Verrou(NemoApiClient api, StateStore etat, LockSession session, string url, Func<DateTimeOffset> now,
        Func<bool>? autorise = null, bool reprise = false)
    {
        _api = api;
        _etat = etat;
        _now = now;
        _autorise = autorise ?? (() => true);
        Session = session;
        Url = url;
        _exerciceRepris = reprise ? SessionStatusPolicy.ExerciseIdOf(url) : null;
    }

    public LockSession Session { get; }
    public LockPause Pause { get; } = new();
    public string Url { get; }
    public string? ExerciceFini { get; private set; }

    public string Libelle() => Pause.Active
        ? $"Sortie d'urgence : reprise dans {ReleaseRule.Mmss(Pause.Remaining(_now()))}"
        : Session.Refused ? ReleaseRule.RefusedLabel(Session.EndsAt) : Session.ExitLabel(_now());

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
