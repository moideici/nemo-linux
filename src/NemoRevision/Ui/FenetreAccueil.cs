using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using NemoPc.Core.Scheduling;
using NemoPc.Core.Storage;
using NemoRevision.Seance;
using NemoRevision.Systeme;

namespace NemoRevision.Ui;

/// <summary>Planning des prochains jours, interrupteur du verrou et réglages.</summary>
public sealed class FenetreAccueil : Window
{
    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");
    private readonly StackPanel _page = new() { Margin = new Thickness(24), Spacing = 10 };
    private enum Vue { Planning, Reglages, Ecole }
    private Vue _vue;
    private string? _reponseEcole;
    private LectureEcole? _ecole;

    public FenetreAccueil()
    {
        Title = "Nemo";
        Width = 560;
        Height = 640;
        Content = new ScrollViewer { Content = _page };
    }

    public Chef? Chef { get; set; }
    public Concentration? Concentration { get; set; }
    public Action? Devoirs { get; set; }
    public string ChoixEcole { get; set; } = "";

    public LectureEcole? Ecole
    {
        get => _ecole;
        set
        {
            if (_ecole is not null) _ecole.Service.Changed -= EcoleChangee;
            _ecole = value;
            if (value is not null) value.Service.Changed += EcoleChangee;
        }
    }

    private void EcoleChangee() => Dispatcher.UIThread.Post(() =>
    {
        if (IsVisible && _vue == Vue.Ecole) Dessiner();
    });

    /// <summary>Redessine après un changement de planning, sans effacer une saisie en cours.</summary>
    public void Actualiser()
    {
        if (IsVisible && _vue == Vue.Planning && Chef is not null) Dessiner();
    }

