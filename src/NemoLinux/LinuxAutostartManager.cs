namespace NemoLinux;

internal sealed class LinuxAutostartManager
{
    private readonly string _path;
    private readonly string _executable;
    private readonly string _assembly;

    public LinuxAutostartManager()
        : this(GetConfigHome(), Environment.ProcessPath ?? throw new InvalidOperationException("Chemin de l'application inconnu."),
            GetEntryAssemblyPath()) { }

    internal LinuxAutostartManager(string configHome, string executable, string assembly)
    {
        _path = Path.Combine(configHome, "autostart", "nemo-linux.desktop");
        _executable = executable;
        _assembly = assembly;
    }

    public bool IsEnabled => File.Exists(_path);

    public void SetEnabled(bool enabled)
    {
        if (!enabled)
        {
            if (File.Exists(_path)) File.Delete(_path);
            return;
        }

        var directory = Path.GetDirectoryName(_path)!;
        Directory.CreateDirectory(directory);
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var content = "[Desktop Entry]\nType=Application\nName=Nemo\nComment=Planning et révisions\nExec=" + ExecCommand(_executable, _assembly)
            + "\nTerminal=false\nX-GNOME-Autostart-enabled=true\n";
        var temp = _path + ".tmp";
        File.WriteAllText(temp, content);
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.Move(temp, _path, overwrite: true);
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(_path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    internal static string ExecCommand(string executable, string assembly)
    {
        var command = QuoteExecArgument(executable);
        if (string.IsNullOrWhiteSpace(assembly)) return command;
        if (Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            command += " " + QuoteExecArgument(assembly);
        return command;
    }

    private static string QuoteExecArgument(string value) =>
        "\"" + value.Replace("%", "%%", StringComparison.Ordinal)
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    private static string GetConfigHome()
    {
        var root = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        return string.IsNullOrWhiteSpace(root)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config")
            : root;
    }

    private static string GetEntryAssemblyPath()
    {
        var name = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name;
        return string.IsNullOrWhiteSpace(name) ? "" : Path.Combine(AppContext.BaseDirectory, name + ".dll");
    }
}
