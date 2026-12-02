using NemoLinux;
using NemoPc.Core.Storage;

namespace NemoLinux.Tests;

public sealed class LinuxSettingsStoreTests
{
    [Fact]
    public void Save_persists_only_a_keyring_reference_and_load_restores_the_config()
    {
        using var temp = new TempDirectory();
        var secrets = new FakeSecretStore();
        var store = new LinuxSettingsStore(temp.Path, secrets);
        var config = new AppConfig(AppConfig.DefaultServerUrl, "nm_secret_test_token");

        store.Save(config);
        var settingsPath = Path.Combine(temp.Path, "nemo-linux", "settings.json");
        var json = File.ReadAllText(settingsPath);

        Assert.DoesNotContain(config.Token, json, StringComparison.Ordinal);
        Assert.Single(secrets.Items);
        Assert.Equal(config, store.Load());
        if (OperatingSystem.IsLinux())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(settingsPath));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
                File.GetUnixFileMode(Path.GetDirectoryName(settingsPath)!));
        }
    }

    [Fact]
    public void Save_replaces_and_removes_the_previous_keyring_item()
    {
        using var temp = new TempDirectory();
        var secrets = new FakeSecretStore();
        var store = new LinuxSettingsStore(temp.Path, secrets);

        store.Save(new AppConfig(AppConfig.DefaultServerUrl, "nm_old_token"));
        store.Save(new AppConfig(AppConfig.DefaultServerUrl, "nm_new_token"));

        Assert.Single(secrets.Items);
        Assert.Equal("nm_new_token", store.Load()!.Token);
        Assert.DoesNotContain("nm_old_token", secrets.Items.Values);
    }

    [Fact]
    public void Load_rejects_non_https_server_urls()
    {
        using var temp = new TempDirectory();
        var store = new LinuxSettingsStore(temp.Path, new FakeSecretStore());
        store.Save(new AppConfig("http://localhost", "nm_token"));

        Assert.Null(store.Load());
    }

    [Fact]
    public void Clear_removes_config_and_keyring_secret()
    {
        using var temp = new TempDirectory();
        var secrets = new FakeSecretStore();
        var store = new LinuxSettingsStore(temp.Path, secrets);
        store.Save(new AppConfig(AppConfig.DefaultServerUrl, "nm_token_to_remove"));

        store.Clear();

        Assert.Null(store.Load());
        Assert.Empty(secrets.Items);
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
        public TempDirectory() => Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nemo-linux-tests", Guid.NewGuid().ToString("N"));
        public string Path { get; }
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
