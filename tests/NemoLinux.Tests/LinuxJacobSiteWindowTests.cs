using NemoLinux;
using NemoPc.Core.Assistants;

namespace NemoLinux.Tests;

public sealed class LinuxJacobSiteWindowTests
{
    [Theory]
    [InlineData("https://claude.ai/new", true)]
    [InlineData("https://app.claude.ai/chat/123", true)]
    [InlineData("https://accounts.claude.com/login", true)]
    [InlineData("https://accounts.google.com/signin", true)]
    [InlineData("https://claude.ai.attacker.example/new", false)]
    [InlineData("http://claude.ai/new", false)]
    [InlineData("https://example.com/", false)]
    public void Claude_navigation_is_limited_to_https_provider_and_login_hosts(string address, bool expected) =>
        Assert.Equal(expected, LinuxJacobSiteWindow.IsAllowed(AssistantSite.Claude, address));

    [Theory]
    [InlineData("https://chatgpt.com/", true)]
    [InlineData("https://chatgpt.com/c/123", true)]
    [InlineData("https://auth.openai.com/log-in", true)]
    [InlineData("https://login.microsoftonline.com/", true)]
    [InlineData("https://chatgpt.com.attacker.example/", false)]
    [InlineData("https://claude.ai/", false)]
    [InlineData("http://chatgpt.com/", false)]
    public void Chatgpt_navigation_is_limited_to_https_provider_and_login_hosts(string address, bool expected) =>
        Assert.Equal(expected, LinuxJacobSiteWindow.IsAllowed(AssistantSite.ChatGpt, address));
}
