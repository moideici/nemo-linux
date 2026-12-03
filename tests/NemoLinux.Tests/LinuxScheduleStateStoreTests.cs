using NemoLinux;

namespace NemoLinux.Tests;

public sealed class LinuxScheduleStateStoreTests
{
    [Fact]
    public void Warning_and_handled_session_ids_survive_restart()
    {
        using var temp = new TempDirectory();
        var now = DateTimeOffset.UtcNow;
        var first = new LinuxScheduleStateStore(temp.Path);
        first.MarkWarned("slot-a", now);
        first.MarkHandled("slot-b", now);

        var restored = new LinuxScheduleStateStore(temp.Path);

        Assert.Contains("slot-a", restored.Warned);
        Assert.Contains("slot-b", restored.Handled);
    }

    [Fact]
    public void Automatic_start_is_opt_in_and_attempts_survive_restart()
    {
        using var temp = new TempDirectory();
        var now = DateTimeOffset.UtcNow;
        var first = new LinuxScheduleStateStore(temp.Path);

        Assert.False(first.AutoStartPlannedSessions);
        first.SetAutoStartPlannedSessions(true, now);
        first.MarkAutomaticAttempted("slot-a", now);

        var restored = new LinuxScheduleStateStore(temp.Path);
        Assert.True(restored.AutoStartPlannedSessions);
        Assert.Contains("slot-a", restored.AutomaticAttempted);
    }

    [Fact]
    public void Background_reminders_are_opt_in_and_daily_notice_survives_restart()
    {
        using var temp = new TempDirectory();
        var now = DateTimeOffset.UtcNow;
        var first = new LinuxScheduleStateStore(temp.Path);

        Assert.False(first.BackgroundReminders);
        first.SetBackgroundReminders(true, now);
        first.MarkReviewNotified("2026-12-03", now);

        var restored = new LinuxScheduleStateStore(temp.Path);
        Assert.True(restored.BackgroundReminders);
        Assert.Equal("2026-12-03", restored.LastReviewNotifiedDay);
    }

    [Fact]
    public void Background_error_notification_has_a_persistent_fifteen_minute_cooldown()
    {
        using var temp = new TempDirectory();
        var now = DateTimeOffset.UtcNow;
        var first = new LinuxScheduleStateStore(temp.Path);

        Assert.True(first.TryMarkBackgroundErrorNotified(now));
        Assert.False(new LinuxScheduleStateStore(temp.Path).TryMarkBackgroundErrorNotified(now.AddMinutes(14)));
        Assert.True(new LinuxScheduleStateStore(temp.Path).TryMarkBackgroundErrorNotified(now.AddMinutes(15)));
    }

    [Fact]
    public void Old_session_ids_are_pruned_and_state_file_is_private()
    {
        using var temp = new TempDirectory();
        var now = DateTimeOffset.UtcNow;
        var store = new LinuxScheduleStateStore(temp.Path);
        store.MarkWarned("old", now);
        store.MarkHandled("current", now.AddDays(8));

        var restored = new LinuxScheduleStateStore(temp.Path);
        Assert.DoesNotContain("old", restored.Warned);
        Assert.Contains("current", restored.Handled);

        if (OperatingSystem.IsLinux())
        {
            var file = Path.Combine(temp.Path, "nemo-linux", "schedule.json");
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
        }
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory() => Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nemo-linux-state-tests", Guid.NewGuid().ToString("N"));
        public string Path { get; }
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
