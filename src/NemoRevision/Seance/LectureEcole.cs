using NemoPc.Core.EcoleDirecte;

namespace NemoRevision.Seance;

/// <summary>
/// Quand lire EcoleDirecte depuis ce PC : au démarrage, après une veille, puis selon
/// <see cref="EdSyncPolicy"/> (toutes les 6 h, pause après un refus). Un arrêt est dit une fois.
/// </summary>
public sealed class LectureEcole(EdService service, Action<string, string> prevenir, Func<DateTimeOffset>? horloge = null)
{
    /// <summary>Un trou plus long entre deux battements veut dire que le PC dormait.</summary>
    private static readonly TimeSpan Veille = TimeSpan.FromMinutes(2);

    private readonly Func<DateTimeOffset> _now = horloge ?? (() => DateTimeOffset.Now);
    private DateTimeOffset? _dernier;
    private bool _reveil = true;
    private bool _enCours;
    private string? _dit;

    public EdService Service { get; } = service;

    public async Task BattreAsync()
    {
        var maintenant = _now();
        var premier = _dernier is null;
        if (_dernier is { } avant && maintenant - avant > Veille) { _reveil = true; premier = true; }
        _dernier = maintenant;
        // Au démarrage comme au réveil, le réseau n'est pas toujours là : on attend le battement suivant.
        if (premier || _enCours) return;
        _enCours = true;
        var reveil = _reveil;
        _reveil = false;
        try
        {
            if (!await Service.TickAsync(CancellationToken.None, reveil)) return;
            var etat = Service.View().State;
            Journal.Ecrire("EcoleDirecte (lu par ce PC) : " + etat.Message);
            if (etat.Halt is null && etat.NextAllowed is null) { _dit = null; return; }
            if (etat.Message == _dit) return;
            _dit = etat.Message;
            prevenir("EcoleDirecte à vérifier", etat.Message ?? "La lecture s'est arrêtée.");
        }
        finally { _enCours = false; }
    }
}
