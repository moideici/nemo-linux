using System.Security.Cryptography;
using NemoPc.Core.Storage;

namespace NemoRevision;

/// <summary>Où l'application range ses fichiers. <c>NEMO_REVISION_DIR</c> redirige tout (essais).</summary>
public sealed class Dossiers
{
    public string Racine { get; }

    public Dossiers(string? racine = null)
    {
        Racine = racine
            ?? Environment.GetEnvironmentVariable("NEMO_REVISION_DIR")
            ?? Path.Combine(Base(Environment.SpecialFolder.LocalApplicationData), "nemo-revision");
        Directory.CreateDirectory(Racine);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(Racine, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    /// <summary>Sans <c>DoNotVerify</c>, .NET rend un chemin VIDE si le dossier n'existe pas encore (compte neuf).</summary>
    public static string Base(Environment.SpecialFolder dossier) =>
        Environment.GetFolderPath(dossier, Environment.SpecialFolderOption.DoNotVerify);

    public string Config => Path.Combine(Racine, "config.json");
    public string Etat => Path.Combine(Racine, "state.json");
    public string Planning => Path.Combine(Racine, "plan.json");
    public string Ecole => Path.Combine(Racine, "ecoledirecte.json");
    public string Relance => Path.Combine(Racine, "relance");
    public string ChoixEcole => Path.Combine(Racine, "mode-ecole");
    public string Cle => Path.Combine(Racine, "cle");
    public string Journal => Path.Combine(Racine, "journal.log");
    public string Web => Path.Combine(Racine, "web");
}

/// <summary>
/// AES-GCM avec une clé dans un fichier lisible du seul compte. Cela évite le jeton en clair et les
/// retouches à la main ; cela NE protège PAS contre un programme lancé par le même compte.
/// </summary>
public sealed class CleLocale : ISecretProtector
{
    private readonly byte[] _key;

    public CleLocale(string path)
    {
        if (!File.Exists(path))
        {
            var fresh = RandomNumberGenerator.GetBytes(32);
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using var file = new FileStream(path, options);
            file.Write(fresh);
        }
        _key = File.ReadAllBytes(path);
    }

    public byte[] Protect(byte[] plain)
    {
        var result = new byte[12 + 16 + plain.Length];
        RandomNumberGenerator.Fill(result.AsSpan(0, 12));
        using var aes = new AesGcm(_key, 16);
        aes.Encrypt(result.AsSpan(0, 12), plain, result.AsSpan(28), result.AsSpan(12, 16));
        return result;
    }

    public byte[] Unprotect(byte[] data)
    {
        if (data.Length < 28) throw new CryptographicException("Donnée trop courte.");
        var plain = new byte[data.Length - 28];
        using var aes = new AesGcm(_key, 16);
        aes.Decrypt(data.AsSpan(0, 12), data.AsSpan(28), data.AsSpan(12, 16), plain);
        return plain;
    }
}

/// <summary>Journal minimal. Jamais de jeton ni de lien avec sa clé.</summary>
public static class Journal
{
    private static readonly object Gate = new();
    private static string? _path;

    public static void Ouvrir(string path)
    {
        _path = path;
        try
        {
            if (new FileInfo(path) is { Exists: true, Length: > 1_000_000 }) File.Move(path, path + ".1", overwrite: true);
        }
        catch (IOException) { }
    }

    public static void Ecrire(string message)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}";
        Console.WriteLine(line);
        if (_path is null) return;
        lock (Gate)
        {
            try { File.AppendAllText(_path, line + Environment.NewLine); }
            catch (IOException) { }
        }
    }
}
