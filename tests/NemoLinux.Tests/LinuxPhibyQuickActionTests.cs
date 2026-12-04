using NemoLinux;

namespace NemoLinux.Tests;

public sealed class LinuxPhibyQuickActionTests
{
    [Theory]
    [InlineData("indice", "/indice", "Donne-moi un indice pour avancer, sans me donner la réponse.")]
    [InlineData("etapes", "/etapes", "Aide-moi étape par étape : pose-moi la première question utile.")]
    [InlineData("reponse", "/reponse", "Je force : donne-moi directement la réponse à ma dernière question, complète, puis la méthode en deux lignes.")]
    public void Quick_actions_dispatch_source_display_text_and_prompt(string command, string expectedDisplayText, string expectedPrompt)
    {
        var action = Assert.IsType<LinuxPhibyPanel.QuickAction>(LinuxPhibyPanel.FindQuickAction(command));
        Assert.Contains(LinuxPhibyPanel.QuickActions, item => item.Label == action.Label);
        Assert.Equal(expectedDisplayText, action.DisplayText);
        Assert.Equal(expectedPrompt, action.Prompt);
    }

    [Fact]
    public void Unknown_quick_action_is_not_sent()
    {
        Assert.Null(LinuxPhibyPanel.FindQuickAction("unknown"));
    }
}
