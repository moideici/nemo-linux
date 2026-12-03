using NemoLinux;

namespace NemoLinux.Tests;

public sealed class LinuxStudySessionOptionsTests
{
    [Fact]
    public void Session_duration_picker_offers_the_standard_choices_and_defaults_safely()
    {
        Assert.Equal(new[] { 15, 25, 40, 60, 90 }, LinuxStudySessionOptions.Durations);
        Assert.Equal(25, LinuxStudySessionOptions.Normalize(null));
        Assert.Equal(40, LinuxStudySessionOptions.Normalize(40));
        Assert.Equal(25, LinuxStudySessionOptions.Normalize(999));
    }
}
