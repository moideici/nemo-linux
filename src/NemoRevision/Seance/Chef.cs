using NemoPc.Core.Api;
using NemoPc.Core.Locking;
using NemoPc.Core.Models;
using NemoPc.Core.Remote;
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
    void Ouvrir(string url, int minutes, Action<string> fini);
    /// <summary>Charge la page sans la montrer, pour qu'elle reste disponible hors ligne.</summary>
    Task<bool> PrechargerAsync(string url);
    void Rafraichir();
    /// <summary>Une fenêtre de séance sans verrou est encore ouverte.</summary>
    bool SeanceLibre { get; }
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
    private static readonly TimeSpan ReserveValable = TimeSpan.FromDays(7);
    private DateTimeOffset _reserveVue;
    private bool _enReserve;
    private readonly ConfigRevisions _revisions = new();
    private DateTimeOffset _synchro;
    private bool _enSynchro, _synchroEnPanne;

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
        await ReserverAsync();
    }

    /// <summary>
    /// Une séance de secours de 20 minutes, gardée pour le jour où rien d'autre n'est prêt. Demandée au
    /// serveur sans IA (notions à revoir) : ce PC ne génère rien.
    /// </summary>
    public async Task ReserverAsync()
    {
        if (_enReserve || _now() - _reserveVue < TimeSpan.FromHours(1)) return;
        _enReserve = true;
        _reserveVue = _now();
        try
        {
            var reserve = _etat.LoadReserveExercise();
            var jouee = await JoueeAsync(reserve);
            var etape = ReservePolicy.Next(reserve, jouee, _now());
            if (etape == ReserveStep.Keep) return;
            if (etape == ReserveStep.Fetch)
            {
                try
                {
                    var recue = await _api.StartSessionAsync(20, noAi: true);
                    if (recue.Kind == "none" || string.IsNullOrEmpty(recue.ExerciseUrl))
                    {
                        if (jouee || reserve is not { Cached: false }) return;
                    }
                    else
                    {
                        reserve = new ReserveExercise(recue.ExerciseUrl, _now(), Cached: false);
                        _etat.SaveReserveExercise(reserve);
                    }
                }
                catch (NemoApiException ex)
                {
                    Journal.Ecrire("Réserve non rafraîchie : " + ex.Message);
                    return;
                }
            }
            if (reserve is not null && await _ecran.PrechargerAsync(reserve.ExerciseUrl))
            {
                _etat.SaveReserveExercise(reserve with { Cached = true });
                Journal.Ecrire("Séance de réserve prête hors ligne.");
            }
        }
        finally { _enReserve = false; }
    }

    private async Task<bool> JoueeAsync(ReserveExercise? reserve) =>
        SessionStatusPolicy.ExerciseIdOf(reserve?.ExerciseUrl) is { } id
        && (await SessionStatuses.GetAsync(_api, id))?.SinceCompletedMs is not null;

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
        var reserve = _etat.LoadReserveExercise();
        var rien = reprise is null && creneau is null && prete is null && inachevee is null;
        var jouee = rien && await JoueeAsync(reserve);
        return (LockGate.Playable(reprise, creneau, prete, inachevee, reserve, jouee, _now(), ReserveValable), false);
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
    /// <param name="demandee">Demandée depuis le site : elle ignore la pause, jamais le choix « bloquer ».</param>
    public async Task CommencerAsync(PlanSession session, string? reprise = null, bool demandee = false, Action? lancee = null)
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
            if (demandee) url ??= await DemanderAsync(session.Id);
            if (demandee ? !_etat.SessionLockOptIn : !Options.CanLock(_now()))
            {
                if (url is null) { _ecran.Prevenir("Nemo", "Ta séance n'est pas encore prête."); return; }
                Libre(session, url, "verrou éteint");
                lancee?.Invoke();
                return;
            }
            if (demandee && url is null) { _ecran.Prevenir("Nemo", "Ta séance n'est pas encore prête."); return; }
            if (url is not null && SessionStatusPolicy.ExerciseIdOf(url) is { } id
                && (await SessionStatuses.GetAsync(_api, id))?.Confirmed == true
                && Slots.ConfirmedDone(await Slots.DoneAsync(_api, session.Id, _etat.DeviceId, id)))
            {
                Traiter(session);
                _etat.ClearResumable();
                return;
            }
            if (!demandee && LockGate.AtSlot(url is not null, session.EndsAt - _now()) != GateStep.Lock)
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
            var reponse = await LockLease.AcquireAsync(_api, session.Id, _etat.DeviceId, verrou.EndsAt, manual: demandee);
            bail = reponse.Acquired;
            if (!reponse.ShouldLock || !verrou.ApplyLease(reponse.Until, _now()))
            {
                Libre(session, url!, reponse.DeniedMessage);
                lancee?.Invoke();
                return;
            }
            if (!await LockHeartbeat.SendAsync(_api, session.Id, _etat.DeviceId))
            {
                Libre(session, url!, "signe de vie refusé");
                lancee?.Invoke();
                return;
            }

            _etat.SaveResumable(new ResumableSession(session, url!, _now(), _config.ServerUrl));
            using var arret = new CancellationTokenSource();
            var perdu = false;
            var battements = Battements(session.Id, arret.Token, () => perdu = true);
            var porte = new Verrou(_api, _etat, verrou, url!, _now, () => !perdu, reprise is not null);
            Verrouille = true;
            lancee?.Invoke();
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

    private PcState Etat() => RemoteStartPolicy.StateOf(Verrouille, _occupe, _ecran.SeanceLibre);

    /// <summary>
    /// « Ce PC est là » (le site l'affiche), l'interrupteur et la pause appliqués tout de suite, le
    /// planning relu quand il change, et la demande « Commencer sur le PC ». Silencieux en cas de panne.
    /// </summary>
    public async Task SynchroniserAsync(string version)
    {
        var cadence = SyncSchedule.Next(_now(), Verrouille || _occupe || _ecran.SeanceLibre, Planning?.AllSessions ?? []);
        if (_enSynchro || _now() - _synchro < cadence - TimeSpan.FromSeconds(1)) return;
        _enSynchro = true;
        _synchro = _now();
        try
        {
            var reponse = await _api.SyncAsync(Etat().ToWire(), version, _etat.DeviceId);
            _synchroEnPanne = false;
            if (LockSwitch.Differs(Options, _etat.SessionLockOptIn, reponse.LockEnabled, reponse.PausedUntil))
            {
                Options = LockSwitch.Follow(Options, reponse.LockEnabled, reponse.PausedUntil);
                _etat.SetSessionLockOptIn(reponse.LockEnabled);
                _etat.SaveLockPrefs(new LockPrefs(reponse.LockEnabled, reponse.PausedUntil));
                _ecran.Rafraichir();
            }
            // Pas attendue : un verrou demandé dure des minutes, la présence doit continuer.
            if (reponse.Request is { } demande) Demande = RepondreAsync(demande);
            var (planChange, focusChange) = _revisions.Observe(reponse.PlanRev, reponse.FocusRev);
            if (focusChange) ConcentrationChangee?.Invoke();
            if (planChange) await RelireAsync();
        }
        catch (NemoApiException ex)
        {
            if (!_synchroEnPanne) Journal.Ecrire("Synchronisation impossible : " + ex.Message);
            _synchroEnPanne = true;
        }
        finally { _enSynchro = false; }
    }

    public event Action? ConcentrationChangee;

    /// <summary>La demande du site en cours de traitement (les essais l'attendent).</summary>
    public Task Demande { get; private set; } = Task.CompletedTask;

    /// <summary>La séance que le serveur sait fournir tout de suite, sinon null.</summary>
    private async Task<string?> DemanderAsync(string sessionId) =>
        await Slots.PrepareAsync(_api, sessionId) is { Ready: true, ExerciseUrl: { Length: > 0 } url } ? url : null;

    private async Task RepondreAsync(RemoteStartRequest demande)
    {
        var repondu = false;
        Task Accuser(string etat, string? raison = null, string? detail = null)
        {
            repondu = true;
            return AccuserAsync(demande.Id, etat, raison, detail);
        }
        try
        {
            var decision = RemoteStartPolicy.Decide(Etat(), demande, _etat.SessionLockOptIn);
            Journal.Ecrire($"Demande du site : {demande.Minutes} min, {(demande.Lock ? "avec" : "sans")} verrou → {decision.Kind}.");
            if (decision.Kind == RemoteStartKind.Refuse)
            {
                await Accuser(RemoteAck.Refused, decision.Reason);
                return;
            }
            var session = RemoteStartPolicy.BuildSession(demande, _now());
            if (decision.Kind == RemoteStartKind.StartLocked)
                await CommencerAsync(session, demandee: true, lancee: () => _ = Accuser(RemoteAck.Started));
            else if (await OuvrirLibreAsync(session, "demandée sans verrou"))
                await Accuser(RemoteAck.Started);
            if (!repondu) await Accuser(RemoteAck.Refused, RemoteAck.Error, "Aucune séance prête.");
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Demande du site : " + ex);
            if (!repondu) await Accuser(RemoteAck.Refused, RemoteAck.Error, "Le démarrage a échoué.");
        }
    }

    private async Task<bool> OuvrirLibreAsync(PlanSession session, string pourquoi)
    {
        _occupe = true;
        try
        {
            var url = (await ChercherAsync(session, null)).Url ?? await DemanderAsync(session.Id);
            if (url is null) return false;
            Libre(session, url, pourquoi);
            return true;
        }
        finally { _occupe = false; }
    }

    /// <summary>« Réviser maintenant » : sans blocage, avec une séance que le serveur a déjà. Rend la phrase à montrer.</summary>
    public async Task<string?> ReviserAsync()
    {
        if (_occupe || Verrouille) return "Une séance est déjà en cours.";
        var session = RemoteStartPolicy.BuildSession(
            new RemoteStartRequest { Id = Guid.NewGuid().ToString("N"), Minutes = SessionDuration.MaxMinutes }, _now());
        try
        {
            return await OuvrirLibreAsync(session, "révision libre") ? null : "Aucune séance prête pour l'instant.";
        }
        catch (NemoApiException ex) { return UserMessage.From(ex); }
    }

    private async Task AccuserAsync(string id, string etat, string? raison, string? detail)
    {
        try { await _api.AckAsync(id, etat, raison, detail); }
        catch (NemoApiException ex) { Journal.Ecrire("Accusé non reçu : " + ex.Message); }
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
        _ecran.Ouvrir(url, SessionDuration.Bounded(session).Minutes, exercice => _ = TerminerLibreAsync(session.Id, exercice));
    }

    /// <summary>Séance libre finie et confirmée : faite ici vaut faite sur les autres appareils.</summary>
    public async Task TerminerLibreAsync(string sessionId, string exercice)
    {
        if ((await SessionStatuses.GetAsync(_api, exercice))?.Confirmed == true)
            await Slots.DoneAsync(_api, sessionId, _etat.DeviceId, exercice);
    }
}
