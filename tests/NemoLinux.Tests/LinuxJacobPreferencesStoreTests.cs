using NemoLinux;

namespace NemoLinux.Tests;

public sealed class LinuxJacobPreferencesStoreTests
{
    [Fact]
    public void Auto_review_is_off_by_default_and_survives_restart()
    {
        using var temp = new TempDirectory();
        var store = new LinuxJacobPreferencesStore(temp.Path);

        Assert.False(store.Load().AutoReview);
        Assert.Equal("native", store.Load().Assistant);
        store.Save(new LinuxJacobPreferences(AutoReview: true, Assistant: "chatgpt-site"));

        var file = Path.Combine(temp.Path, "nemo-linux", "jacob.json");
        var saved = new LinuxJacobPreferencesStore(temp.Path).Load();
        Assert.True(saved.AutoReview);
        Assert.Equal("chatgpt-site", saved.Assistant);
        if (OperatingSystem.IsLinux())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
                File.GetUnixFileMode(Path.GetDirectoryName(file)!));
        }
    }

    [Fact]
    public void Unknown_assistant_choice_falls_back_to_native()
    {
        using var temp = new TempDirectory();
        var store = new LinuxJacobPreferencesStore(temp.Path);
        store.Save(new LinuxJacobPreferences(Assistant: "unexpected"));
        Assert.Equal("native", new LinuxJacobPreferencesStore(temp.Path).Load().Assistant);
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory() => Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nemo-linux-jacob-preferences", Guid.NewGuid().ToString("N"));
        public string Path { get; }
        public void Dispose() { if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true); }
    }
}
