using Avalonia.Controls;
using Avalonia.Media;
using NemoPc.Core.EcoleDirecte;

namespace NemoRevision.Ui;

/// <summary>Se connecter à EcoleDirecte, répondre à la question de sécurité, relire, oublier.</summary>
public static class PageEcole
{
    private const string Explication =
        "EcoleDirecte refuse le serveur Nemo. Ce PC peut lire ton compte à sa place, puis envoyer à ton serveur " +
        "ton emploi du temps, tes devoirs et tes notes. Ton identifiant et ton mot de passe restent sur ce PC " +
        "(chiffrés, lisibles par ton seul compte Linux) : ils ne sont jamais envoyés au serveur Nemo. Nemo se " +
        "présente sous son nom, relit toutes les 6 h et s'arrête si EcoleDirecte le refuse. Réservé au compte " +
        "administrateur de Nemo.";

    public static void Dessiner(StackPanel page, EdService service, string? reponse, Action<string?> dire)
    {
        var vue = service.View();
        page.Children.Add(Texte("EcoleDirecte, lu par ce PC", 22, FontWeight.Bold));
        page.Children.Add(Texte(Explication));
        if (vue.Busy)
        {
            page.Children.Add(Texte("Lecture en cours chez EcoleDirecte, un appel à la fois… (moins d'une minute)"));
            return;
        }
        if (vue.HasAccount)
        {
            var etat = vue.State;
            var derniere = etat.LastSuccess is { } quand
                ? "Dernière lecture réussie : " + EdSyncPolicy.Clock(quand) + "." : "Pas encore de lecture réussie.";
            page.Children.Add(Texte($"Compte : {vue.Identifier}. {derniere}", 14, FontWeight.Bold));
            if (etat.Message is { Length: > 0 } message && reponse?.StartsWith(message, StringComparison.Ordinal) != true) page.Children.Add(Texte(message));
            if (vue.PushProblem is { } souci) page.Children.Add(Texte("Envoi au serveur en attente : " + souci));
            if (etat.NextAllowed is { } apres) page.Children.Add(Texte("Prochain essai à partir du " + EdSyncPolicy.Clock(apres) + "."));
        }
        if (reponse is { Length: > 0 }) page.Children.Add(Texte(reponse));

        if (vue.Question is { } question) Question(page, service, question, dire);
        else if (!vue.HasAccount || vue.State.Halt is not null) Connexion(page, service, vue.Identifier, dire);

        if (!vue.HasAccount) return;
        if (vue.State.Halt is null)
        {
            var lire = new Button { Content = "Lire maintenant" };
            lire.Click += async (_, _) => dire(await service.ReadNowAsync(CancellationToken.None));
            page.Children.Add(lire);
        }
        // Deux appuis : l'oubli efface aussi les données du serveur.
        var oublier = new Button { Content = "Oublier mes identifiants" };
        var confirme = false;
        oublier.Click += async (_, _) =>
        {
            if (!confirme)
            {
                confirme = true;
                oublier.Content = "Confirmer : effacer ici et sur le serveur ?";
                return;
            }
            dire(await service.ForgetAsync(CancellationToken.None));
        };
        page.Children.Add(oublier);
    }

    private static void Connexion(StackPanel page, EdService service, string? connu, Action<string?> dire)
    {
        var identifiant = new TextBox { Text = connu ?? "", PlaceholderText = "Identifiant EcoleDirecte" };
        var motDePasse = new TextBox { PasswordChar = '•', PlaceholderText = "Mot de passe EcoleDirecte" };
        var connecter = new Button { Content = "Se connecter" };
        connecter.Click += async (_, _) =>
        {
            var secret = motDePasse.Text ?? "";
            motDePasse.Text = "";
            dire(await service.ConnectAsync(identifiant.Text ?? "", secret, CancellationToken.None));
        };
        page.Children.Add(identifiant);
        page.Children.Add(motDePasse);
        page.Children.Add(connecter);
    }

    private static void Question(StackPanel page, EdService service, EdQuestion question, Action<string?> dire)
    {
        page.Children.Add(Texte("Question de sécurité d'EcoleDirecte : " + question.Question, 14, FontWeight.Bold));
        var choisi = -1;
        var repondre = new Button { Content = "Répondre", IsEnabled = false }; // rien n'est présélectionné
        for (var i = 0; i < question.Choices.Count; i++)
        {
            var rang = i;
            var choix = new RadioButton { GroupName = "ed", Content = question.Choices[i] };
            choix.IsCheckedChanged += (_, _) =>
            {
                if (choix.IsChecked != true) return;
                choisi = rang;
                repondre.IsEnabled = true;
            };
            page.Children.Add(choix);
        }
        repondre.Click += async (_, _) => dire(await service.AnswerAsync(choisi, CancellationToken.None));
        page.Children.Add(repondre);
        page.Children.Add(Texte("Un seul essai : en cas de mauvaise réponse, il faudra te reconnecter."));
    }

    private static TextBlock Texte(string texte, double taille = 14, FontWeight poids = FontWeight.Normal) =>
        new() { Text = texte, FontSize = taille, FontWeight = poids, TextWrapping = TextWrapping.Wrap };
}
