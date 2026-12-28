using NemoPc.Core.Focus;
using NemoRevision.Systeme;

namespace NemoRevision.Seance;

/// <summary>Quelles fenêtres les limites de temps et le mode « école » visent.</summary>
public static class Applications
{
    /// <summary>Jamais fermés : le bureau, l'accessibilité, les fenêtres du système et Nemo.</summary>
    private static readonly string[] Proteges =
    [
        "nemo-revision", "xfce4-", "xfwm4", "xfdesktop", "xfsettingsd", "xfconf", "wrapper-2.0", "thunar",
        "polkit", "gcr-prompter", "gnome-keyring", "light-locker", "nm-applet", "blueman", "mintreport", "mintupdate",
        "onboard", "orca", "magnus", "xfce4-magnifier", "ibus", "fcitx",
    ];

    public static bool Protegee(FenetreOuverte f) =>
        f.Noms.Count == 0 || f.Noms.Any(n => Proteges.Any(p => n.StartsWith(p, StringComparison.OrdinalIgnoreCase)));

    public static bool Correspond(FenetreOuverte f, string valeur)
    {
        var nom = LimitTargets.ProcessName(valeur);
        return nom.Length > 0 && f.Noms.Any(n => n.Equals(nom, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Les limites « en train d'être consommées » : application ouverte, ou site dans la fenêtre active.</summary>
    public static HashSet<string> Actives(IReadOnlyList<FocusLimit> limites, IReadOnlyList<FenetreOuverte> fenetres) =>
        limites.Where(l => l.IsApp
                ? fenetres.Any(f => Correspond(f, l.Value))
                : l.IsSite && fenetres.Any(f => f.Active && LimitTargets.TitleMatches(f.Titre, LimitTargets.TitleKeyword(l.Value))))
            .Select(l => l.Id).ToHashSet();

    /// <summary>Mode école : tout ce qui n'est pas dans la liste. Liste vide = on ne ferme rien.</summary>
    public static IEnumerable<FenetreOuverte> HorsListe(IReadOnlyList<FenetreOuverte> fenetres, IReadOnlyList<string> permises) =>
        permises.Count == 0 ? [] : fenetres.Where(f => !Protegee(f) && !permises.Any(p => Correspond(f, p)));
}
