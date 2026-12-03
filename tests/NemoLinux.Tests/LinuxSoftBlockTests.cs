using NemoLinux;

namespace NemoLinux.Tests;

public sealed class LinuxSoftBlockTests
{
    [Fact]
    public void Rappels_sont_desactives_par_defaut_et_les_mots_cles_restent_prives()
    {
        using var temp = new TempDirectory();
        var store = new LinuxFocusSettingsStore(temp.Path);

        Assert.False(store.Load().Enabled);
        store.Save(true, "Discord, YouTube; discord");
        var loaded = store.Load();

        Assert.True(loaded.Enabled);
        Assert.Equal(["Discord", "YouTube"], loaded.Keywords);
        var file = Path.Combine(temp.Path, "nemo-linux", "focus.json");
        if (OperatingSystem.IsLinux())
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
    }

    [Fact]
    public void Enabling_rappel_without_keywords_is_rejected_and_can_be_disabled_without_them()
    {
        using var temp = new TempDirectory();
        var store = new LinuxFocusSettingsStore(temp.Path);

        Assert.Throws<ArgumentException>(() => store.Save(true, "  , ; "));
        store.Save(false, "");
        Assert.False(store.Load().Enabled);
    }

    [Fact]
    public void Matching_is_local_case_insensitive_and_bounded_to_the_active_session()
    {
        var started = new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);
        var session = new LinuxActiveSession("exercise-1", "https://nemo.example/exercise", started, 25, "session");

        Assert.True(LinuxSoftBlockPolicy.Matches("discord", "Chat", ["Discord"]));
        Assert.True(LinuxSoftBlockPolicy.Matches("firefox", "YouTube", ["youtube"]));
        Assert.False(LinuxSoftBlockPolicy.Matches("firefox", "Maths", ["Discord", "YouTube"]));
        Assert.False(LinuxSoftBlockPolicy.IsSessionActive(session, started.AddSeconds(-1)));
        Assert.True(LinuxSoftBlockPolicy.IsSessionActive(session, started.AddMinutes(24)));
        Assert.False(LinuxSoftBlockPolicy.IsSessionActive(session, started.AddMinutes(25)));
        var settings = LinuxFocusSettingsStore.Normalize(true, ["Discord"]);
        var firstNudge = started.AddMinutes(5);
        Assert.True(LinuxSoftBlockPolicy.ShouldNudge(settings, session, firstNudge, null));
        Assert.False(LinuxSoftBlockPolicy.ShouldNudge(settings, session, firstNudge.AddMinutes(9), firstNudge));
        Assert.True(LinuxSoftBlockPolicy.ShouldNudge(settings, session, firstNudge.AddMinutes(10), firstNudge));
        Assert.False(LinuxSoftBlockPolicy.ShouldNudge(new LinuxFocusSettings(false, ["Discord"]), session, firstNudge, null));
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory() => Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nemo-linux-focus-tests", Guid.NewGuid().ToString("N"));
        public string Path { get; }
        public void Dispose() { if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true); }
    }
}
