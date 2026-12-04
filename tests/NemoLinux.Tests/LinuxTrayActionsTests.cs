using NemoLinux;

namespace NemoLinux.Tests;

public sealed class LinuxTrayActionsTests
{
    [Fact]
    public void Tray_icon_is_embedded_as_an_application_asset()
    {
        using var icon = typeof(App).Assembly.GetManifestResourceStream("NemoLinux.Assets.nemo-linux.ico");

        Assert.NotNull(icon);
        Assert.True(icon.Length > 0);
    }

    [Fact]
    public void Activate_restores_the_window()
    {
        var called = "";
        var actions = new LinuxTrayActions(
            () => called = "activate",
            () => called = "phiby",
            () => called = "jacob",
            () => called = "quit");

        actions.Activate();

        Assert.Equal("activate", called);
    }

    [Theory]
    [InlineData(true, "phiby")]
    [InlineData(false, "jacob")]
    public void Assistant_entries_open_the_matching_panel(bool openPhiby, string expected)
    {
        var called = "";
        var actions = new LinuxTrayActions(
            () => called = "home",
            () => called = "phiby",
            () => called = "jacob",
            () => called = "quit");

        if (openPhiby) actions.OpenPhiby();
        else actions.OpenJacob();

        Assert.Equal(expected, called);
    }

    [Fact]
    public void Quit_exits_the_application()
    {
        var called = false;
        var actions = new LinuxTrayActions(
            () => { },
            () => { },
            () => { },
            () => called = true);

        actions.Quit();

        Assert.True(called);
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    public void Window_close_hides_to_tray_only_when_the_tray_is_available_and_quit_was_not_requested(
        bool shutdownRequested, bool trayAvailable, bool shouldHide)
    {
        Assert.Equal(shouldHide, LinuxTrayActions.ShouldHideOnWindowClose(shutdownRequested, trayAvailable));
    }
}
