using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NemoPc.Core.Api;
using NemoPc.Core.EcoleDirecte;
using NemoPc.Core.Locking;
using NemoPc.Core.Models;
using NemoPc.Core.Storage;
using NemoRevision.Blocage;
using NemoRevision.Seance;
using NemoRevision.Systeme;
using NemoRevision.Ui;

namespace NemoRevision.Tests;

/// <summary>L'enchaînement, face à un faux serveur et un faux écran. Aucun réseau.</summary>
public sealed class ChefTests : IDisposable
{
    private const string Exercice = "0123456789abcdef";
    private readonly string _dossier = Directory.CreateTempSubdirectory("nemo-essai-").FullName;
    private DateTimeOffset _heure = new(2027, 1, 4, 18, 0, 0, TimeSpan.Zero);

    public void Dispose() => Directory.Delete(_dossier, true);

    private sealed class Serveur : HttpMessageHandler
    {
        public readonly List<string> Appels = [];
        public Func<string, object?> Repondre = _ => null;
        public readonly List<string> Corps = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var chemin = request.RequestUri!.AbsolutePath;
            lock (Appels) Appels.Add($"{request.Method} {chemin}");
            if (request.Content is not null) Corps.Add(chemin + " " + request.Content.ReadAsStringAsync(ct).Result);
            return Task.FromResult(Repondre(chemin) is { } corps
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(corps, Plan.Json), Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{}") });
        }
    }

    private sealed class Ecran : IEcran
    {
        public readonly List<string> Vu = [];
        public LockEnd Fin = LockEnd.Completed;
        public void Prevenir(string titre, string texte) => Vu.Add("préavis " + titre);
        public Task<LockEnd> VerrouillerAsync(Verrou verrou) { Vu.Add("verrou " + verrou.Url); return Task.FromResult(Fin); }
        public void Ouvrir(string url, int minutes, Action<string> fini) => Vu.Add("libre " + url);
        public bool Precharge = true;
        public Task<bool> PrechargerAsync(string url) { Vu.Add("réserve " + url); return Task.FromResult(Precharge); }
        public void Rafraichir() { }
        public bool SeanceLibre { get; set; }
    }

    private const string Url = "https://nemo.test/exercise/" + Exercice;

    private PlanSession Creneau => new() { Id = "s1", Minutes = 30, StartsAt = _heure, EndsAt = _heure.AddMinutes(30) };

    private (Chef, Serveur, Ecran, StateStore) Monter(bool verrouServeur, object? creneau, object? bail = null)
    {
        var serveur = new Serveur();
        serveur.Repondre = chemin => chemin switch
        {
            "/api/plan" => new Plan { Reliable = true, Days = [new PlanDay { Date = "2027-01-04", Sessions = [Creneau] }] },
            "/api/plan/config" => new PlanConfig { Settings = new() { LockEnabled = verrouServeur } },
            "/api/slot" => creneau,
            "/api/lock/lease" => bail,
            "/api/lock/heartbeat" => new { ok = true },
            "/api/lock/release" => new { released = true },
            _ => null,
        };
        var etat = new StateStore(Path.Combine(_dossier, "etat.json"));
        var config = new AppConfig("https://nemo.test", "nm_essai");
        var ecran = new Ecran();
        var chef = new Chef(new NemoApiClient(new HttpClient(serveur), config), config, etat,
            new PlanCache(Path.Combine(_dossier, "plan.json")), ecran, () => _heure);
        return (chef, serveur, ecran, etat);
    }

    private static object Pret => new { sessionId = "s1", role = "waiter", exerciseUrl = Url, done = false };

    [Fact]
    public async Task Verrou_eteint_on_propose_puis_on_ouvre_sans_bloquer()
    {
        var (chef, serveur, ecran, etat) = Monter(false, Pret);
        await chef.BattreAsync();
        Assert.Equal("s1", chef.Proposition?.Id);
        await chef.CommencerAsync(chef.Proposition!);
        Assert.Contains("libre " + Url, ecran.Vu);
        Assert.DoesNotContain(serveur.Appels, a => a.Contains("/api/lock/"));
        Assert.Contains("s1", etat.Handled);
    }

    [Fact]
    public async Task Avec_bail_on_verrouille_puis_on_rend_le_bail()
    {
        var (chef, serveur, ecran, etat) = Monter(true, Pret, new { granted = true, until = _heure.AddMinutes(30) });
        await chef.BattreAsync();
        Assert.Contains("verrou " + Url, ecran.Vu);
        Assert.Contains("POST /api/lock/release", serveur.Appels);
        Assert.Contains("POST /api/slot/done", serveur.Appels);
        Assert.Null(etat.LoadResumable());
    }

