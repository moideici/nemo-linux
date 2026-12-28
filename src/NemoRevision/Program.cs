using Avalonia;
using NemoRevision.Systeme;

namespace NemoRevision;

/// <summary>nemo-revision [--fond] [--dev]</summary>
public static class Program
{
    public static Dossiers Dossiers { get; private set; } = null!;
    /// <summary>Lancé avec la session : pas de fenêtre.</summary>
    public static bool Fond { get; private set; }
    /// <summary>Essais : Ctrl+Alt+Maj+Q lève le verrou, et un serveur http:// est accepté.</summary>
    public static bool Dev { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        // Le service administrateur : pas de dossier personnel, pas d'interface.
        if (args is ["--blocage"]) return Blocage.Service.LancerAsync().GetAwaiter().GetResult();
        Fond = args.Contains("--fond");
        Dev = args.Contains("--dev");
        Dossiers = new Dossiers();
        Journal.Ouvrir(Dossiers.Journal);

        // Le processus de garde : ni interface ni verrou d'instance.
        if (args is ["--relance", var pid, ..] && int.TryParse(pid, out var parent))
        {
            new Relance(Dossiers.Relance).Veiller(parent, Dev);
            return 0;
        }

        // Une seule instance : deux chefs d'orchestre se disputeraient le verrou.
        FileStream unique;
        try
        {
            unique = new FileStream(Path.Combine(Dossiers.Racine, "instance"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            Console.Error.WriteLine("Nemo est déjà lancé.");
            return 1;
        }
        using (unique)
        {
            Journal.Ecrire("Démarrage.");
            return AppBuilder.Configure<Application>().UsePlatformDetect().StartWithClassicDesktopLifetime([]);
        }
    }
}
