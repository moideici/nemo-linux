using NemoLinux;

namespace NemoLinux.Tests;

public sealed class LinuxAppearanceStoreTests
{
    [Fact]
    public void System_is_default_and_light_or_dark_selection_survives_restart()
    {
        using var temp = new TempDirectory();
        var store = new LinuxAppearanceStore(temp.Path);

        Assert.Equal("system", store.Load());
        store.Save("dark");
        Assert.Equal("dark", new LinuxAppearanceStore(temp.Path).Load());
        store.Save("light");
        Assert.Equal("light", new LinuxAppearanceStore(temp.Path).Load());
        Assert.Equal("system", LinuxAppearanceStore.Normalize("unknown"));

        var file = Path.Combine(temp.Path, "nemo-linux", "appearance.json");
        if (OperatingSystem.IsLinux())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
                File.GetUnixFileMode(Path.GetDirectoryName(file)!));
        }
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory() => Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nemo-linux-appearance", Guid.NewGuid().ToString("N"));
        public string Path { get; }
        public void Dispose() { if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true); }
    }
}
