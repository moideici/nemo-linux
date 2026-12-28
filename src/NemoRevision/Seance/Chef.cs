using NemoPc.Core.Api;
using NemoPc.Core.Locking;
using NemoPc.Core.Models;
using NemoPc.Core.Scheduling;
using NemoPc.Core.Storage;

namespace NemoRevision.Seance;

/// <summary>Ce que le chef d'orchestre demande à l'écran.</summary>
public interface IEcran
{
    void Prevenir(string titre, string texte);
    /// <summary>Montre la page sous verrou ; rend la main quand le verrou tombe.</summary>
    Task<LockEnd> VerrouillerAsync(Verrou verrou);
    /// <summary>Montre la page sans verrou ; <paramref name="fini"/> reçoit l'exercice que la page dit terminé.</summary>
    void Ouvrir(string url, Action<string> fini);
    void Rafraichir();
}

/// <summary>
/// Lit le planning et, à l'heure, ouvre la séance. Les décisions viennent du cœur testé de Nemo ;
/// ici, seulement leur enchaînement. Tout s'exécute sur un seul fil (celui de l'interface).
/// </summary>
public sealed class Chef
{
    private static readonly TimeSpan RelirePlanning = TimeSpan.FromMinutes(5);

    private readonly NemoApiClient _api;
    private readonly StateStore _etat;
    private readonly PlanCache _cache;
    private readonly IEcran _ecran;
    private readonly AppConfig _config;
    private readonly Func<DateTimeOffset> _now;
    private readonly HashSet<string> _proposees = [];
    /// <summary>Créneaux vus en cours verrou éteint ou suspendu : le rallumer ne verrouille pas par surprise.</summary>
    private readonly HashSet<string> _sansVerrouAuto = [];
    private DateTimeOffset _planLu;
    private DateTimeOffset _planDemande;
    private (PlanSession Session, DateTimeOffset? Preavis, string? Url)? _attente;
    private bool _occupe;

    public Chef(NemoApiClient api, AppConfig config, StateStore etat, PlanCache cache, IEcran ecran, Func<DateTimeOffset>? now = null)
    {
        _api = api;
        _config = config;
        _etat = etat;
        _cache = cache;
        _ecran = ecran;
        _now = now ?? (() => DateTimeOffset.Now);
        if (cache.Load() is { } saved) (Planning, _planLu) = saved;
        Options = new SchedulerOptions { LocalLockOptIn = etat.SessionLockOptIn };
        if (etat.LoadLockPrefs() is { } prefs) Options = LockSwitch.Follow(Options, prefs.LockEnabled, prefs.PausedUntil);
    }

    public Plan? Planning { get; private set; }
    public SchedulerOptions Options { get; private set; }
    public string? Panne { get; private set; }
    public bool Verrouille { get; private set; }
    /// <summary>Créneau en cours qu'on propose sans l'imposer.</summary>
    public PlanSession? Proposition { get; private set; }

    public PlanSession? Prochaine => SessionScheduler.Next(Planning, _now(), _etat.Handled, Options);

    public async Task RelireAsync()
    {
        _planDemande = _now();
        try
        {
            var plan = await _api.GetPlanAsync(14);
            Planning = plan;
            _planLu = _now();
            _cache.Save(plan, _planLu);
            Suivre((await _api.GetPlanConfigAsync()).Settings);
            Panne = null;
        }
        catch (NemoApiException ex)
        {
            Panne = UserMessage.From(ex);
            Journal.Ecrire("Planning non relu : " + ex.Message);
        }
        _ecran.Rafraichir();
    }

    private void Suivre(PlanClientSettings reglages)
    {
        Options = LockSwitch.Follow(Options, reglages.LockEnabled, reglages.PausedUntil);
        if (reglages.WarnLeadMinutes > 0) Options = Options with { WarnLead = TimeSpan.FromMinutes(reglages.WarnLeadMinutes) };
        if (_etat.SessionLockOptIn != reglages.LockEnabled) _etat.SetSessionLockOptIn(reglages.LockEnabled);
        _etat.SaveLockPrefs(new LockPrefs(reglages.LockEnabled, reglages.PausedUntil));
    }

    /// <summary>L'interrupteur est celui du serveur : le même que sur le site et le téléphone.</summary>
    public async Task<string?> RegleVerrouAsync(bool actif)
    {
        try
        {
            Suivre((await _api.SetLockEnabledAsync(actif)).Settings);
            _ecran.Rafraichir();
            return null;
        }
        catch (NemoApiException ex) { return UserMessage.Sentence("Le réglage n'a pas changé", ex); }
    }

