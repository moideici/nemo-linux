using NemoLinux;

namespace NemoLinux.Tests;

public sealed class LinuxAutostartManagerTests
{
    [Fact]
    public void Autostart_file_is_created_and_removed_for_the_user()
    {
        using var temp = new TempDirectory();
        var manager = new LinuxAutostartManager(temp.Path, "/opt/Nemo Linux/nemo-linux", "");

        manager.SetEnabled(true);
        var desktopFile = Path.Combine(temp.Path, "autostart", "nemo-linux.desktop");
        var contents = File.ReadAllText(desktopFile);
        Assert.True(manager.IsEnabled);
        Assert.Contains("Name=Nemo", contents, StringComparison.Ordinal);
        Assert.Contains("Exec=\"/opt/Nemo Linux/nemo-linux\"", contents, StringComparison.Ordinal);
        Assert.Contains("Terminal=false", contents, StringComparison.Ordinal);

        manager.SetEnabled(false);
        Assert.False(manager.IsEnabled);
        Assert.False(File.Exists(desktopFile));
    }

    [Fact]
    public void Dotnet_host_command_quotes_arguments_and_escapes_desktop_field_codes()
    {
        var command = LinuxAutostartManager.ExecCommand("/opt/dotnet/dotnet", "/home/student/Nemo 100%/NemoLinux.dll");

        Assert.Equal("\"/opt/dotnet/dotnet\" \"/home/student/Nemo 100%%/NemoLinux.dll\"", command);
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory() => Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nemo-linux-autostart-tests", Guid.NewGuid().ToString("N"));
        public string Path { get; }
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
