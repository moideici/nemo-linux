using NemoLinux;

namespace NemoLinux.Tests;

public sealed class LinuxDiagnosticViewerTests
{
    [Fact]
    public void Filter_is_case_insensitive_sorts_newest_first_and_shows_only_safe_metadata()
    {
        var old = new LinuxDiagnosticEvent(DateTimeOffset.Parse("2026-12-02T10:00:00Z"), "task", "HttpRequestException");
        var current = new LinuxDiagnosticEvent(DateTimeOffset.Parse("2026-12-03T11:00:00Z"), "ui", "InvalidOperationException");

        var filtered = LinuxDiagnosticViewer.Filter([old, current], "HTTP");
        var formatted = LinuxDiagnosticViewer.Format([old, current], null);

        Assert.Single(filtered);
        Assert.Equal("HttpRequestException", filtered[0].ExceptionType);
        Assert.Contains("[ui] InvalidOperationException", formatted, StringComparison.Ordinal);
        Assert.True(formatted.IndexOf("InvalidOperationException", StringComparison.Ordinal) < formatted.IndexOf("HttpRequestException", StringComparison.Ordinal));
        Assert.DoesNotContain("/home/", formatted, StringComparison.Ordinal);
        Assert.Equal("Aucune erreur correspondante.", LinuxDiagnosticViewer.Format([old, current], "missing"));
    }
}
