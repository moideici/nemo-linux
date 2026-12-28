using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using NemoPc.Core.Ai;

namespace NemoRevision.Ui;

/// <summary>La calculatrice (même moteur que sous Windows) : on tape, Entrée calcule.</summary>
public sealed class FenetreCalculatrice : Window
{
    public FenetreCalculatrice()
    {
        Title = "Calculatrice";
        Width = 380;
        Height = 420;
        double ans = 0;
        var saisie = new TextBox { PlaceholderText = "ex. : 3*(2+5), sqrt(2), sin(30), ans+1" };
        var degres = new CheckBox { Content = "Angles en degrés", IsChecked = true };
        var historique = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        saisie.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || string.IsNullOrWhiteSpace(saisie.Text)) return;
            var r = PhibyCalculator.Evaluate(saisie.Text, degres.IsChecked == true, ans);
            if (r.Ok) ans = r.Value;
            historique.Text = $"{saisie.Text} = {(r.Ok ? PhibyCalculator.Format(r.Value) : r.Error)}\n{historique.Text}";
            if (r.Ok) saisie.Text = "";
        };
        Content = new StackPanel { Margin = new Thickness(14), Spacing = 10, Children = { saisie, degres, new ScrollViewer { Height = 300, Content = historique } } };
        Opened += (_, _) => saisie.Focus();
    }
}
