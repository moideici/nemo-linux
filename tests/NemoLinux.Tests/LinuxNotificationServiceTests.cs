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

    [Fact]
    public void Action_notification_quotes_label_as_one_argument_and_captures_action_id()
    {
        var start = LinuxNotificationService.CreateActionStartInfo("Titre", "Corps", "Ouvrir la relecture");

        Assert.Equal("--action=open=Ouvrir la relecture", start.ArgumentList[^1]);
        Assert.True(start.RedirectStandardOutput);
        Assert.False(start.UseShellExecute);
    }
}
