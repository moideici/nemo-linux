using NemoLinux;
using NemoPc.Core.Ai;

namespace NemoLinux.Tests;

public sealed class LinuxPhibyTestPanelTests
{
    [Theory]
    [InlineData(5, 5)]
    [InlineData(10, 10)]
    [InlineData(30, 30)]
    [InlineData(1, 5)]
    [InlineData(90, 30)]
    [InlineData(null, 10)]
    [InlineData("10", 10)]
    public void Test_duration_is_bounded_to_a_short_session(object? value, int expected)
    {
        Assert.Equal(expected, LinuxPhibyTestPanel.NormalizeMinutes(value));
    }

    [Theory]
    [InlineData(5, 5)]
    [InlineData(15, 15)]
    [InlineData(2, 5)]
    [InlineData(99, TestSpec.MaxQuestions)]
    [InlineData(null, 8)]
    public void Question_count_stays_within_the_shared_test_limits(object? value, int expected)
    {
        Assert.Equal(expected, LinuxPhibyTestPanel.NormalizeQuestionCount(value));
    }

    [Theory]
    [InlineData("facile", "facile")]
    [InlineData("difficile", "difficile")]
    [InlineData("contrôle", "contrôle")]
    [InlineData("inconnu", "contrôle")]
    [InlineData(null, "contrôle")]
    public void Level_falls_back_to_the_school_test_level(string? value, string expected)
    {
        Assert.Equal(expected, LinuxPhibyTestPanel.NormalizeLevel(value));
    }

    [Theory]
    [InlineData("QCM", TestForm.Qcm)]
    [InlineData("Réponses libres", TestForm.Free)]
    [InlineData("Mélange", TestForm.Mixed)]
    [InlineData("inconnu", TestForm.Mixed)]
    [InlineData(null, TestForm.Mixed)]
    public void Form_selector_maps_to_the_shared_test_form(object? value, TestForm expected)
    {
        Assert.Equal(expected, LinuxPhibyTestPanel.NormalizeForm(value));
    }

    [Fact]
    public void Test_history_lives_under_the_private_user_data_directory()
    {
        var path = LinuxPhibyTestPanel.HistoryPath("/home/eleve/.local/share");

        Assert.Equal(Path.Combine("/home/eleve/.local/share", "nemo-linux", "tests.json"), path);
    }

    [Fact]
    public void Test_history_uses_xdg_data_home_when_no_override_is_given()
    {
        var previous = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        try
        {
            Environment.SetEnvironmentVariable("XDG_DATA_HOME", "/tmp/nemo-data");
            Assert.Equal(Path.Combine("/tmp/nemo-data", "nemo-linux", "tests.json"), LinuxPhibyTestPanel.HistoryPath());
        }
        finally
        {
            Environment.SetEnvironmentVariable("XDG_DATA_HOME", previous);
        }
    }
}
