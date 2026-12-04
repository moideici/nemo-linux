namespace NemoLinux;

/// <summary>
/// Le protocole minimal qui remplace le raccourci global Windows : un second lancement transmet la section demandée
/// (« phiby », « jacob »…) à l'instance déjà ouverte, puis quitte. Le socket vit dans le dossier runtime de l'utilisateur.
/// </summary>
internal static class LinuxInstanceIpc
{
    public const string DefaultSection = "home";

    private static readonly string[] Sections = ["home", "ecole", "phiby", "jacob", "settings"];

    public static bool IsKnownSection(string? section) => section is not null && Array.IndexOf(Sections, section) >= 0;

    public static string NormalizeSection(string? section) => IsKnownSection(section) ? section! : DefaultSection;

    /// <summary>La section demandée par les arguments (<c>--phiby</c>, <c>--jacob</c>…), sinon l'accueil.</summary>
    public static string SectionFromArgs(IReadOnlyList<string> args)
    {
        foreach (var argument in args)
        {
            var name = argument.TrimStart('-').ToLowerInvariant();
            if (IsKnownSection(name)) return name;
        }
        return DefaultSection;
    }

    public static int TabIndex(string? section) => NormalizeSection(section) switch
    {
        "ecole" => 1,
        "phiby" => 2,
        "jacob" => 3,
        "settings" => 4,
        _ => 0
    };

    /// <summary>Le socket privé : <c>$XDG_RUNTIME_DIR/nemo-linux/instance.sock</c>, ou un dossier temporaire par utilisateur.</summary>
    public static string SocketPath(string? runtimeDir = null)
    {
        var root = string.IsNullOrWhiteSpace(runtimeDir)
            ? Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR")
            : runtimeDir;
        if (string.IsNullOrWhiteSpace(root))
            root = Path.Combine(Path.GetTempPath(), "nemo-linux-" + Environment.UserName);
        return Path.Combine(root, "nemo-linux", "instance.sock");
    }

    public static string FormatSection(string? section) => "section " + NormalizeSection(section);

    public static string? ParseSection(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        var parts = line.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 2 && parts[0] == "section" && IsKnownSection(parts[1]) ? parts[1] : null;
    }

    /// <summary>Envoie la section à une instance existante ; false si personne n'écoute (premier lancement ou socket périmé).</summary>
    public static bool TrySend(string socketPath, string? section, TimeSpan? timeout = null)
    {
        if (!OperatingSystem.IsLinux() || !File.Exists(socketPath)) return false;
        try
        {
            using var socket = new System.Net.Sockets.Socket(
                System.Net.Sockets.AddressFamily.Unix,
                System.Net.Sockets.SocketType.Stream,
                System.Net.Sockets.ProtocolType.Unspecified);
            using var cts = new CancellationTokenSource(timeout ?? TimeSpan.FromMilliseconds(500));
            socket.Connect(new System.Net.Sockets.UnixDomainSocketEndPoint(socketPath));
            using var stream = new System.Net.Sockets.NetworkStream(socket, ownsSocket: false);
            using var writer = new StreamWriter(stream);
            writer.WriteLine(FormatSection(section));
            writer.Flush();
            return true;
        }
        catch (Exception ex) when (ex is System.Net.Sockets.SocketException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