    /// <summary>Au lancement : une séance coupée (application fermée, PC redémarré) reprend dans son créneau.</summary>
    public async Task ReprendreAsync()
    {
        if (_etat.LoadResumable() is not { } reprise) return;
        if (SessionScheduler.DecideResume(reprise, Planning, _now(), Options) == SessionScheduler.ResumeDecision.SameSlot)
            await CommencerAsync(reprise.Session, reprise.ExerciseUrl);
        else
            _etat.ClearResumable();
    }

    public async Task BattreAsync()
    {
        if (_occupe) return;
        if (_now() - _planDemande >= RelirePlanning) await RelireAsync();
        if (_attente is not null) await AttendreAsync();
        if (_occupe) return;
        if (!Options.CanLock(_now()))
            foreach (var s in Planning?.AllSessions.Where(s => s.StartsAt <= _now() && _now() < s.EndsAt) ?? [])
                _sansVerrouAuto.Add(s.Id);
        var action = SessionScheduler.Decide(Planning, _planLu, _now(), _etat.Handled, _etat.Warned, Options);
        if (action is { Kind: ActionKind.Start } && _sansVerrouAuto.Contains(action.Session!.Id))
            action = action with { Kind = ActionKind.OfferStart };
        if (action.Session is { } enAttente && enAttente.Id == _attente?.Session.Id) return;
        switch (action.Kind)
        {
            case ActionKind.Warn:
                _etat.MarkWarned(action.Session!.Id, _now());
                _ecran.Prevenir("Séance bientôt", $"À {action.Session.StartsAt.ToLocalTime():HH:mm}.");
                break;
            case ActionKind.Start:
                await CommencerAsync(action.Session!);
                break;
            case ActionKind.OfferStart when _proposees.Add(action.Session!.Id):
                Proposition = action.Session;
                _ecran.Prevenir("C'est l'heure de ta séance", "Ouvre Nemo pour la lancer.");
                _ecran.Rafraichir();
                break;
        }
        await PreparerAsync();
    }

    /// <summary>La séance du prochain créneau, demandée d'avance au serveur (la routine l'écrit).</summary>
    private async Task PreparerAsync()
    {
        if (PreparePolicy.Target(Planning, _planLu, _now(), _etat.Handled, Options) is not { } cible) return;
        var actuelle = _etat.LoadPrepared();
        if (!PreparePolicy.ShouldPrepare(cible, actuelle, _now())) return;
        var serveur = await Slots.PrepareAsync(_api, cible.Id);
        _etat.SavePrepared(serveur is { Ready: true, ExerciseUrl: { Length: > 0 } url }
            ? new PreparedSession(cible.Id, url)
            : PreparePolicy.Deferred(cible.Id, actuelle, _now()));
    }

    private async Task<(string? Url, bool Faite)> ChercherAsync(PlanSession session, string? reprise)
    {
        string? creneau = null;
        if (reprise is null)
        {
            var action = SlotPolicy.Decide(await Slots.GetAsync(_api, session.Id, _etat.DeviceId));
            if (action.Kind == SlotActionKind.Skip) return (null, true);
            creneau = action.Url;
        }
        var prete = PreparePolicy.ReadyUrl(_etat.LoadPrepared(), session.Id);
        string? inachevee = null;
        if (reprise is null && creneau is null && prete is null)
        {
            try { inachevee = await _api.GetUnfinishedSessionUrlAsync(); }
            catch (NemoApiException ex) { Journal.Ecrire("Séance inachevée non lue : " + ex.Message); }
        }
        return (LockGate.Playable(reprise, creneau, prete, inachevee, null, false, _now(), TimeSpan.Zero), false);
    }

    private async Task AttendreAsync()
    {
        var (session, preavis, url) = _attente!.Value;
        if (_etat.Handled.Contains(session.Id) || !Options.CanLock(_now()))
        {
            _attente = null;
            return;
        }
        if (url is null)
        {
            var trouve = await ChercherAsync(session, null);
            if (trouve.Faite)
            {
                Traiter(session);
                _attente = null;
                return;
            }
            url = trouve.Url;
            _attente = (session, preavis, url);
        }
        switch (LockGate.Waiting(url is not null, preavis, _now(), session.EndsAt))
        {
            case GateStep.Announce:
                _attente = (session, _now(), url);
                _ecran.Prevenir("Séance prête", "Blocage dans 1 minute.");
                break;
            case GateStep.Lock:
                _attente = null;
                await CommencerAsync(session, url);
                break;
            case GateStep.GiveUp:
                _attente = null;
                Traiter(session);
                Journal.Ecrire($"Créneau {session.Id} passé sans séance.");
                break;
        }
    }

