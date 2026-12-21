using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using NemoPc.Core.Api;

namespace NemoLinux;

/// <summary>« Mon espace » : mise en page lisible des chiffres de la semaine, alignée sur l'accueil web.</summary>
internal static class LinuxDashboardView
{
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>Serveur plus ancien : les chiffres ne sont pas disponibles, mais le reste de Nemo fonctionne.</summary>
    public static Control Unavailable()
    {
        var stack = new StackPanel { Spacing = 6 };
        stack.Children.Add(new TextBlock { Text = "MON ESPACE", Classes = { "eyebrow" } });
        stack.Children.Add(new TextBlock { Text = "Les chiffres arrivent bientôt", Classes = { "h2" } });
        stack.Children.Add(new TextBlock
        {
            Text = "Ce serveur Nemo ne fournit pas encore le résumé de la semaine. Le planning et les révisions restent utilisables.",
            Classes = { "caption" },
            TextWrapping = TextWrapping.Wrap
        });
        return stack;
    }

    public static Control Build(Overview overview, DateTimeOffset now)
    {        var root = new StackPanel { Spacing = 18 };
        root.Children.Add(Header(overview, now));
        root.Children.Add(Stats(overview));

        if (Highlights(overview) is { } highlights) root.Children.Add(highlights);
        if (overview.NextSession is { } session) root.Children.Add(Session(session));
        if (overview.NextExam is { } exam) root.Children.Add(Exam(exam));
        if (overview.Subjects.Count > 0) root.Children.Add(Subjects(overview.Subjects));
        if (overview.Activity.Count > 0) root.Children.Add(Activity(overview.Activity));
        if (overview.Recent.Count > 0) root.Children.Add(Recent(overview.Recent));

        if (overview.Week.Exercises == 0 && overview.Subjects.Count == 0 && overview.Recent.Count == 0)
        {
            root.Children.Add(new TextBlock
            {
                Text = "Rien encore cette semaine. Lance une séance ou une révision pour démarrer ta série.",
                Classes = { "caption" },
                TextWrapping = TextWrapping.Wrap
            });
        }

        return root;
    }

