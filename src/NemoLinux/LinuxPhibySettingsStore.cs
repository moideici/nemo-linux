using System.Text.Json;
using NemoPc.Core.Ai;

namespace NemoLinux;

internal sealed record LinuxPhibySettings(string Provider, string Model, string SecretId);
internal sealed record LinuxPhibyAccount(LinuxPhibySettings Settings, string ApiKey);

internal sealed class LinuxPhibySettingsStore : IDisposable
{
    private readonly string _path;
    private readonly ISecretStore _secrets;
    private readonly LinuxKeyringSecretProtector _vaultProtector;
    private readonly SecretVault _vault;

    public LinuxPhibySettingsStore() : this(GetConfigHome(), new SecretToolSecretStore()) { }

    internal LinuxPhibySettingsStore(string configHome, ISecretStore secrets)
    {
        _path = Path.Combine(configHome, "nemo-linux", "phiby.json");
        _secrets = secrets;
        _vaultProtector = new LinuxKeyringSecretProtector(secrets, "ai-vault-master-key", "IA");
        _vault = new SecretVault(Path.Combine(configHome, "nemo-linux", "ai-secrets.json"), _vaultProtector);
    }

    public LinuxPhibyAccount? Load()
    {
        if (!File.Exists(_path)) return null;
        try
        {
            var settings = JsonSerializer.Deserialize<LinuxPhibySettings>(File.ReadAllText(_path));
            if (!IsValid(settings)) return null;
            var secret = settings!.Provider == AiProviders.OpenAi
                ? _vault.Get(SecretVault.OpenAiTokens) ?? ""
                : _secrets.Lookup(settings.SecretId);
            if (settings.Provider == AiProviders.OpenAi && OpenAiTokens.Parse(secret) is null) return null;
            return new LinuxPhibyAccount(settings, secret);
        }
        catch (JsonException) { return null; }
    }

    public void Save(string provider, string model, string? apiKey)
    {
        provider = provider.Trim();
        model = model.Trim();
        if (provider is not (AiProviders.Gemini or AiProviders.ClaudeApi))
            throw new ArgumentException("Choisis Gemini ou Claude (clé d'API).", nameof(provider));
        if (model.Length is < 1 or > 120 || model.Any(char.IsControl))
            throw new ArgumentException("L'identifiant de modèle est invalide.", nameof(model));

        var prior = ReadSettings();
        string? id = null;
        if (string.IsNullOrWhiteSpace(apiKey) && prior?.Provider == provider && _secrets.Lookup(prior.SecretId) is { Length: > 0 })
            id = prior.SecretId;
        else
        {
            if (string.IsNullOrWhiteSpace(apiKey)) throw new ArgumentException("Entre une clé d'API pour ce fournisseur.", nameof(apiKey));
            id = "phiby-" + Guid.NewGuid().ToString("N");
            _secrets.Store(id, apiKey.Trim());
        }

        var settings = new LinuxPhibySettings(provider, model, id);
        var directory = Path.GetDirectoryName(_path)!;
        var temp = _path + ".tmp";
        var saved = false;
        try
        {
            Directory.CreateDirectory(directory);
            SetDirectoryPermissions(directory);
            File.WriteAllText(temp, JsonSerializer.Serialize(settings));
            SetFilePermissions(temp);
            File.Move(temp, _path, overwrite: true);
            saved = true;
            SetFilePermissions(_path);
        }
        catch
        {
            if (!saved && prior?.SecretId != id) _secrets.Clear(id);
            throw;
        }

        if (prior?.SecretId is { Length: > 0 } old && old != id)
        {
            try
            {
                if (prior.Provider == AiProviders.OpenAi) _vault.Remove(SecretVault.OpenAiTokens);
                else _secrets.Clear(old);
            }
            catch { /* Le nouveau secret est déjà enregistré et référencé. */ }
        }
    }

    public void SaveOpenAi(OpenAiTokens tokens, string model)
    {
        model = model.Trim();
        if (model.Length is < 1 or > 120 || model.Any(char.IsControl))
            throw new ArgumentException("L'identifiant de modèle est invalide.", nameof(model));
        var prior = ReadSettings();
        var directory = Path.GetDirectoryName(_path)!;
        Directory.CreateDirectory(directory);
        SetDirectoryPermissions(directory);
        _vault.Set(SecretVault.OpenAiTokens, tokens.Serialize());
        WriteSettings(new LinuxPhibySettings(AiProviders.OpenAi, model, SecretVault.OpenAiTokens));
        if (prior?.Provider is not null and not AiProviders.OpenAi && !string.IsNullOrWhiteSpace(prior.SecretId))
        {
            try { _secrets.Clear(prior.SecretId); }
            catch { /* La connexion OpenAI est déjà enregistrée. */ }
        }
    }

    public ILlmClient CreateClient(HttpClient http, LinuxPhibyAccount account) => account.Settings.Provider switch
    {
        AiProviders.OpenAi => new OpenAiCodexClient(http, new OpenAiDeviceAuth(http), _vault),
        AiProviders.ClaudeApi => new AnthropicClient(http, () => account.ApiKey),
        _ => new GeminiClient(http, () => account.ApiKey)
    };

    public void Clear()
    {
        var prior = ReadSettings();
        if (prior?.Provider == AiProviders.OpenAi) _vault.Remove(SecretVault.OpenAiTokens);
        else if (prior?.SecretId is { Length: > 0 } id) _secrets.Clear(id);
        if (File.Exists(_path)) File.Delete(_path);
    }

    private LinuxPhibySettings? ReadSettings()
    {
        try { return File.Exists(_path) ? JsonSerializer.Deserialize<LinuxPhibySettings>(File.ReadAllText(_path)) : null; }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { return null; }
    }

    private static bool IsValid(LinuxPhibySettings? settings) => settings is not null &&
        settings.Provider is AiProviders.Gemini or AiProviders.ClaudeApi or AiProviders.OpenAi &&
        !string.IsNullOrWhiteSpace(settings.Model) && !string.IsNullOrWhiteSpace(settings.SecretId);

    private void WriteSettings(LinuxPhibySettings settings)
    {
        var directory = Path.GetDirectoryName(_path)!;
        var temp = _path + ".tmp";
        Directory.CreateDirectory(directory);
        SetDirectoryPermissions(directory);
        File.WriteAllText(temp, JsonSerializer.Serialize(settings));
        SetFilePermissions(temp);
        File.Move(temp, _path, overwrite: true);
        SetFilePermissions(_path);
    }

    public void Dispose() => _vaultProtector.Dispose();

    private static void SetDirectoryPermissions(string path)
    {
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    private static void SetFilePermissions(string path)
    {
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    private static string GetConfigHome()
    {
        var root = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        return string.IsNullOrWhiteSpace(root)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config")
            : root;
    }
}
