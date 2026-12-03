using System.Globalization;
using NemoPc.Core.Api;

namespace NemoLinux;

internal static class LinuxDashboardPresenter
{
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");

    public static string Build(Overview overview, DateTimeOffset now)
    {
        var lines = new List<string>
        {
            string.IsNullOrWhiteSpace(overview.Name) ? "Mon espace" : $"{Overview.Greeting(now.Hour)}, {overview.Name}",
            "Cette semaine"
        };

        var week = overview.Week;
        lines.Add($"{week.Exercises} séance(s) · {week.Answered} réponse(s) · {week.ActiveDays} jour(s) d'activité");
        if (week.Rate is { } rate) lines.Add($"Réussite : {rate:P0}{(week.PreviousRate is { } previous ? $" (semaine précédente : {previous:P0})" : "")}");
        if (week.Grade20 is { } grade) lines.Add($"Moyenne : {grade.ToString("0.0", French)}/20");
        if (!string.IsNullOrWhiteSpace(week.Best)) lines.Add($"Point fort : {week.Best}");
        if (!string.IsNullOrWhiteSpace(week.Fragile)) lines.Add($"À consolider : {week.Fragile}");
        if (!string.IsNullOrWhiteSpace(week.Improved)) lines.Add($"En progrès : {week.Improved}");
        lines.Add($"Série : {overview.StreakDays} jour(s) · {overview.Rest}/2 repos utilisés · À revoir : {overview.Due}");

        if (overview.Activity.Count > 0)
        {
            lines.Add("Activité récente");
            lines.AddRange(overview.Activity.TakeLast(7).Select(day =>
            {
                var label = DateOnly.TryParse(day.Date, out var date) ? date.ToDateTime(TimeOnly.MinValue).ToString("ddd d MMM", French) : day.Date;
                return $"{label} · {day.Count} exercice(s)";
            }));
        }

        if (overview.NextSession is { } session)
            lines.Add(session.InProgress
                ? $"Séance en cours : {session.Label}, jusqu'à {session.EndsAt.ToLocalTime():HH:mm}"
                : $"Prochaine séance : {session.Label}, {session.StartsAt.ToLocalTime():ddd d MMM à HH:mm}");
        else lines.Add("Aucune séance planifiée à venir.");

        if (overview.NextExam is { } exam)
            lines.Add(exam.DaysLeft <= 0
                ? $"Contrôle aujourd'hui : {exam.Subject}{(string.IsNullOrWhiteSpace(exam.Label) ? "" : " · " + exam.Label)}"
                : $"Prochain contrôle : {exam.Subject} dans {exam.DaysLeft} jour(s){(string.IsNullOrWhiteSpace(exam.Label) ? "" : " · " + exam.Label)}");

        if (overview.Subjects.Count > 0)
        {
            lines.Add("Matières");
            lines.AddRange(overview.Subjects.Select(subject =>
                $"{subject.Subject} · {(subject.Latest is { } score ? score.ToString("P0", French) : "pas encore commencé")} · {Trend(subject.Trend)} · {subject.Sessions} séance(s)"));
        }

        if (overview.Recent.Count > 0)
        {
            lines.Add("Derniers résultats");
            lines.AddRange(overview.Recent.Take(4).Select(item =>
            {
                var result = item.Score is { } score && item.Total is { } total && total > 0 ? $" · {score}/{total}" : "";
                var subject = string.IsNullOrWhiteSpace(item.Subject) ? "" : $" · {item.Subject}";
                var date = item.CreatedAt is { } at ? $" · {at.ToLocalTime():d MMM}" : "";
                return $"{item.Title}{subject}{result}{date}";
            }));
        }

        return string.Join(Environment.NewLine, lines);
    }

    private static string Trend(string trend) => trend switch
    {
        "up" => "en progrès",
        "down" => "à reprendre",
        "flat" => "stable",
        "new" => "nouveau",
        _ => "pas de tendance"
    };
}