    [Fact]
    public async Task Bail_refuse_la_seance_s_ouvre_sans_verrou()
    {
        var (chef, _, ecran, _) = Monter(true, Pret, new { granted = false, holder = new { device = "phone", deviceId = "x" } });
        await chef.BattreAsync();
        Assert.Equal(["libre " + Url], ecran.Vu);
    }

    [Fact]
    public async Task Sans_seance_prete_le_PC_reste_libre()
    {
        var (chef, serveur, ecran, etat) = Monter(true, new { sessionId = "s1", role = "waiter", done = false });
        await chef.BattreAsync();
        Assert.Equal(["préavis Séance en préparation"], ecran.Vu);
        Assert.DoesNotContain(serveur.Appels, a => a.Contains("/api/lock/"));
        Assert.DoesNotContain("s1", etat.Handled);
    }

    [Theory]
    [InlineData(true, LockEnd.Completed)]
    [InlineData(false, LockEnd.None)]
    public async Task Seule_la_confirmation_du_serveur_libere(bool confirmee, LockEnd attendu)
    {
        var serveur = new Serveur
        {
            Repondre = _ => new SessionStatus(1, Exercice, confirmee, true, true, null, 0, "s1", _heure),
        };
        var api = new NemoApiClient(new HttpClient(serveur), new AppConfig("https://nemo.test", "nm_essai"));
        var verrou = new Verrou(api, new StateStore(Path.Combine(_dossier, "etat.json")),
            new LockSession(Creneau, _heure), Url, () => _heure);
        verrou.Recevoir(new MessagePage("resultPosted", Exercice), Url);
        Assert.Equal(attendu, await verrou.AvancerAsync());
    }

    private Verrou NouveauVerrou(Serveur serveur) => new(
        new NemoApiClient(new HttpClient(serveur), new AppConfig("https://nemo.test", "nm_essai")),
        new StateStore(Path.Combine(_dossier, "etat.json")), new LockSession(Creneau, _heure), Url, () => _heure);

    [Fact]
    public async Task Composant_web_qui_ne_demarre_pas_libere_le_PC()
    {
        var verrou = NouveauVerrou(new Serveur());
        _heure += Verrou.DemarrageMax - TimeSpan.FromSeconds(1);
        Assert.Equal(LockEnd.None, await verrou.AvancerAsync());
        _heure += TimeSpan.FromSeconds(1);
        Assert.Equal(LockEnd.Failed, await verrou.AvancerAsync());
    }

    [Fact]
    public async Task Page_injoignable_on_reessaie_sans_liberer()
    {
        var verrou = NouveauVerrou(new Serveur());
        verrou.ComposantPret();
        verrou.PageChargee(false);
        Assert.True(verrou.PageInjoignable);
        Assert.False(verrou.DoitRecharger());
        _heure += TimeSpan.FromMinutes(1);
        Assert.Equal(LockEnd.None, await verrou.AvancerAsync());
        Assert.True(verrou.DoitRecharger());
        Assert.False(verrou.DoitRecharger());
        verrou.PageChargee(true);
        _heure += TimeSpan.FromMinutes(1);
        Assert.False(verrou.DoitRecharger());
    }

    [Theory]
    [InlineData(true, LockEnd.Completed)]
    [InlineData(false, LockEnd.None)]
    public async Task Faite_sur_un_autre_appareil_libere_si_confirmee(bool confirmee, LockEnd attendu)
    {
        var serveur = new Serveur
        {
            Repondre = _ => new { sessionId = "s1", done = true, confirmed = confirmee, sinceConfirmedMs = 1000, doneBy = "telephone" },
        };
        var verrou = NouveauVerrou(serveur);
        verrou.ComposantPret();
        _heure += NemoPc.Core.Api.SlotPolicy.DoneCheck;
        Assert.Equal(attendu, await verrou.AvancerAsync());
    }