    private void Traiter(PlanSession session)
    {
        _etat.MarkHandled(session.Id, _now());
        if (Proposition?.Id == session.Id) Proposition = null;
        _ecran.Rafraichir();
    }

    /// <summary>Ouvre la séance du créneau : sous verrou si tout le permet, sinon sans, sans clic de plus.</summary>
    public async Task CommencerAsync(PlanSession session, string? reprise = null)
    {
        if (_occupe) return;
        _occupe = true;
        var bail = false;
        try
        {
            session = SessionDuration.Bounded(session);
            var trouve = await ChercherAsync(session, reprise);
            if (trouve.Faite) { Traiter(session); return; }
            var url = trouve.Url;
            if (!Options.CanLock(_now()))
            {
                if (url is null) { _ecran.Prevenir("Nemo", "Ta séance n'est pas encore prête."); return; }
                Libre(session, url, "verrou éteint");
                return;
            }
            if (url is not null && SessionStatusPolicy.ExerciseIdOf(url) is { } id
                && (await SessionStatuses.GetAsync(_api, id))?.Confirmed == true
                && Slots.ConfirmedDone(await Slots.DoneAsync(_api, session.Id, _etat.DeviceId, id)))
            {
                Traiter(session);
                _etat.ClearResumable();
                return;
            }
            if (LockGate.AtSlot(url is not null, session.EndsAt - _now()) != GateStep.Lock)
            {
                if (LockGate.AtSlot(false, session.EndsAt - _now()) == GateStep.GiveUp) Traiter(session);
                else if (_attente?.Session.Id != session.Id)
                {
                    _attente = (session, null, null);
                    _ecran.Prevenir("Séance en préparation", "PC libre en attendant.");
                }
                return;
            }

            var verrou = new LockSession(session, _now());
            var reponse = await LockLease.AcquireAsync(_api, session.Id, _etat.DeviceId, verrou.EndsAt);
            bail = reponse.Acquired;
            if (!reponse.ShouldLock || !verrou.ApplyLease(reponse.Until, _now()))
            {
                Libre(session, url!, reponse.DeniedMessage);
                return;
            }
            if (!await LockHeartbeat.SendAsync(_api, session.Id, _etat.DeviceId))
            {
                Libre(session, url!, "signe de vie refusé");
                return;
            }

            _etat.SaveResumable(new ResumableSession(session, url!, _now(), _config.ServerUrl));
            using var arret = new CancellationTokenSource();
            var perdu = false;
            var battements = Battements(session.Id, arret.Token, () => perdu = true);
            var porte = new Verrou(_api, _etat, verrou, url!, _now, () => !perdu, reprise is not null);
            Verrouille = true;
            LockEnd fin;
            try { fin = await _ecran.VerrouillerAsync(porte); }
            finally
            {
                Verrouille = false;
                arret.Cancel();
                await battements;
            }
            Traiter(session);
            _etat.ClearResumable();
            Journal.Ecrire($"Créneau {session.Id} : fin du verrou ({fin}).");
            if (fin == LockEnd.Completed && !verrou.FinishedElsewhere)
                await Slots.DoneAsync(_api, session.Id, _etat.DeviceId, porte.ExerciceFini);
            else if (fin == LockEnd.Failed)
                _ecran.Prevenir("Nemo", "Page impossible à afficher : PC libéré.");
            else if (fin == LockEnd.AuthorityLost)
                _ecran.Prevenir("Nemo", "Verrou levé : ta séance continue.");
        }
        finally
        {
            if (bail) await LockLease.ReleaseAsync(_api, session.Id, _etat.DeviceId);
            _occupe = false;
            _ecran.Rafraichir();
        }
    }

    private async Task Battements(string sessionId, CancellationToken arret, Action perdu)
    {
        if (!await LockHeartbeat.RunAsync(_api, sessionId, _etat.DeviceId, arret) && !arret.IsCancellationRequested)
            perdu();
    }

    private void Libre(PlanSession session, string url, string pourquoi)
    {
        Journal.Ecrire($"Créneau {session.Id} : {pourquoi} — séance sans verrou.");
        Traiter(session);
        _etat.ClearResumable();
        _ecran.Ouvrir(url, exercice => _ = TerminerLibreAsync(session.Id, exercice));
    }

    /// <summary>Séance libre finie et confirmée : faite ici vaut faite sur les autres appareils.</summary>
    public async Task TerminerLibreAsync(string sessionId, string exercice)
    {
        if ((await SessionStatuses.GetAsync(_api, exercice))?.Confirmed == true)
            await Slots.DoneAsync(_api, sessionId, _etat.DeviceId, exercice);
    }
}
