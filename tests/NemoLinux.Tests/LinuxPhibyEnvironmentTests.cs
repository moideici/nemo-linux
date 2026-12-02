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

        env.SetDocument(null);
        Assert.False(source.Owns("lire_fichier_ouvert"));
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
}
