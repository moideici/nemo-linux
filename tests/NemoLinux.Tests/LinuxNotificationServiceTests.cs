using NemoLinux;

namespace NemoLinux.Tests;

public sealed class LinuxNotificationServiceTests
{
    [Fact]
    public void Notification_values_are_passed_as_separate_arguments()
    {
        var title = "Révision ; touche $HOME";
        var body = "à 09:30 avec \"Phiby\"";

        var start = LinuxNotificationService.CreateStartInfo(title, body);

        Assert.Equal("notify-send", start.FileName);
        Assert.Equal(["--app-name=Nemo Linux", "--urgency=normal", title, body], start.ArgumentList);
        Assert.False(start.UseShellExecute);
    }
}
