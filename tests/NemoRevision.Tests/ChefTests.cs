using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NemoPc.Core.Api;
using NemoPc.Core.Locking;
using NemoPc.Core.Models;
using NemoPc.Core.Storage;
using NemoRevision.Seance;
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

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var chemin = request.RequestUri!.AbsolutePath;
            lock (Appels) Appels.Add($"{request.Method} {chemin}");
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
        public void Ouvrir(string url, Action<string> fini) => Vu.Add("libre " + url);
        public void Rafraichir() { }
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
