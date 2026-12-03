using NemoLinux;
using NemoPc.Core.Api;

namespace NemoLinux.Tests;

public sealed class LinuxDashboardPresenterTests
{
    [Fact]
    public void Dashboard_summarizes_week_streak_due_count_and_subject_trends()
    {
        var overview = new Overview("Camille", new WeekSummary(4, 19, .8, .6, 15, 3, "Maths", "SVT", "Maths"), 5,
            [new ActivityDay("2026-12-03", 2)], [new SubjectCard("Maths", 2, .8, "up", [.5, .8], 3, null)], 7, null, null, [] ) { Rest = 1 };

        var text = LinuxDashboardPresenter.Build(overview, new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero));

        Assert.Contains("Bonjour, Camille", text, StringComparison.Ordinal);
        Assert.Contains("4 séance(s) · 19 réponse(s) · 3 jour(s) d'activité", text, StringComparison.Ordinal);
        Assert.Contains("Série : 5 jour(s) · 1/2 repos utilisés · À revoir : 7", text, StringComparison.Ordinal);
        Assert.Contains("Point fort : Maths", text, StringComparison.Ordinal);
        Assert.Contains("Activité récente", text, StringComparison.Ordinal);
        Assert.Contains("Maths", text, StringComparison.Ordinal);
        Assert.Contains("en progrès", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Dashboard_handles_empty_data_and_in_progress_session()
    {
        var overview = new Overview("", WeekSummary.Empty, 0, [], [], 0,
            new NextSession(DateTimeOffset.UtcNow.AddMinutes(-10), DateTimeOffset.UtcNow.AddMinutes(15), "", "", 25, "Maths", true),
            new NextExam("Physique", "2026-12-03", 0, "Chapitre 2", true), []);

        var text = LinuxDashboardPresenter.Build(overview, new DateTimeOffset(2026, 12, 3, 20, 0, 0, TimeSpan.Zero));

        Assert.Contains("Mon espace", text, StringComparison.Ordinal);
        Assert.Contains("Série : 0 jour(s) · 0/2 repos utilisés · À revoir : 0", text, StringComparison.Ordinal);
        Assert.Contains("Séance en cours : Maths", text, StringComparison.Ordinal);
        Assert.Contains("Contrôle aujourd'hui : Physique · Chapitre 2", text, StringComparison.Ordinal);
    }
}
