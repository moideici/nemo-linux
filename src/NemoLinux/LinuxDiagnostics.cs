using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace NemoLinux;

internal sealed record LinuxDiagnosticCheck(string Name, bool Available, string Detail);

internal sealed record LinuxDiagnosticReport(
    string Schema,
    DateTimeOffset GeneratedAt,
    string Application,
    string Version,
    string OperatingSystem,
    string Architecture,
    string Dotnet,
    string DesktopSession,
    IReadOnlyList<LinuxDiagnosticCheck> Checks,
    IReadOnlyList<LinuxDiagnosticEvent> RecentErrors,
    IReadOnlyList<string> PrivacyNotes);

internal static class LinuxDiagnostics
{
    private static readonly string[] Commands = ["secret-tool", "notify-send", "grim", "hyprctl", "wl-paste", "xclip", "xdg-open"];

    public static LinuxDiagnosticReport Capture(DateTimeOffset? now = null)
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        var checks = Commands.Select(command =>
        {
            var found = FindExecutable(command, path);
            return new LinuxDiagnosticCheck(command, found is not null, found is null ? "absent du PATH" : "exécutable trouvé dans PATH");
        }).ToList();

        var webKit = new[] { "/usr/lib/libwebkit2gtk-4.1.so.0", "/usr/lib/libWPEWebKit-1.1.so.0", "/usr/lib/x86_64-linux-gnu/libwebkit2gtk-4.1.so.0" }
            .FirstOrDefault(File.Exists);
        checks.Add(new LinuxDiagnosticCheck("navigateur_natif", webKit is not null,
            webKit is null ? "WebKitGTK 4.1/WPE non détecté dans les emplacements habituels" : "bibliothèque WebKit native détectée"));

        var version = Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "inconnue";
        var session = Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") ??
            (Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 } ? "wayland" : "inconnue");
        return new LinuxDiagnosticReport(
            "nemo-linux-diagnostic-v1",
            now ?? DateTimeOffset.Now,
            "Nemo Linux",
            version,
            RuntimeInformation.OSDescription,
            RuntimeInformation.ProcessArchitecture.ToString(),
            RuntimeInformation.FrameworkDescription,
            session,
            checks,
            LinuxDiagnosticLog.ReadRecent(),
            [
                "Ce rapport ne contient ni jeton, ni clé IA, ni mot de passe.",
                "Les adresses de serveur, identifiants scolaires, devoirs, fichiers et conversations ne sont pas inclus.",
                "Le journal local conserve uniquement l'heure, une catégorie et le type d'exception; ni message, ni chemin, ni pile d'appel."
            ]);
    }

    public static string Serialize(LinuxDiagnosticReport report) => JsonSerializer.Serialize(report, new JsonSerializerOptions
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    });

    private static string? FindExecutable(string name, string path)
    {
        foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(directory, name);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }
}
