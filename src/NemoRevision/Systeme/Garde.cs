namespace NemoRevision.Systeme;

/// <summary>
/// Sécurité indépendante de l'interface : si elle se fige pendant un verrou, ou si le verrou dépasse
/// son heure de fin, le processus s'arrête. Le serveur graphique rend alors clavier et écran.
/// </summary>
public sealed class Garde
{
    public static readonly TimeSpan Silence = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan Marge = TimeSpan.FromSeconds(45);

    private readonly Func<long> _horloge;
    private readonly Action _couper;
    private long _echeance, _battement;
    private Timer? _fil;

    public Garde(Func<long>? horloge = null, Action? couper = null)
    {
        _horloge = horloge ?? (() => Environment.TickCount64);
        _couper = couper ?? (() =>
        {
            Journal.Ecrire("Sécurité : interface figée ou verrou trop long, arrêt de l'application.");
            System.Diagnostics.Process.GetCurrentProcess().Kill();
        });
    }

    public bool Armee => Volatile.Read(ref _echeance) != 0;

    public void Armer(TimeSpan reste)
    {
        Battre();
        Volatile.Write(ref _echeance, _horloge() + (long)(reste + Marge).TotalMilliseconds);
        // Un fil du système et non le minuteur de l'interface, qui se figerait avec elle.
        _fil ??= new Timer(_ => Verifier(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
    }

    public void Battre() => Volatile.Write(ref _battement, _horloge());

    public void Desarmer()
    {
        Volatile.Write(ref _echeance, 0);
        _fil?.Dispose();
        _fil = null;
    }

    public void Verifier()
    {
        var echeance = Volatile.Read(ref _echeance);
        if (echeance == 0) return;
        var maintenant = _horloge();
        if (maintenant >= echeance || maintenant - Volatile.Read(ref _battement) >= (long)Silence.TotalMilliseconds) _couper();
    }
}
