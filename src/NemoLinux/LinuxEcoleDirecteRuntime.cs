using System.Net.Http;
using NemoPc.Core.Api;
using NemoPc.Core.EcoleDirecte;
using NemoPc.Core.Storage;

namespace NemoLinux;

internal sealed class LinuxEcoleDirecteRuntime : IDisposable
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(40) };
    private readonly LinuxKeyringSecretProtector _protector = new();
    private readonly EdAccountStore _store;

    public LinuxEcoleDirecteRuntime(AppConfig config)
    {
        var directory = Path.Combine(GetDataHome(), "nemo-linux");
        Directory.CreateDirectory(directory);
        if (OperatingSystem.IsLinux())
            File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        _store = new EdAccountStore(Path.Combine(directory, "ecoledirecte.json"), _protector);
        var api = new NemoApiClient(_http, config);
        Service = new EdService(() => new EdClient(), _store,
            (json, ct) => api.PushEcoleDirecteAsync(json, ct),
            ct => api.ForgetEcoleDirecteAsync(ct));
    }

    public EdService Service { get; }
    public void EnsureSecureStorage() => _protector.EnsureReady();

    public void Dispose()
    {
        _http.Dispose();
        _protector.Dispose();
    }

    private static string GetDataHome()
    {
        var root = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        return string.IsNullOrWhiteSpace(root)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share")
            : root;
    }
}
