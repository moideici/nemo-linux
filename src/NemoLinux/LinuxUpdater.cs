using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using NemoPc.Core.Api;

namespace NemoLinux;

/// <summary>La version publiée pour Linux : un zip déjà construit, son empreinte et sa taille.</summary>
internal sealed record LinuxUpdateManifest(string Version, Uri Download, string Sha256, long Size, string Notes);

/// <summary>
/// La mise à jour « en un clic » de l'installation par script, comme sur Windows : le manifeste est vérifié, le zip est
/// téléchargé avec sa taille et son SHA-256, puis <c>scripts/update-linux.sh</c> bascule l'installation en gardant
/// l'ancienne version. Les calculs restent purs et testables sans réseau.
/// </summary>
internal static class LinuxUpdater
{
    public const long MaxBytes = 300L * 1024 * 1024;
    public const string DefaultManifestUrl = "https://github.com/moideici/nemo-linux/releases/latest/download/manifest.json";

    private static readonly Regex VersionRe = new(@"^\d{1,6}(\.\d{1,6}){1,3}$", RegexOptions.CultureInvariant);
    private static readonly Regex ShaRe = new("^[0-9a-f]{64}$", RegexOptions.CultureInvariant);

    /// <summary>L'adresse du manifeste : variable d'environnement (tests, dépôt local), sinon la dernière release GitHub.</summary>
    public static string ManifestUrl
    {
        get
        {
            var configured = Environment.GetEnvironmentVariable("NEMO_LINUX_UPDATE_MANIFEST");
            return string.IsNullOrWhiteSpace(configured) ? DefaultManifestUrl : configured.Trim();
        }
    }

    public static string ConfigHome
    {
        get
        {
            var root = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            return string.IsNullOrWhiteSpace(root)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config")
                : root;
        }
    }

    public static string ResultPath => Path.Combine(ConfigHome, "nemo-linux", "update-result.json");

