using NemoLinux;
using NemoPc.Core.Ai;

namespace NemoLinux.Tests;

public sealed class LinuxDiagnosticsTests
{
    [Fact]
    public void Report_is_machine_readable_and_does_not_include_account_or_secret_values()
    {
        var report = LinuxDiagnostics.Capture(DateTimeOffset.UnixEpoch);
        var json = LinuxDiagnostics.Serialize(report);

        Assert.Contains("nemo-linux-diagnostic-v1", json, StringComparison.Ordinal);
        Assert.Contains("secret-tool", json, StringComparison.Ordinal);
        Assert.Contains("navigateur_natif", json, StringComparison.Ordinal);
        Assert.Contains("1970-01-01", json, StringComparison.Ordinal);
        Assert.Contains("ni jeton", json, StringComparison.Ordinal);
        Assert.DoesNotContain("access_token=", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Bearer ", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(AiProviders.OpenAi, json, StringComparison.Ordinal);
        Assert.DoesNotContain("http://", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("https://", json, StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(report.Checks);
    }

    [Fact]
    public void Local_log_keeps_only_safe_exception_metadata()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "errors.jsonl");
        LinuxDiagnosticLog.RecordFaultAt(path, "account", new InvalidOperationException("Bearer access-private /home/student/private.txt"));
        LinuxDiagnosticLog.RecordFaultAt(path, "Bearer secret", new UnauthorizedAccessException("private file path"));

        var stored = File.ReadAllText(path);
        var recent = LinuxDiagnosticLog.ReadRecentFrom(path);

        Assert.DoesNotContain("access-private", stored, StringComparison.Ordinal);
        Assert.DoesNotContain("private.txt", stored, StringComparison.Ordinal);
        Assert.Equal(2, recent.Count);
        Assert.Equal("account", recent[0].Area);
        Assert.Equal(nameof(InvalidOperationException), recent[0].ExceptionType);
        Assert.Equal("application", recent[1].Area);
        Assert.Equal(nameof(UnauthorizedAccessException), recent[1].ExceptionType);
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory() => Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nemo-linux-diagnostic-tests", Guid.NewGuid().ToString("N"));
        public string Path { get; }
        public void Dispose() { if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true); }
    }
}
