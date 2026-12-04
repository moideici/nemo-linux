using Avalonia.Automation;
using Avalonia.Controls;

namespace NemoLinux;

internal static class LinuxAccessibility
{
    public static T Name<T>(T control, string name) where T : Control
    {
        AutomationProperties.SetName(control, name);
        return control;
    }
}
