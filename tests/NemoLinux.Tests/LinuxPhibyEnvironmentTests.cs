using NemoLinux;
using NemoPc.Core.Ai;

namespace NemoLinux.Tests;

public sealed class LinuxPhibyEnvironmentTests
{
    [Fact]
    public async Task Screen_and_clipboard_are_unavailable_by_default()
    {
        var env = new LinuxPhibyEnvironment();

        Assert.Null(env.ActiveWindowTitle());
        Assert.Null(env.ClipboardText());
        Assert.Null(await env.CaptureScreenAsync(CancellationToken.None));
        Assert.Null(env.OpenDocument());
    }

    [Fact]
    public void Only_explicitly_enabled_read_tools_are_exposed()
    {
        using var temp = new TempDirectory();
        var file = Path.Combine(temp.Path, "devoir.txt");
        File.WriteAllText(file, "un devoir");
        var env = new LinuxPhibyEnvironment();
        var permissions = PhibyPermissions.None;
        var source = LinuxPhibyToolSource.Create(env, () => permissions, () => "");

        Assert.Empty(source.Tools);
        Assert.False(source.Owns("modifier_fichier"));
        Assert.False(source.Owns("controle_pc"));

        permissions = permissions with { Screen = true, Clipboard = true };
        Assert.Contains(source.Tools, tool => tool.Name == "capture_ecran");
        Assert.Contains(source.Tools, tool => tool.Name == "presse_papiers");
        Assert.False(source.Owns("lire_fichier_ouvert"));

        env.SetDocument(file);
        permissions = permissions with { OpenFile = true };
        Assert.True(source.Owns("lire_fichier_ouvert"));
        Assert.False(source.Owns("lire_fichier"));

        permissions = permissions with { Folder = true };
        Assert.True(source.Owns("lister_dossier"));
        Assert.True(source.Owns("chercher_dans_dossier"));
        Assert.False(source.Owns("modifier_fichier"));
        Assert.False(source.Owns("controle_pc"));

        permissions = permissions with { Edit = true };
        Assert.True(source.Owns("modifier_fichier"));
        permissions = permissions with { Folder = false };
        Assert.False(source.Owns("modifier_fichier"));

        env.SetDocument(null);
        Assert.False(source.Owns("lire_fichier_ouvert"));
    }

    [Fact]
    public async Task File_edits_require_confirmation_and_keep_the_previous_version()
    {
        using var temp = new TempDirectory();
        var folder = Path.Combine(temp.Path, "course");
        var backups = Path.Combine(temp.Path, "backups");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "notes.md");
        File.WriteAllText(file, "Avant.");
        var approver = new Approver(approved: false);
        var permissions = new PhibyPermissions(Folder: true, Edit: true);
        var source = LinuxPhibyToolSource.Create(new LinuxPhibyEnvironment(), () => permissions, () => folder, approver, () => backups);

        var rejected = await source.CallAsync("modifier_fichier", """{"chemin":"notes.md","remplacer":"Avant.","par":"Après."}""", CancellationToken.None);

        Assert.True(rejected.IsError);
        Assert.Equal("Avant.", File.ReadAllText(file));
        Assert.Equal("notes.md", Assert.Single(approver.Requests).Path);
        Assert.Contains("Avant.", approver.Requests[0].Preview);
        Assert.Contains("Après.", approver.Requests[0].Preview);
        Assert.False(Directory.Exists(backups));

        approver.Approved = true;
        var approved = await source.CallAsync("modifier_fichier", """{"chemin":"notes.md","remplacer":"Avant.","par":"Après."}""", CancellationToken.None);

        Assert.False(approved.IsError);
        Assert.Equal("Après.", File.ReadAllText(file));
        Assert.Equal("Avant.", File.ReadAllText(Assert.Single(Directory.GetFiles(backups))));
    }

    [Fact]
    public async Task File_edits_are_not_exposed_without_both_folder_and_edit_rights()
    {
        using var temp = new TempDirectory();
        var permissions = new PhibyPermissions(Edit: true);
        var source = LinuxPhibyToolSource.Create(new LinuxPhibyEnvironment(), () => permissions, () => temp.Path, new Approver(approved: true));

        Assert.False(source.Owns("modifier_fichier"));
        var outcome = await source.CallAsync("modifier_fichier", """{"chemin":"notes.md","contenu":"Texte."}""", CancellationToken.None);
        Assert.True(outcome.IsError);
        Assert.False(File.Exists(Path.Combine(temp.Path, "notes.md")));
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nemo-linux-phiby-env", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }
        public string Path { get; }
        public void Dispose() { if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true); }
    }

    private sealed class Approver(bool approved) : IPhibyApprover
    {
        public bool Approved { get; set; } = approved;
        public List<FileEditRequest> Requests { get; } = [];
        public Task<bool> ApproveAsync(FileEditRequest request, CancellationToken ct)
        {
            Requests.Add(request);
            return Task.FromResult(Approved);
        }
    }
}