    private void Aller(Vue vue)
    {
        _vue = vue;
        _reponseEcole = null;
        Dessiner();
    }
    public AppConfig? Config { get; set; }
    public bool Dev { get; set; }
    public bool Quitter { get; set; }
    public Func<string, string, Task<string?>>? Relier { get; set; }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        // La fenêtre fermée, Nemo reste dans la zone de notification.
        if (!Quitter)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnClosing(e);
    }

    private static TextBlock Texte(string texte, double taille = 14, bool gras = false) => new()
    {
        Text = texte, FontSize = taille, FontWeight = gras ? FontWeight.Bold : FontWeight.Normal, TextWrapping = TextWrapping.Wrap,
    };

    private static Button Bouton(string texte, Func<Task> action)
    {
        var bouton = new Button { Content = texte };
        bouton.Click += async (_, _) =>
        {
            bouton.IsEnabled = false;
            try { await action(); }
            catch (Exception ex) { Journal.Ecrire($"{texte} : {ex}"); }
            finally { bouton.IsEnabled = true; }
        };
        return bouton;
    }

    public void Dessiner()
    {
        _page.Children.Clear();
        if (Chef is null || _vue == Vue.Reglages) DessinerReglages();
        else if (_vue == Vue.Ecole && Ecole is not null) DessinerEcole(Ecole);
        else DessinerPlanning(Chef);
    }

    private void DessinerEcole(LectureEcole ecole)
    {
        PageEcole.Dessiner(_page, ecole.Service, _reponseEcole, reponse =>
        {
            _reponseEcole = reponse;
            if (_vue == Vue.Ecole) Dessiner();
        });
        _page.Children.Add(Bouton("Retour", () =>
        {
            Aller(Vue.Planning);
            // La lecture vient peut-être de rendre le planning fiable.
            return Chef?.RelireAsync() ?? Task.CompletedTask;
        }));
    }

    private void DessinerReglages()
    {
        _page.Children.Add(Texte("Relier ce PC à Nemo", 22, true));
        var serveur = new TextBox { Text = Config?.ServerUrl ?? AppConfig.DefaultServerUrl };
        var jeton = new TextBox { PasswordChar = '•', PlaceholderText = "Jeton nm_… ou lien avec ?key=" };
        var erreur = Texte("");
        _page.Children.Add(Texte("Adresse du serveur"));
        _page.Children.Add(serveur);
        _page.Children.Add(Texte("Jeton de ton profil"));
        _page.Children.Add(jeton);
        _page.Children.Add(Bouton("Relier", async () =>
        {
            erreur.Text = await Relier!(serveur.Text ?? "", jeton.Text ?? "");
            if (erreur.Text is null) Aller(Vue.Planning);
        }));
        _page.Children.Add(erreur);
        if (Chef is not null) _page.Children.Add(Bouton("Retour", () => { Aller(Vue.Planning); return Task.CompletedTask; }));
    }

    private void DessinerPlanning(Chef chef)
    {
        _page.Children.Add(Texte("Nemo", 26, true));
        if (Dev) _page.Children.Add(Texte("Mode essai : Ctrl+Alt+Maj+Q lève le verrou."));
        if (chef.Panne is { } panne) _page.Children.Add(Texte("⚠ " + panne));
        if (PlanReliability.Message(chef.Planning) is { } doute) _page.Children.Add(Texte("⚠ " + doute));

        var prochaine = chef.Prochaine;
        _page.Children.Add(Texte(prochaine is null
            ? "Aucune séance prévue."
            : $"Prochaine séance : {prochaine.StartsAt.ToLocalTime().ToString("dddd d MMMM 'à' HH:mm", Francais)}", 16, true));
        if (chef.Proposition is { } proposee && proposee.EndsAt > DateTimeOffset.Now)
            _page.Children.Add(Bouton("Commencer la séance", () => chef.CommencerAsync(proposee)));

        if (Concentration is { Etat: { } etat } concentration)
        {
            _page.Children.Add(Texte(etat, 14, true));
            if (concentration.Active && !concentration.EnPause)
            {
                var refus = Texte("");
                _page.Children.Add(Bouton("Pause de 5 minutes", async () =>
                {
                    refus.Text = await concentration.PauseAsync();
                    if (refus.Text is null) Dessiner();
                }));
                _page.Children.Add(refus);
            }
        }

        var info = Texte("");
        _page.Children.Add(Bouton("Réviser maintenant (sans blocage)", async () => info.Text = await chef.ReviserAsync()));
        _page.Children.Add(info);

        var verrou = new CheckBox { Content = "Bloquer le PC pendant mes séances", IsChecked = chef.Options.LockEnabled };
        var erreur = Texte("");
        verrou.Click += async (_, _) =>
        {
            erreur.Text = await chef.RegleVerrouAsync(verrou.IsChecked == true);
            if (erreur.Text is not null) verrou.IsChecked = chef.Options.LockEnabled;
        };
        _page.Children.Add(verrou);
        _page.Children.Add(erreur);
        var demarrage = new CheckBox { Content = "Démarrer Nemo avec la session", IsChecked = Bureau.Demarrage };
        demarrage.Click += (_, _) => Bureau.Demarrage = demarrage.IsChecked == true;
        _page.Children.Add(demarrage);
        var ecole = new CheckBox { Content = "Mode école : fermer les applications hors liste", IsChecked = File.Exists(ChoixEcole) };
        ecole.Click += (_, _) =>
        {
            if (ecole.IsChecked == true) File.WriteAllText(ChoixEcole, "");
            else File.Delete(ChoixEcole);
        };
        _page.Children.Add(ecole);

        _page.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children =
            {
                Bouton("Actualiser", chef.RelireAsync),
                Bouton("EcoleDirecte", () => { Aller(Vue.Ecole); return Task.CompletedTask; }),
                Bouton("Réglages", () => { Aller(Vue.Reglages); return Task.CompletedTask; }),
            },
        });
        _page.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children =
            {
                Bouton("Devoirs · Jacob", () => { Devoirs?.Invoke(); return Task.CompletedTask; }),
                Bouton("Calculatrice", () => { new FenetreCalculatrice().Show(); return Task.CompletedTask; }),
            },
        });
        foreach (var jour in chef.Planning?.Days.Where(d => d.Sessions.Count > 0).Take(7) ?? [])
        {
            var date = DateOnly.TryParse(jour.Date, CultureInfo.InvariantCulture, out var d) ? d.ToString("dddd d MMMM", Francais) : jour.Date;
            _page.Children.Add(Texte(date, 15, true));
            foreach (var s in jour.Sessions.Select(SessionDuration.Bounded))
                _page.Children.Add(Texte($"    {s.StartsAt.ToLocalTime():HH:mm} – {s.EndsAt.ToLocalTime():HH:mm}{(s.Label is { Length: > 0 } nom ? $" · {nom}" : "")}"));
        }
    }
}