    [Fact]
    public void La_securite_coupe_si_l_interface_se_tait_ou_si_le_verrou_dure_trop()
    {
        long t = 1000;
        var coupures = 0;
        var garde = new Garde(() => t, () => coupures++);
        garde.Armer(TimeSpan.FromMinutes(30));
        garde.Verifier();
        Assert.Equal(0, coupures);
        t += (long)Garde.Silence.TotalMilliseconds;
        garde.Verifier();
        Assert.Equal(1, coupures);
        t += (long)TimeSpan.FromMinutes(31).TotalMilliseconds;
        garde.Battre();
        garde.Verifier();
        Assert.Equal(2, coupures);
        garde.Desarmer();
        garde.Verifier();
        Assert.Equal(2, coupures);
    }

    [Fact]
    public async Task EcoleDirecte_est_lue_apres_le_demarrage_et_apres_une_veille_sans_insister()
    {
        var store = new EdAccountStore(Path.Combine(_dossier, "ed.json"), new CleLocale(Path.Combine(_dossier, "cle")));
        store.SaveAccount(new EdAccount("eleve", "secret", null));
        var refus = new Refus();
        var service = new EdService(() => new EdClient(refus, "https://faux.test/v3"), store,
            (_, _) => Task.FromResult(new EdPushResult(true)), _ => Task.FromResult(new EdPushResult(true)), () => _heure);
        var dit = new List<string>();
        var lecture = new LectureEcole(service, (titre, _) => dit.Add(titre), () => _heure);

        await lecture.BattreAsync();
        Assert.Equal(0, refus.Appels);
        _heure += TimeSpan.FromSeconds(15);
        await lecture.BattreAsync();
        Assert.Equal(1, refus.Appels);
        Assert.Single(dit);
        // Un réveil une heure plus tard : la pause qui suit un refus (403) tient toujours.
        _heure += TimeSpan.FromHours(1);
        await lecture.BattreAsync();
        _heure += TimeSpan.FromSeconds(15);
        await lecture.BattreAsync();
        Assert.Equal(1, refus.Appels);
        Assert.Single(dit);
    }

