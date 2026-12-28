using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using NemoPc.Core.Security;

namespace NemoRevision.Blocage;

/// <summary>Où le service écrit. Les essais redirigent tout.</summary>
public sealed record Chemins(string Hosts, string Prise, string Politiques)
{
    public static readonly Chemins Systeme = new("/etc/hosts", "/run/nemo-revision/blocage.sock", "/etc");
}

/// <summary>
/// Le service du paquet « nemo-revision-blocage », seul à tourner avec les droits administrateur. Il ne
/// sait faire qu'une chose : écrire un bloc marqué dans <c>/etc/hosts</c> à partir d'une liste de domaines
/// validés, et le retirer tout seul si l'application ne donne plus de nouvelles.
/// </summary>
public sealed class Service(Chemins chemins, uint compte)
{
    public static readonly TimeSpan Oubli = TimeSpan.FromMinutes(10);
    private const int TailleMax = 300_000;

    public async Task TournerAsync(CancellationToken arret)
    {
        File.Delete(chemins.Prise);
        using var prise = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        prise.Bind(new UnixDomainSocketEndPoint(chemins.Prise));
        // Tout le monde peut se connecter ; c'est le compte vérifié par le noyau qui décide.
        File.SetUnixFileMode(chemins.Prise, (UnixFileMode)0x1B6);
        prise.Listen(4);
        Appliquer([]);
        var dernier = Environment.TickCount64;
        var bloque = false;
        try
        {
            var attente = prise.AcceptAsync(arret).AsTask();
            while (!arret.IsCancellationRequested)
            {
                if (await Task.WhenAny(attente, Task.Delay(TimeSpan.FromSeconds(15), arret)) != attente)
                {
                    if (bloque && Environment.TickCount64 - dernier >= (long)Oubli.TotalMilliseconds)
                    {
                        Console.WriteLine("Plus de nouvelles de l'application : blocage retiré.");
                        Appliquer([]);
                        bloque = false;
                    }
                    continue;
                }
                using (var client = await attente)
                {
                    try
                    {
                        if (await RecevoirAsync(client, arret) is { } nombre)
                        {
                            dernier = Environment.TickCount64;
                            bloque = nombre > 0;
                        }
                    }
                    catch (Exception ex) when (ex is SocketException or IOException or OperationCanceledException && !arret.IsCancellationRequested)
                    {
                        Console.Error.WriteLine("Demande abandonnée : " + ex.Message);
                    }
                }
                attente = prise.AcceptAsync(arret).AsTask();
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            Appliquer([]);
            File.Delete(chemins.Prise);
        }
    }

    private async Task<int?> RecevoirAsync(Socket client, CancellationToken arret)
    {
        if (CompteDe(client) is var qui && qui != compte && qui != 0)
        {
            Console.Error.WriteLine($"Demande refusée (compte {qui}).");
            return null;
        }
        using var delai = CancellationTokenSource.CreateLinkedTokenSource(arret);
        delai.CancelAfter(TimeSpan.FromSeconds(5));
        var tampon = new MemoryStream();
        var morceau = new byte[4096];
        int lu;
        while ((lu = await client.ReceiveAsync(morceau, SocketFlags.None, delai.Token)) > 0)
        {
            tampon.Write(morceau, 0, lu);
            if (tampon.Length > TailleMax) return null;
        }
        var domaines = HostsDomains.Sanitize(Encoding.UTF8.GetString(tampon.ToArray()).Split('\n', StringSplitOptions.RemoveEmptyEntries)).Accepted;
        Appliquer(domaines);
        await client.SendAsync(Encoding.UTF8.GetBytes("ok " + domaines.Count), SocketFlags.None, delai.Token);
        return domaines.Count;
    }

    /// <summary>SO_PEERCRED : l'identité donnée par le noyau, que le client ne peut pas inventer.</summary>
    private static uint CompteDe(Socket client)
    {
        Span<byte> ucred = stackalloc byte[12];
        client.GetRawSocketOption(1 /* SOL_SOCKET */, 17 /* SO_PEERCRED */, ucred);
        return MemoryMarshal.Read<uint>(ucred[4..]);
    }

    public void Appliquer(IReadOnlyList<string> domaines)
    {
        var avant = File.ReadAllLines(chemins.Hosts);
        var apres = HostsFile.Rewrite(avant, domaines);
        // Sans la ligne IPv6, un site joignable en IPv6 passerait à travers.
        var fin = apres.LastIndexOf(HostsFile.EndMarker);
        if (domaines.Count > 0 && fin >= 0) apres.InsertRange(fin, domaines.Select(d => "::1 " + d));
        if (!avant.SequenceEqual(apres))
        {
            var temporaire = chemins.Hosts + ".nemo";
            File.WriteAllLines(temporaire, apres);
            File.SetUnixFileMode(temporaire, (UnixFileMode)0x1A4);
            File.Move(temporaire, chemins.Hosts, overwrite: true);
        }
        DnsChiffre(domaines.Count > 0);
    }

    private const string Marque = "{\"policies\":{\"DNSOverHTTPS\":{\"Enabled\":false,\"Locked\":true}}}";

    /// <summary>Le DNS chiffré du navigateur contournerait <c>/etc/hosts</c> : coupé pendant un blocage.</summary>
    private void DnsChiffre(bool couper)
    {
        foreach (var dossier in new[] { "opt/chrome", "chromium", "brave", "opt/edge" })
            Poser(Path.Combine(chemins.Politiques, dossier, "policies/managed/nemo-dns.json"), "{\"DnsOverHttpsMode\":\"off\"}", couper);
        // Firefox n'a qu'un fichier : on n'y touche pas si quelqu'un d'autre l'a écrit.
        Poser(Path.Combine(chemins.Politiques, "firefox/policies/policies.json"), Marque, couper);
    }

    private static void Poser(string fichier, string contenu, bool present)
    {
        try
        {
            var existant = File.Exists(fichier) ? File.ReadAllText(fichier) : null;
            if (existant is not null && existant != contenu) return;
            if (present && existant is null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(fichier)!);
                File.WriteAllText(fichier, contenu);
            }
            else if (!present && existant is not null) File.Delete(fichier);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{fichier} : {ex.Message}");
        }
    }