    private static Control Header(Overview overview, DateTimeOffset now)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var titles = new StackPanel { Spacing = 3 };
        titles.Children.Add(new TextBlock { Text = "MON ESPACE", Classes = { "eyebrow" } });
        titles.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(overview.Name)
                ? Overview.Greeting(now.Hour)
                : $"{Overview.Greeting(now.Hour)}, {overview.Name}",
            Classes = { "h1" },
            TextWrapping = TextWrapping.Wrap
        });
        titles.Children.Add(new TextBlock
        {
            Text = $"{overview.Week.Answered} réponse(s) · {overview.Week.ActiveDays} jour(s) d'activité cette semaine",
            Classes = { "caption" },
            TextWrapping = TextWrapping.Wrap
        });
        grid.Children.Add(titles);

        var badge = new Border
        {
            Classes = { "badge" },
            Child = new TextBlock { Text = "CETTE SEMAINE", Classes = { "eyebrowInk" } }
        };
        Grid.SetColumn(badge, 1);
        grid.Children.Add(badge);
        return grid;
    }

    private static Control Stats(Overview overview)
    {
        var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
        var week = overview.Week;
        wrap.Children.Add(Stat(week.Exercises.ToString(French), "SÉANCES"));
        wrap.Children.Add(Stat(week.Rate is { } rate ? rate.ToString("P0", French) : "—", "RÉUSSITE", accent: week.Rate is not null));
        wrap.Children.Add(Stat(week.Grade20 is { } grade ? grade.ToString("0.0", French) : "—", "MOYENNE /20"));
        wrap.Children.Add(Stat(overview.StreakDays.ToString(French), "SÉRIE"));
        wrap.Children.Add(Stat($"{overview.Rest}/2", "REPOS"));
        wrap.Children.Add(Stat(overview.Due.ToString(French), "À REVOIR", accent: overview.Due > 0));
        return wrap;
    }

    private static Control Stat(string value, string label, bool accent = false)
    {
        var stack = new StackPanel { Spacing = 1 };
        stack.Children.Add(new TextBlock { Text = value, Classes = { "statValue" } });
        stack.Children.Add(new TextBlock { Text = label, Classes = { "statLabel" } });
        var border = new Border { Classes = { "stat" }, Child = stack };
        if (accent) border.Classes.Add("statAccent");
        return border;
    }

    private static Control? Highlights(Overview overview)
    {
        var week = overview.Week;
        if (string.IsNullOrWhiteSpace(week.Best) && string.IsNullOrWhiteSpace(week.Fragile) && string.IsNullOrWhiteSpace(week.Improved)) return null;
        var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
        if (!string.IsNullOrWhiteSpace(week.Best))
            wrap.Children.Add(Chip($"Point fort · {week.Best}", "chipGreen"));
        if (!string.IsNullOrWhiteSpace(week.Improved))
            wrap.Children.Add(Chip($"En progrès · {week.Improved}", "chipSky"));
        if (!string.IsNullOrWhiteSpace(week.Fragile))
            wrap.Children.Add(Chip($"À consolider · {week.Fragile}", "chipYellow"));
        return wrap;
    }

    private static Control Session(NextSession session)
    {
        var stack = new StackPanel { Spacing = 3 };
        stack.Children.Add(new TextBlock { Text = session.InProgress ? "SÉANCE EN COURS" : "PROCHAINE SÉANCE", Classes = { "eyebrowInk" } });
        stack.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(session.Label) ? "Séance Nemo" : session.Label,
            Classes = { "h3" },
            TextWrapping = TextWrapping.Wrap
        });
        stack.Children.Add(new TextBlock
        {
            Text = session.InProgress
                ? $"Jusqu'à {session.EndsAt.ToLocalTime().ToString("HH:mm", French)} · {session.Minutes} min"
                : $"{session.StartsAt.ToLocalTime().ToString("ddd d MMM 'à' HH:mm", French)} · {session.Minutes} min",
            Classes = { "caption" }
        });
        return new Border { Classes = { "row", "rowSky" }, Child = stack };
    }

    private static Control Exam(NextExam exam)
    {
        var stack = new StackPanel { Spacing = 3 };
        stack.Children.Add(new TextBlock { Text = "CONTRÔLE", Classes = { "eyebrowInk" } });
        stack.Children.Add(new TextBlock
        {
            Text = exam.DaysLeft <= 0 ? $"{exam.Subject} aujourd'hui" : $"{exam.Subject} dans {exam.DaysLeft} jour(s)",
            Classes = { "h3" },
            TextWrapping = TextWrapping.Wrap
        });
        if (!string.IsNullOrWhiteSpace(exam.Label))
            stack.Children.Add(new TextBlock { Text = exam.Label, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap });
        return new Border { Classes = { "row", "rowCoral" }, Child = stack };
    }

    private static Control Subjects(IReadOnlyList<SubjectCard> subjects)
    {
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(new TextBlock { Text = "MATIÈRES", Classes = { "eyebrow" } });
        var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var subject in subjects)
        {
            var text = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = subject.Subject, FontWeight = FontWeight.SemiBold });
            text.Children.Add(new TextBlock
            {
                Text = subject.Latest is { } latest ? latest.ToString("P0", French) : "à commencer",
                Classes = { "mono" }
            });
            if (Trend(subject.Trend) is { Length: > 0 } trend)
                text.Children.Add(new TextBlock { Text = trend, Classes = { "caption" } });
            var chip = new Border { Classes = { "chip" }, Child = text };
            chip.Classes.Add(AccentClass(subject.Accent));
            wrap.Children.Add(chip);
        }
        stack.Children.Add(wrap);
        return stack;
    }

    private static Control Activity(IReadOnlyList<ActivityDay> days)
    {
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(new TextBlock { Text = "ACTIVITÉ RÉCENTE", Classes = { "eyebrow" } });
        var max = Math.Max(1, days.Max(day => day.Count));
        var bars = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        foreach (var day in days.TakeLast(7))
        {
            var column = new StackPanel { Spacing = 4 };
            var height = day.Count == 0 ? 4d : 8 + (day.Count / (double)max) * 34;
            var bar = new Border { Classes = { "bar" }, Height = height };
            if (day.Count == 0) bar.Opacity = 0.22;
            column.Children.Add(bar);
            var label = DateOnly.TryParse(day.Date, out var date)
                ? date.ToDateTime(TimeOnly.MinValue).ToString("ddd", French)
                : day.Date;
            column.Children.Add(new TextBlock { Text = label, Classes = { "mono" }, FontSize = 10, HorizontalAlignment = HorizontalAlignment.Center });
            bars.Children.Add(column);
        }
        stack.Children.Add(bars);
        return stack;
    }

    private static Control Recent(IReadOnlyList<RecentItem> items)
    {
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(new TextBlock { Text = "DERNIERS RÉSULTATS", Classes = { "eyebrow" } });
        foreach (var item in items.Take(3))
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10 };
            var text = new StackPanel { Spacing = 1 };
            text.Children.Add(new TextBlock { Text = item.Title, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
            var details = new List<string>();
            if (!string.IsNullOrWhiteSpace(item.Subject)) details.Add(item.Subject);
            if (item.CreatedAt is { } at) details.Add(at.ToLocalTime().ToString("d MMM", French));
            if (details.Count > 0) text.Children.Add(new TextBlock { Text = string.Join(" · ", details), Classes = { "caption" } });
            row.Children.Add(text);

            if (item.Score is { } score && item.Total is { } total && total > 0)
            {
                var pill = new Border
                {
                    Classes = { "chip" },
                    Child = new TextBlock { Text = $"{score}/{total}", Classes = { "monoStrong" }, FontSize = 13 }
                };
                pill.Classes.Add(score / (double)total >= 0.7 ? "chipGreen" : "chipPink");
                Grid.SetColumn(pill, 1);
                row.Children.Add(pill);
            }
            stack.Children.Add(new Border { Classes = { "row" }, Padding = new Thickness(12, 10), Child = row });
        }
        return stack;
    }

    private static Border Chip(string text, string tone) => new()
    {
        Classes = { "chip", tone },
        Margin = new Thickness(0, 0, 8, 0),
        Child = new TextBlock { Text = text, FontSize = 12.5, FontWeight = FontWeight.SemiBold }
    };

    private static string AccentClass(int accent) => (accent % 5) switch
    {
        0 => "chipSky",
        1 => "chipGreen",
        2 => "chipYellow",
        3 => "chipPink",
        _ => "chipViolet"
    };

    private static string Trend(string trend) => trend switch
    {
        "up" => "↑ en progrès",
        "down" => "↓ à reprendre",
        "flat" => "→ stable",
        "new" => "nouveau",
        _ => ""
    };
}