    private sealed class Refus : HttpMessageHandler
    {
        public int Appels;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Appels++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("") });
        }
    }

    private static object Demande(bool verrou) => new
    {
        serverTime = "2027-01-04T18:00:00Z", lockEnabled = false,
        request = new { id = "abcdefgh1234", minutes = 20, @lock = verrou, requestedAt = "2027-01-04T18:00:00Z" },
    };

    [Theory]
    [InlineData(false, true, "started")]
    [InlineData(true, true, "busy")]
    [InlineData(false, false, "Aucune")]
    public async Task Commencer_sur_le_PC_depuis_le_site(bool occupe, bool prete, string attendu)
    {
        var (chef, serveur, ecran, _) = Monter(false, null);
        ecran.SeanceLibre = occupe;
        var base_ = serveur.Repondre;
        serveur.Repondre = chemin => chemin switch
        {
            "/api/pc/sync" => Demande(verrou: true),
            "/api/pc/ack" => new { ok = true },
            "/api/slot/prepare" => prete ? new { ready = true, exerciseUrl = Url } : new { ready = false, exerciseUrl = "" },
            _ => base_(chemin),
        };
        await chef.SynchroniserAsync("essai");
        await chef.Demande;
        Assert.Contains(attendu, serveur.Corps.Single(c => c.StartsWith("/api/pc/ack")));
        // Verrou éteint sur ce PC : jamais de verrou, même demandé.
        Assert.DoesNotContain(ecran.Vu, v => v.StartsWith("verrou"));
        Assert.Equal(!occupe && prete, ecran.Vu.Contains("libre " + Url));
    }

    [Theory]
    [InlineData(true, true, -1, 0, Relance.Choix.Attendre)]
    [InlineData(true, false, -1, 0, Relance.Choix.Relancer)]
    [InlineData(true, false, -1, Relance.Maximum, Relance.Choix.Abandonner)]
    [InlineData(true, false, 1, 0, Relance.Choix.Abandonner)]
    [InlineData(false, false, -1, 0, Relance.Choix.Abandonner)]
    public void Relance_seulement_pendant_un_verrou_et_pas_sans_fin(bool notee, bool vivante, int minutesApresLaFin, int faites, Relance.Choix attendu) =>
        Assert.Equal(attendu, Relance.Decider(notee, vivante, _heure.AddMinutes(minutesApresLaFin), _heure, faites));

    [Fact]
    public async Task Reviser_maintenant_ouvre_sans_verrou_meme_interrupteur_allume()
    {
        var (chef, serveur, ecran, _) = Monter(true, Pret);
        Assert.Null(await chef.ReviserAsync());
        Assert.Equal(["libre " + Url], ecran.Vu);
        Assert.DoesNotContain(serveur.Appels, a => a.Contains("/api/lock/"));
    }

    [Fact]
    public void Le_service_n_ecrit_que_des_domaines_valides_et_rend_le_fichier_tel_quel()
    {
        var hosts = Path.Combine(_dossier, "hosts");
        File.WriteAllText(hosts, "127.0.0.1 localhost\n");
        var service = new Service(new Chemins(hosts, Path.Combine(_dossier, "s"), _dossier), 1000);
        var firefox = Path.Combine(_dossier, "firefox/policies/policies.json");

        service.Appliquer(["youtube.com"]);
        Assert.Contains("127.0.0.1 youtube.com", File.ReadAllLines(hosts));
        Assert.Contains("::1 youtube.com", File.ReadAllLines(hosts));
        Assert.True(File.Exists(firefox));
        service.Appliquer([]);
        Assert.Equal(["127.0.0.1 localhost"], File.ReadAllLines(hosts));
        Assert.False(File.Exists(firefox));

        File.WriteAllText(firefox, "{\"policies\":{}}");
        service.Appliquer(["youtube.com"]);
        Assert.Equal("{\"policies\":{}}", File.ReadAllText(firefox));
    }

    [Fact]
    public async Task Le_service_repond_sur_sa_prise_et_debloque_en_s_arretant()
    {
        var hosts = Path.Combine(_dossier, "hosts");
        File.WriteAllText(hosts, "127.0.0.1 localhost\n");
        var prise = Path.Combine(_dossier, "s");
        var moi = uint.Parse(File.ReadAllLines("/proc/self/status").Single(l => l.StartsWith("Uid:")).Split('\t')[1]);
        using var arret = new CancellationTokenSource();
        var service = new Service(new Chemins(hosts, prise, _dossier), moi).TournerAsync(arret.Token);
        for (var i = 0; i < 100 && !File.Exists(prise); i++) await Task.Delay(20);

        Assert.True(await Client.EnvoyerAsync(prise, ["youtube.com", "pas un domaine", "x\n10.0.0.1 banque.fr"]));
        Assert.Contains("127.0.0.1 youtube.com", File.ReadAllLines(hosts));
        Assert.DoesNotContain(File.ReadAllLines(hosts), l => l.Contains("10.0.0.1"));
        arret.Cancel();
        await service;
        Assert.Equal(["127.0.0.1 localhost"], File.ReadAllLines(hosts));
        Assert.False(await Client.EnvoyerAsync(prise, []));
    }

    [Fact]
    public async Task Concentration_bloque_dans_son_creneau_sauf_en_verrou_et_en_pause()
    {
        var serveur = new Serveur
        {
            Repondre = chemin => chemin == "/api/focus/config" ? new
            {
                rules = new { exclusion = new[] { new { value = "youtube.com" }, new { value = "nemo.test" } }, inclusion = Array.Empty<object>() },
                zones = new[] { new { mode = "exclusion", days = new[] { 1 }, start = "17:00", end = "19:00" } },
            } : chemin == "/api/emergency/use" ? new { granted = true, remaining = 1, minutes = 5 } : null,
        };
        var envois = new List<string>();
        var verrouille = false;
        var mode = new Concentration(new NemoApiClient(new HttpClient(serveur), new AppConfig("https://nemo.test", "nm_essai")),
            new StateStore(Path.Combine(_dossier, "etat.json")),
            d => { envois.Add(string.Join(",", d)); return Task.FromResult(true); }, () => verrouille, "https://nemo.test", (_, _) => { }, () => _heure);

        await mode.BattreAsync();
        Assert.Contains("youtube.com", envois[^1]);
        Assert.DoesNotContain("nemo.test", envois[^1]);
        verrouille = true;
        await mode.BattreAsync();
        Assert.Equal("", envois[^1]);
        verrouille = false;
        await mode.BattreAsync();
        Assert.Null(await mode.PauseAsync());
        Assert.Equal("", envois[^1]);
        _heure += TimeSpan.FromMinutes(6);
        await mode.BattreAsync();
        Assert.Contains("youtube.com", envois[^1]);
        _heure += TimeSpan.FromHours(2);
        await mode.BattreAsync();
        Assert.Equal("", envois[^1]);
    }

    [Fact]
    public async Task La_reserve_est_gardee_une_fois_chargee_et_sert_quand_rien_d_autre_n_est_pret()
    {
        var (chef, serveur, ecran, etat) = Monter(false, new { sessionId = "s1", role = "waiter", done = false });
        var avant = serveur.Repondre;
        serveur.Repondre = chemin => chemin == "/api/plan/start" ? new { kind = "session", exerciseUrl = Url } : avant(chemin);
        await chef.ReserverAsync();
        Assert.True(etat.LoadReserveExercise()!.Cached);
        Assert.Contains("réserve " + Url, ecran.Vu);
        serveur.Repondre = _ => null; // hors ligne
        Assert.Null(await chef.ReviserAsync());
        Assert.Contains("libre " + Url, ecran.Vu);
    }

    [Fact]
    public async Task Une_limite_atteinte_ferme_l_application_et_bloque_le_site()
    {
        var serveur = new Serveur
        {
            Repondre = chemin => chemin == "/api/focus/config" ? new
            {
                limits = new[]
                {
                    new { id = "a", kind = "app", label = "Jeu", value = "jeu.exe", minutes = 1 },
                    new { id = "s", kind = "site", label = "Video", value = "youtube.com", minutes = 1 },
                },
            } : null,
        };
        var fenetres = new List<FenetreOuverte>
        {
            new(1, 10, "Jeu", ["jeu"], false),
            new(2, 11, "Un clip - YouTube - Navigateur", ["firefox"], true),
        };
        var fermees = new List<nint>();
        var envois = new List<string>();
        var mode = new Concentration(new NemoApiClient(new HttpClient(serveur), new AppConfig("https://nemo.test", "nm_essai")),
            new StateStore(Path.Combine(_dossier, "etat.json")),
            d => { envois.Add(string.Join(",", d)); return Task.FromResult(true); }, () => false, "https://nemo.test", (_, _) => { }, () => _heure,
            new Bureautique(() => fenetres, f => fermees.Add(f.Id), () => false));
        for (var i = 0; i < 15; i++)
        {
            await mode.BattreAsync();
            _heure += TimeSpan.FromSeconds(5);
        }
        Assert.Contains((nint)1, fermees);
        Assert.DoesNotContain((nint)2, fermees);
        Assert.Contains("youtube.com", envois[^1]);
    }

    [Fact]
    public void Mode_ecole_ne_touche_ni_au_bureau_ni_a_la_liste_et_rien_si_la_liste_est_vide()
    {
        var fenetres = new List<FenetreOuverte>
        {
            new(1, 1, "", ["xfce4-panel"], false), new(2, 2, "", ["Navigator", "firefox"], false),
            new(3, 3, "", ["jeu"], false), new(4, 4, "", ["nemo-revision"], false),
        };
        Assert.Equal([(nint)3], Applications.HorsListe(fenetres, ["firefox.exe"]).Select(f => f.Id));
        Assert.Empty(Applications.HorsListe(fenetres, []));
    }

    [Fact]
    public async Task Une_fin_annoncee_pour_un_autre_exercice_est_ignoree()
    {
        var serveur = new Serveur();
        var api = new NemoApiClient(new HttpClient(serveur), new AppConfig("https://nemo.test", "nm_essai"));
        var verrou = new Verrou(api, new StateStore(Path.Combine(_dossier, "etat.json")),
            new LockSession(Creneau, _heure), Url, () => _heure);
        verrou.Recevoir(new MessagePage("resultPosted", "ffffffffffffffff"), Url);
        await verrou.AvancerAsync();
        Assert.Empty(serveur.Appels);
    }

    [Fact]
    public void Le_jeton_n_est_pas_en_clair_et_une_retouche_est_refusee()
    {
        var cle = new CleLocale(Path.Combine(_dossier, "cle"));
        var chiffre = cle.Protect("nm_secret"u8.ToArray());
        Assert.Equal("nm_secret"u8.ToArray(), new CleLocale(Path.Combine(_dossier, "cle")).Unprotect(chiffre));
        Assert.DoesNotContain("nm_secret", Encoding.UTF8.GetString(chiffre));
        chiffre[^1] ^= 1;
        Assert.ThrowsAny<CryptographicException>(() => cle.Unprotect(chiffre));
    }

    [Fact]
    public void Les_messages_de_page_douteux_sont_ecartes()
    {
        Assert.Null(Pont.Lire("pas du JSON"));
        Assert.Null(Pont.Lire("[1]"));
        Assert.Null(Pont.Lire("""{"type":"resultPosted","exerciseId":"../../etc"}""")!.ExerciseId);
    }
}
