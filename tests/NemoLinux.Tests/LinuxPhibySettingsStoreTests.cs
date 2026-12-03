using NemoLinux;
using NemoPc.Core.Ai;

namespace NemoLinux.Tests;

public sealed class LinuxPhibySettingsStoreTests
{
    [Fact]
    public void Save_keeps_the_api_key_in_secret_store_and_only_persists_its_reference()
    {
        using var temp = new TempDirectory();
        var secrets = new FakeSecretStore();
        var store = new LinuxPhibySettingsStore(temp.Path, secrets);

        store.Save(AiProviders.Gemini, "gemini-2.5-flash", "AIza_private_test_key");

        var file = Path.Combine(temp.Path, "nemo-linux", "phiby.json");
        var json = File.ReadAllText(file);
        Assert.DoesNotContain("AIza_private_test_key", json, StringComparison.Ordinal);
        Assert.Equal("AIza_private_test_key", store.Load()!.ApiKey);
        Assert.Single(secrets.Items);
        if (OperatingSystem.IsLinux())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
                File.GetUnixFileMode(Path.GetDirectoryName(file)!));
        }
    }

    [Fact]
    public void Replacing_a_key_removes_the_old_secret_and_clear_removes_the_account()
    {
        using var temp = new TempDirectory();
        var secrets = new FakeSecretStore();
        var store = new LinuxPhibySettingsStore(temp.Path, secrets);
        store.Save(AiProviders.Gemini, "gemini-2.5-flash", "old-key-value");
        store.Save(AiProviders.ClaudeApi, "claude-sonnet-5-5", "new-key-value");

        Assert.Single(secrets.Items);
        Assert.Equal("new-key-value", store.Load()!.ApiKey);
        store.Clear();
        Assert.Null(store.Load());
        Assert.Empty(secrets.Items);
    }

    [Fact]
    public void Blank_key_can_keep_the_saved_key_but_cannot_create_a_new_account()
    {
        using var temp = new TempDirectory();
        var store = new LinuxPhibySettingsStore(temp.Path, new FakeSecretStore());

        Assert.Throws<ArgumentException>(() => store.Save(AiProviders.Gemini, "gemini-2.5-flash", ""));
        store.Save(AiProviders.Gemini, "gemini-2.5-flash", "saved-key-value");
        store.Save(AiProviders.Gemini, "gemini-2.5-pro", "");

        Assert.Equal("saved-key-value", store.Load()!.ApiKey);
        Assert.Equal("gemini-2.5-pro", store.Load()!.Settings.Model);
    }

    [Fact]
    public void OpenAi_tokens_are_encrypted_in_the_config_vault_and_read_back_for_the_client()
    {
        using var temp = new TempDirectory();
        var secrets = new FakeSecretStore();
        using var store = new LinuxPhibySettingsStore(temp.Path, secrets);
        var tokens = new OpenAiTokens("access-private", "refresh-private", "id-private", "account-private", DateTimeOffset.UtcNow.AddHours(1));

        store.SaveOpenAi(tokens, "gpt-5.1");

        var settings = File.ReadAllText(Path.Combine(temp.Path, "nemo-linux", "phiby.json"));
        var vault = File.ReadAllText(Path.Combine(temp.Path, "nemo-linux", "ai-secrets.json"));
        Assert.DoesNotContain("access-private", settings, StringComparison.Ordinal);
        Assert.DoesNotContain("refresh-private", vault, StringComparison.Ordinal);
        Assert.Equal(tokens.Serialize(), store.Load()!.ApiKey);
        using var http = new HttpClient();
        Assert.IsType<OpenAiCodexClient>(store.CreateClient(http, store.Load()!));
        Assert.Contains("ai-vault-master-key", secrets.Items.Keys);
        if (OperatingSystem.IsLinux())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite,
                File.GetUnixFileMode(Path.Combine(temp.Path, "nemo-linux", "ai-secrets.json")));
        }
    }

    [Fact]
    public void Forgetting_openai_removes_tokens_and_switching_provider_clears_the_previous_api_key()
    {
        using var temp = new TempDirectory();
        var secrets = new FakeSecretStore();
        using var store = new LinuxPhibySettingsStore(temp.Path, secrets);
        store.Save(AiProviders.Gemini, "gemini-2.5-flash", "old-key-value");
        store.SaveOpenAi(new OpenAiTokens("a", "r", null, null, DateTimeOffset.UtcNow.AddHours(1)), "gpt-5.1");

        Assert.DoesNotContain("old-key-value", secrets.Items.Values);
        Assert.NotNull(store.Load()!.ApiKey);
        store.Clear();
        Assert.Null(store.Load());
    }

    [Fact]
    public void OpenAi_settings_without_a_valid_token_are_not_reported_as_connected()
    {
        using var temp = new TempDirectory();
        var directory = Path.Combine(temp.Path, "nemo-linux");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "phiby.json"),
            "{\"Provider\":\"openai\",\"Model\":\"gpt-5.1\",\"SecretId\":\"openai-tokens\"}");
        using var store = new LinuxPhibySettingsStore(temp.Path, new FakeSecretStore());

        Assert.Null(store.Load());
    }

    [Fact]
    public void Saved_api_key_provider_constructs_its_matching_client_for_connection_checks()
    {
        using var temp = new TempDirectory();
        var secrets = new FakeSecretStore();
        using var store = new LinuxPhibySettingsStore(temp.Path, secrets);
        using var http = new HttpClient();

        store.Save(AiProviders.Gemini, "gemini-2.5-flash", "gemini-test-key");
        Assert.IsType<GeminiClient>(store.CreateClient(http, store.Load()!));
        store.Save(AiProviders.ClaudeApi, "claude-test-model", "claude-test-key");
        Assert.IsType<AnthropicClient>(store.CreateClient(http, store.Load()!));
    }

    [Fact]
    public void Jacob_uses_the_same_saved_provider_and_model_as_Phiby()
    {
        using var temp = new TempDirectory();
        var secrets = new FakeSecretStore();
        using var store = new LinuxPhibySettingsStore(temp.Path, secrets);
        using var http = new HttpClient();

        store.SaveOpenAi(new OpenAiTokens("access", "refresh", null, null, DateTimeOffset.UtcNow.AddHours(1)), "gpt-5.1");
        var openAi = Assert.Single(LinuxJacobRuntime.CreateAssistantAttempts(store, http));
        Assert.Equal(AiProviders.OpenAi, openAi.ProviderId);
        Assert.Equal("OpenAI", openAi.Label);
        Assert.Equal("gpt-5.1", openAi.Choice.Model);
        Assert.IsType<OpenAiCodexClient>(openAi.Client);

        store.Save(AiProviders.ClaudeApi, "claude-test-model", "claude-test-key");
        var claude = Assert.Single(LinuxJacobRuntime.CreateAssistantAttempts(store, http));
        Assert.Equal("Claude", claude.Label);
        Assert.Equal("claude-test-model", claude.Choice.Model);
        Assert.IsType<AnthropicClient>(claude.Client);
    }

    private sealed class FakeSecretStore : ISecretStore
    {
        public Dictionary<string, string> Items { get; } = new(StringComparer.Ordinal);
        public void Store(string id, string value) => Items.Add(id, value);
        public string Lookup(string id) => Items.TryGetValue(id, out var value) ? value : throw new InvalidOperationException("missing secret");
        public void Clear(string id) => Items.Remove(id);
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory() => Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nemo-linux-phiby-tests", Guid.NewGuid().ToString("N"));
        public string Path { get; }
        public void Dispose() { if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true); }
    }
}
