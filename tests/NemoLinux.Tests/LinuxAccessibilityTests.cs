using Avalonia.Automation;
using Avalonia.Controls;
using NemoLinux;

namespace NemoLinux.Tests;

public sealed class LinuxAccessibilityTests
{
    [Fact]
    public void Named_controls_expose_a_stable_accessible_name()
    {
        var control = LinuxAccessibility.Name(new TextBox { PlaceholderText = "Placeholder changes" }, "Adresse HTTPS du serveur Nemo");

        Assert.Equal("Adresse HTTPS du serveur Nemo", AutomationProperties.GetName(control));
    }
}
