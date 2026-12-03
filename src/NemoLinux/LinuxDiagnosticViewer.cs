using System.Globalization;

namespace NemoLinux;

internal static class LinuxDiagnosticViewer
{
    public static IReadOnlyList<LinuxDiagnosticEvent> Filter(IEnumerable<LinuxDiagnosticEvent> events, string? query)
    {
        var term = query?.Trim();
        var items = events.OrderByDescending(item => item.At);
        if (string.IsNullOrEmpty(term)) return items.ToArray();
        return items.Where(item => item.Area.Contains(term, StringComparison.OrdinalIgnoreCase) ||
            item.ExceptionType.Contains(term, StringComparison.OrdinalIgnoreCase) ||
            item.At.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture).Contains(term, StringComparison.OrdinalIgnoreCase)).ToArray();
    }

    public static string Format(IEnumerable<LinuxDiagnosticEvent> events, string? query)
    {
        var matches = Filter(events, query);
        return matches.Count == 0
            ? "Aucune erreur correspondante."
            : string.Join(Environment.NewLine, matches.Select(item =>
                $"{item.At.ToLocalTime():yyyy-MM-dd HH:mm:ss} [{item.Area}] {item.ExceptionType}"));
    }
}
