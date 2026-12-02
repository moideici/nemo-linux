using NemoLinux;

namespace NemoLinux.Tests;

public sealed class LinuxSessionStoreTests
{
    [Fact]
    public void Save_and_load_keeps_a_private_resumable_session()
    {
        using var temp = new TempDirectory();
        var store = new LinuxSessionStore(temp.Path);
        var session = new LinuxActiveSession("0123456789abcdef", "https://nemo.example/exercise/0123456789abcdef", DateTimeOffset.UtcNow, 25, "study");

        store.Save(session);

        Assert.Equal(session, store.Load(DateTimeOffset.UtcNow));
        var path = Path.Combine(temp.Path, "nemo-linux", "active-session.json");
        if (OperatingSystem.IsLinux())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
                File.GetUnixFileMode(Path.GetDirectoryName(path)!));
        }
    }

    [Fact]
    public void Expired_session_is_removed_after_two_hours()
    {
        using var temp = new TempDirectory();
        var store = new LinuxSessionStore(temp.Path);
        var now = DateTimeOffset.UtcNow;
        store.Save(new LinuxActiveSession("0123456789abcdef", "https://nemo.example/exercise/0123456789abcdef", now.AddHours(-3), 25, "study"));

        Assert.Null(store.Load(now));
        Assert.False(File.Exists(Path.Combine(temp.Path, "nemo-linux", "active-session.json")));
    }

    [Fact]
    public void Save_rejects_non_https_urls()
    {
        using var temp = new TempDirectory();
        var store = new LinuxSessionStore(temp.Path);

        Assert.Throws<ArgumentException>(() => store.Save(new LinuxActiveSession("id", "http://example.test/", DateTimeOffset.UtcNow, 25, "study")));
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory() => Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nemo-linux-session-tests", Guid.NewGuid().ToString("N"));
        public string Path { get; }
        public void Dispose()
        {
            if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
        }
    }
}
