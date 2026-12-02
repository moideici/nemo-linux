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
