using System.Diagnostics;
using System.Text.Json;
using NemoPc.Core.Storage;

namespace NemoLinux;

internal sealed class LinuxSettingsStore
{
    private readonly string _path;

    public LinuxSettingsStore()
    {
        var root = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        if (string.IsNullOrWhiteSpace(root)) root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        _path = Path.Combine(root, "nemo-linux", "settings.json");
    }

    public AppConfig? Load()
    {
        if (!File.Exists(_path)) return null;
        var file = JsonSerializer.Deserialize<SettingsFile>(File.ReadAllText(_path));
        if (file is null || AppConfig.NormalizeServerUrl(file.ServerUrl) is not { } server || string.IsNullOrWhiteSpace(file.SecretId)) return null;
        var token = SecretTool.Lookup(file.SecretId);
        return new AppConfig(server, token);
    }

    public void Save(AppConfig config)
    {
        var prior = ReadFile();
        var id = Guid.NewGuid().ToString("N");
        SecretTool.Store(id, config.Token);
        var saved = false;
        try
        {
            var directory = Path.GetDirectoryName(_path)!;
            Directory.CreateDirectory(directory);
            SetDirectoryPermissions(directory);
            var temp = _path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(new SettingsFile(config.ServerUrl, id)));
            SetFilePermissions(temp);
            File.Move(temp, _path, overwrite: true);
            saved = true;
            SetFilePermissions(_path);
        }
        catch
        {
            if (!saved) SecretTool.Clear(id);
            throw;
        }
        if (!string.IsNullOrWhiteSpace(prior?.SecretId) && prior.SecretId != id)
        {
            try { SecretTool.Clear(prior.SecretId); }
            catch { /* Le nouveau jeton est déjà enregistré et utilisable. */ }
        }
    }

    private SettingsFile? ReadFile()
    {
        try { return File.Exists(_path) ? JsonSerializer.Deserialize<SettingsFile>(File.ReadAllText(_path)) : null; }
        catch (JsonException) { return null; }
    }

    private static void SetDirectoryPermissions(string path)
    {
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    private static void SetFilePermissions(string path)
    {
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    private sealed record SettingsFile(string ServerUrl, string SecretId);
}

internal static class SecretTool
{
    public static void Store(string id, string value)
    {
        var result = Run(["store", "--label=Nemo Linux access token", "application", "nemo-linux", "key", id], value);
        if (result.ExitCode != 0) throw Unavailable(result.Error);
    }

    public static string Lookup(string id)
    {
        var result = Run(["lookup", "application", "nemo-linux", "key", id]);
        if (result.ExitCode != 0 || string.IsNullOrWhiteSpace(result.Output)) throw Unavailable(result.Error);
        return result.Output.TrimEnd('\r', '\n');
    }

    public static void Clear(string id)
    {
        var result = Run(["clear", "application", "nemo-linux", "key", id]);
        if (result.ExitCode != 0) throw Unavailable(result.Error);
    }

    private static (int ExitCode, string Output, string Error) Run(string[] args, string? input = null)
    {
        try
        {
            var start = new ProcessStartInfo("secret-tool") { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
            foreach (var arg in args) start.ArgumentList.Add(arg);
            using var process = Process.Start(start) ?? throw new InvalidOperationException("secret-tool n'a pas démarré.");
            if (input is not null) process.StandardInput.Write(input);
            process.StandardInput.Close();
            var output = process.StandardOutput.ReadToEnd();
            var error = process.StandardError.ReadToEnd();
            process.WaitForExit();
            return (process.ExitCode, output, error);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            throw Unavailable(ex.Message);
        }
    }

    private static InvalidOperationException Unavailable(string? detail) => new(
        "Impossible d'accéder au trousseau Secret Service. Installe et déverrouille un trousseau compatible (par exemple gnome-keyring), puis reconnecte Nemo. " + detail);
}
