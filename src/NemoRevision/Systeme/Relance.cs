using System.Diagnostics;
using System.Globalization;

namespace NemoRevision.Systeme;

/// <summary>
/// Pendant un verrou seulement : un second processus attend ; si l'application disparaît avant l'heure
/// de fin, il la relance et la séance reprend. Trois relances au plus par verrou, pour qu'une panne à
/// répétition ne devienne jamais un enfermement.
/// </summary>
public sealed class Relance(string fichier)
{
    public const int Maximum = 3;
    public enum Choix { Attendre, Relancer, Abandonner }

    public static Choix Decider(bool demandee, bool vivante, DateTimeOffset now, DateTimeOffset fin, int dejaFaites) =>
        !demandee || now >= fin ? Choix.Abandonner
        : vivante ? Choix.Attendre
        : dejaFaites < Maximum ? Choix.Relancer : Choix.Abandonner;

    /// <summary>Contenu : « heure de fin, nombre de relances ». Absent = aucun verrou à tenir.</summary>
    private (long Fin, int Faites)? Lire()
    {
        try
        {
            var parts = File.ReadAllText(fichier).Split(' ');
            return (long.Parse(parts[0], CultureInfo.InvariantCulture), int.Parse(parts[1], CultureInfo.InvariantCulture));
        }
        catch (Exception ex) when (ex is IOException or FormatException or IndexOutOfRangeException or OverflowException) { return null; }
    }

    private void Ecrire(long fin, int faites) => File.WriteAllText(fichier, FormattableString.Invariant($"{fin} {faites}"));

    /// <summary>Note le verrou. Le compte des relances est gardé tant que l'heure de fin est la même.</summary>
    public void Noter(DateTimeOffset fin)
    {
        var seconde = fin.ToUnixTimeSeconds();
        Ecrire(seconde, Lire() is { } avant && Math.Abs(avant.Fin - seconde) <= 60 ? avant.Faites : 0);
    }

    public void Annuler() => File.Delete(fichier);

    public void Demarrer(DateTimeOffset fin, bool dev)
    {
        try
        {
            Noter(fin);
            var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
            start.ArgumentList.Add("--relance");
            start.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
            if (dev) start.ArgumentList.Add("--dev");
            Process.Start(start);
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception)
        {
            Journal.Ecrire("Relance non préparée : " + ex.Message);
        }
    }

    /// <summary>Le processus de garde : rend la main quand il n'y a plus rien à tenir.</summary>
    public void Veiller(int pid, bool dev)
    {
        while (true)
        {
            var note = Lire();
            var fin = DateTimeOffset.FromUnixTimeSeconds(note?.Fin ?? 0);
            switch (Decider(note is not null, Vivant(pid), DateTimeOffset.Now, fin, note?.Faites ?? 0))
            {
                case Choix.Abandonner:
                    return;
                case Choix.Relancer:
                    Journal.Ecrire("Application arrêtée pendant un verrou : relance.");
                    Ecrire(note!.Value.Fin, note.Value.Faites + 1);
                    var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
                    start.ArgumentList.Add("--fond");
                    if (dev) start.ArgumentList.Add("--dev");
                    Process.Start(start);
                    return;
            }
            Thread.Sleep(2000);
        }
    }

    private static bool Vivant(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException) { return false; }
    }
}
