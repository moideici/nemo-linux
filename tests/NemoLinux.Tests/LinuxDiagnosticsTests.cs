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
}
