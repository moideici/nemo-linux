using NemoLinux;

namespace NemoLinux.Tests;

public sealed class LinuxJacobFocusTimerTests
{
    [Fact]
    public void Starting_another_homework_reports_the_previous_focus_and_starts_a_fresh_timer()
    {
        var timer = new LinuxJacobFocusTimer();
        timer.Toggle("homework-1", 5);
        for (var second = 0; second < 11; second++) timer.Tick();

        var report = timer.Toggle("homework-2", 10);

        Assert.Equal(new LinuxJacobFocusTimer.FocusReport("homework-1", 11), report);
        Assert.True(timer.IsRunningFor("homework-2"));
        Assert.Equal(600, timer.RemainingFor("homework-2", 25));
        Assert.Equal(1500, timer.RemainingFor("homework-1", 25));
    }

    [Fact]
    public void Pausing_and_resetting_report_unreported_focus_time()
    {
        var timer = new LinuxJacobFocusTimer();
        timer.Toggle("homework-1", 5);
        for (var second = 0; second < 23; second++) timer.Tick();

        var paused = timer.Toggle("homework-1", 5);

        Assert.Equal(new LinuxJacobFocusTimer.FocusReport("homework-1", 23), paused);
        Assert.False(timer.IsRunningFor("homework-1"));
        Assert.True(timer.CanResetFor("homework-1"));
        Assert.Null(timer.Toggle("homework-1", 5));
        for (var second = 0; second < 7; second++) timer.Tick();

        var reset = timer.Reset();

        Assert.Equal(new LinuxJacobFocusTimer.FocusReport("homework-1", 7), reset);
        Assert.False(timer.CanResetFor("homework-1"));
        Assert.Equal(1500, timer.RemainingFor("homework-1", 25));
    }

    [Fact]
    public void Running_timer_reports_each_minute_and_stops_at_zero()
    {
        var timer = new LinuxJacobFocusTimer();
        timer.Toggle("homework-1", 5);
        var reports = new List<LinuxJacobFocusTimer.FocusReport>();

        for (var second = 0; second < 300; second++)
        {
            if (timer.Tick() is { } report) reports.Add(report);
        }

        Assert.Equal(5, reports.Count);
        Assert.All(reports, report => Assert.Equal(60, report.Seconds));
        Assert.False(timer.IsRunningFor("homework-1"));
        Assert.Equal(0, timer.RemainingFor("homework-1", 25));
        Assert.True(timer.CanResetFor("homework-1"));
        Assert.Null(timer.Toggle("homework-1", 5));
        Assert.Equal(300, timer.RemainingFor("homework-1", 25));
    }

    [Fact]
    public void Flushing_reports_pending_focus_without_pausing_the_timer()
    {
        var timer = new LinuxJacobFocusTimer();
        timer.Toggle("homework-1", 5);
        for (var second = 0; second < 17; second++) timer.Tick();

        var report = timer.Flush();

        Assert.Equal(new LinuxJacobFocusTimer.FocusReport("homework-1", 17), report);
        Assert.True(timer.IsRunningFor("homework-1"));
        Assert.Null(timer.Tick());
    }
}