    /// <summary>Le manifeste est vérifié champ par champ ; le lien de téléchargement est résolu contre celui du manifeste.</summary>
    public static LinuxUpdateManifest? ParseManifest(string? json, Uri manifestUri)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json.TrimStart('\uFEFF'));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            string? Str(string name) => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
            var version = Str("version");
            var sha = Str("sha256")?.ToLowerInvariant();
            var download = Str("download") ?? Str("url");
            if (version is null || !VersionRe.IsMatch(version) || sha is null || !ShaRe.IsMatch(sha)) return null;
            if (!root.TryGetProperty("size", out var sizeElement) || sizeElement.ValueKind != JsonValueKind.Number ||
                !sizeElement.TryGetInt64(out var size) || size <= 0 || size > MaxBytes) return null;
            if (string.IsNullOrWhiteSpace(download) || ResolveDownloadUri(manifestUri, download) is not { } uri) return null;
            return new LinuxUpdateManifest(version, uri, sha, size, Str("notes") ?? "");
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>HTTPS obligatoire, sauf pour un serveur local de développement (boucle locale).</summary>
    public static bool IsAllowedUpdateUri(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps ||
        (uri.Scheme == Uri.UriSchemeHttp && (uri.IsLoopback || uri.Host is "localhost"));

    public static Uri? ResolveDownloadUri(Uri manifestUri, string download)
    {
        if (string.IsNullOrWhiteSpace(download)) return null;
        if (!Uri.TryCreate(manifestUri, download, out var uri)) return null;
        return IsAllowedUpdateUri(uri) ? uri : null;
    }

    /// <summary>Installer seulement une version plus récente ; une version locale inconnue (build de développement) est acceptée.</summary>
    public static bool IsNewer(string? installed, string published) =>
        string.IsNullOrWhiteSpace(installed) || VersionCheck.Compare(published, installed) > 0;

    /// <summary>Vrai pour l'installation par script dans <c>~/.local/opt</c>, seule installation que Nemo peut remplacer lui-même.</summary>
    public static bool IsScriptInstall(string baseDirectory, string home)
    {
        try
        {
            var install = Path.GetFullPath(baseDirectory).TrimEnd(Path.DirectorySeparatorChar);
            var root = Path.GetFullPath(home).TrimEnd(Path.DirectorySeparatorChar);
            var opt = Path.Combine(root, ".local", "opt") + Path.DirectorySeparatorChar;
            return install.StartsWith(opt, StringComparison.Ordinal) && Directory.Exists(install);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    public static Uri ManifestUri(string? url = null)
    {
        if (!Uri.TryCreate(url ?? ManifestUrl, UriKind.Absolute, out var uri) || !IsAllowedUpdateUri(uri))
            throw new UpdateFailedException(
                "Adresse de manifeste de mise à jour invalide : " + (url ?? ManifestUrl),
                "L'adresse de mise à jour n'est pas valide : demande à la personne qui gère Nemo de la vérifier.");
        return uri;
    }

    public static async Task<LinuxUpdateManifest> FetchManifestAsync(HttpClient http, Uri manifestUri, CancellationToken ct = default)
    {
        HttpResponseMessage response;
        try
        {
            response = await http.GetAsync(manifestUri, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new UpdateFailedException(
                "Manifeste de mise à jour injoignable : " + ex.Message,
                "Nemo n'arrive pas à joindre le serveur de mise à jour. Vérifie la connexion Internet, puis réessaie.");
        }
        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new UpdateFailedException(
                    $"Manifeste de mise à jour : réponse {(int)response.StatusCode}.",
                    "Aucune mise à jour n'est disponible pour le moment : réessaie plus tard.");
            return ParseManifest(body, manifestUri) ?? throw new UpdateFailedException(
                "Manifeste de mise à jour illisible ou incohérent.",
                "La mise à jour proposée est illisible : rien n'a été installé. Réessaie plus tard.");
        }
    }

    /// <summary>Télécharge le zip dans un dossier de travail en vérifiant taille et SHA-256 au passage.</summary>
    public static async Task<string> DownloadPackageAsync(
        HttpClient http,
        LinuxUpdateManifest manifest,
        string workDirectory,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        Directory.CreateDirectory(workDirectory);
        var zip = Path.Combine(workDirectory, "nemo-linux.zip");
        try
        {
            using var response = await http.GetAsync(manifest.Download, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new UpdateFailedException(
                    $"Téléchargement de la mise à jour : réponse {(int)response.StatusCode}.",
                    "Le téléchargement de la mise à jour a échoué : réessaie plus tard.");
            await using var input = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using (var output = new FileStream(zip, FileMode.Create, FileAccess.Write, FileShare.None))
                await ServerUpdate.CopyVerifiedAsync(input, output, manifest.Sha256, manifest.Size, progress, ct).ConfigureAwait(false);
            return zip;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            TryDelete(zip);
            throw new UpdateFailedException(
                "Téléchargement de la mise à jour interrompu : " + ex.Message,
                "Le téléchargement de la mise à jour a été interrompu. Vérifie la connexion Internet, puis réessaie.");
        }
        catch (UpdateFailedException)
        {
            TryDelete(zip);
            throw;
        }
    }

    /// <summary>Extrait le zip vérifié et refuse un paquet qui ne contient pas l'app et le script de bascule.</summary>
    public static string ExtractPackage(string zipPath, string destination)
    {
        if (Directory.Exists(destination)) Directory.Delete(destination, recursive: true);
        Directory.CreateDirectory(destination);
        try
        {
            ZipFile.ExtractToDirectory(zipPath, destination);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            throw new UpdateFailedException(
                "Zip de mise à jour illisible : " + ex.Message,
                "Le fichier de mise à jour est illisible : rien n'a été installé.");
        }

        var root = FindPackageRoot(destination);
        if (!File.Exists(Path.Combine(root, "NemoLinux")) ||
            !File.Exists(Path.Combine(root, "scripts", "update-linux.sh")))
            throw new UpdateFailedException(
                "Zip de mise à jour incomplet : NemoLinux ou scripts/update-linux.sh absent.",
                "Le fichier de mise à jour est incomplet : rien n'a été installé.");
        if (OperatingSystem.IsLinux())
        {
            File.SetUnixFileMode(Path.Combine(root, "NemoLinux"),
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
                UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            File.SetUnixFileMode(Path.Combine(root, "scripts", "update-linux.sh"),
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
                UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        }
        return root;
    }

    /// <summary>Accepte un zip dont tout le contenu est dans un unique dossier racine (habitude de certains outils).</summary>
    public static string FindPackageRoot(string destination)
    {
        if (File.Exists(Path.Combine(destination, "NemoLinux"))) return destination;
        var entries = Directory.GetFileSystemEntries(destination);
        if (entries.Length == 1 && Directory.Exists(entries[0]) &&
            File.Exists(Path.Combine(entries[0], "NemoLinux")))
            return entries[0];
        return destination;
    }

    /// <summary>Les arguments du script de bascule (séparés, donc sans problème d'espaces dans les chemins).</summary>
    public static IReadOnlyList<string> BuildUpdateArguments(
        string packageDirectory,
        string installDirectory,
        int waitPid,
        string resultPath,
        string version) =>
        [
            "--package", packageDirectory,
            "--install-dir", installDirectory,
            "--wait-pid", waitPid.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "--relaunch",
            "--result", resultPath,
            "--version", version
        ];

    /// <summary>Lance le script détaché : il attend la fermeture de Nemo, bascule, teste la nouvelle version puis relance.</summary>
    public static bool StartUpdate(string packageDirectory, string installDirectory, int waitPid, string version)
    {
        var script = Path.Combine(packageDirectory, "scripts", "update-linux.sh");
        if (!File.Exists(script)) return false;
        try
        {
            var start = new ProcessStartInfo("bash")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = packageDirectory
            };
            start.ArgumentList.Add(script);
            foreach (var argument in BuildUpdateArguments(packageDirectory, installDirectory, waitPid, ResultPath, version))
                start.ArgumentList.Add(argument);
            return Process.Start(start) is not null;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            LinuxDiagnosticLog.RecordFault("desktop", ex);
            return false;
        }
    }

    /// <summary>Au démarrage : annonce le résultat de la dernière bascule, puis efface le fichier. Jamais bloquant.</summary>
    public static UpdateResult? TakeResult()
    {
        try
        {
            if (!File.Exists(ResultPath)) return null;
            var result = UpdateResult.Parse(File.ReadAllText(ResultPath));
            File.Delete(ResultPath);
            return result;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