    public static async Task<int> LancerAsync()
    {
        uint compte;
        try { compte = uint.Parse(File.ReadAllText("/etc/nemo-revision/blocage.uid").Trim()); }
        catch (Exception ex) when (ex is IOException or FormatException or OverflowException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("Compte autorisé inconnu (/etc/nemo-revision/blocage.uid) : " + ex.Message);
            return 1;
        }
        using var arret = new CancellationTokenSource();
        using var terme = PosixSignalRegistration.Create(PosixSignal.SIGTERM, c => { c.Cancel = true; arret.Cancel(); });
        using var inter = PosixSignalRegistration.Create(PosixSignal.SIGINT, c => { c.Cancel = true; arret.Cancel(); });
        await new Service(Chemins.Systeme, compte).TournerAsync(arret.Token);
        return 0;
    }
}

/// <summary>Côté application : la liste voulue, en entier. Faux si le service n'est pas là.</summary>
public static class Client
{
    public static async Task<bool> EnvoyerAsync(string prise, IReadOnlyList<string> domaines)
    {
        try
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            using var delai = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(prise), delai.Token);
            await socket.SendAsync(Encoding.UTF8.GetBytes(string.Join('\n', domaines)), SocketFlags.None, delai.Token);
            socket.Shutdown(SocketShutdown.Send);
            var reponse = new byte[64];
            var lu = await socket.ReceiveAsync(reponse, SocketFlags.None, delai.Token);
            return Encoding.UTF8.GetString(reponse, 0, lu).StartsWith("ok", StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is SocketException or IOException or OperationCanceledException) { return false; }
    }
}
