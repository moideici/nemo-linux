using NemoLinux;
using NemoPc.Core.Startup;

namespace NemoLinux.Tests;

public sealed class LinuxReleaseNotesStoreTests
{
    [Fact]
    public void Embedded_notes_are_valid_and_newest_first()
    {
        var notes = LinuxReleaseNotesStore.LoadEmbedded();

        Assert.NotEmpty(notes);
        Assert.All(notes, note => Assert.NotEmpty(note.Highlights));
        Assert.Equal(notes.OrderByDescending(note => note.Date, StringComparer.Ordinal).Select(note => note.Id), notes.Select(note => note.Id));
        Assert.Contains(notes, note => note.Id == "2026-12-04-teste-moi");
    }

    [Fact]
    public void Last_seen_note_round_trips_in_a_private_config_folder()
    {
        var root = TempRoot();
        try
        {
            var store = new LinuxReleaseNotesStore(root);
            Assert.Null(store.LoadLastSeenId());

            store.SaveLastSeenId("2026-12-04-teste-moi");

            Assert.Equal("2026-12-04-teste-moi", store.LoadLastSeenId());
            Assert.True(File.Exists(store.FilePath));
            if (OperatingSystem.IsLinux())
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(store.FilePath));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Corrupt_preference_file_is_ignored_instead_of_crashing()
    {
        var root = TempRoot();
        try
        {
            var store = new LinuxReleaseNotesStore(root);
            Directory.CreateDirectory(Path.GetDirectoryName(store.FilePath)!);
            File.WriteAllText(store.FilePath, "{pas du json");

            Assert.Null(store.LoadLastSeenId());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Displayed_version_is_the_project_version()
    {
        Assert.False(string.IsNullOrWhiteSpace(LinuxReleaseNotesStore.AppVersion));
        Assert.StartsWith("0.1.0", LinuxReleaseNotesStore.AppVersion);
    }

    [Fact]
    public void New_notes_are_selected_after_the_last_seen_entry()
    {
        var notes = LinuxReleaseNotesStore.LoadEmbedded();
        var decision = ReleaseNotes.Decide(notes, notes[^1].Id, firstInstall: false);

        Assert.NotEmpty(decision.Show);
        Assert.Equal(notes[0].Id, decision.Show[0].Id);
    }

    private static string TempRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "nemo-linux-release-notes-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }
}
