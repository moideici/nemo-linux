using NemoLinux;
using NemoPc.Core.Models;
using NemoPc.Core.Scheduling;

namespace NemoLinux.Tests;

public sealed class LinuxScheduledSessionPolicyTests
{
    [Fact]
    public void Start_duration_is_limited_to_the_planned_duration_and_time_remaining()
    {
        var now = DateTimeOffset.UtcNow;
        var session = CreateSession(now.AddMinutes(-10), now.AddMinutes(22.9), 40);

        Assert.True(LinuxScheduledSessionPolicy.TryGetStartMinutes(session, now, out var minutes));
        Assert.Equal(22, minutes);
    }

    [Fact]
    public void Start_is_not_offered_with_less_than_five_minutes_remaining()
    {
        var now = DateTimeOffset.UtcNow;
        var session = CreateSession(now.AddMinutes(-10), now.AddMinutes(4.9), 40);

        Assert.False(LinuxScheduledSessionPolicy.TryGetStartMinutes(session, now, out _));
    }

    [Fact]
    public void Start_is_not_offered_before_the_slot_begins()
    {
        var now = DateTimeOffset.UtcNow;
        var session = CreateSession(now.AddMinutes(1), now.AddMinutes(30), 25);

        Assert.False(LinuxScheduledSessionPolicy.TryGetStartMinutes(session, now, out _));
    }

    [Fact]
    public void Automatic_start_requires_opt_in_and_runs_only_once_per_slot()
    {
        var now = DateTimeOffset.UtcNow;
        var session = CreateSession(now.AddMinutes(-1), now.AddMinutes(20), 25);

        Assert.False(LinuxScheduledSessionPolicy.ShouldStartAutomatically(session, now, enabled: false, attempted: new HashSet<string>()));
        Assert.True(LinuxScheduledSessionPolicy.ShouldStartAutomatically(session, now, enabled: true, attempted: new HashSet<string>()));
        Assert.False(LinuxScheduledSessionPolicy.ShouldStartAutomatically(session, now, enabled: true, attempted: new HashSet<string> { session.Id }));
    }

    [Fact]
    public void Background_schedule_sends_one_pre_start_notice_when_scheduler_requests_warning()
    {
        var now = DateTimeOffset.UtcNow;
        var session = CreateSession(now.AddMinutes(4), now.AddMinutes(29), 25) with { Label = "Maths" };

        Assert.True(LinuxScheduledSessionPolicy.ShouldNotifyUpcoming(ActionKind.Warn, session));
        Assert.False(LinuxScheduledSessionPolicy.ShouldNotifyUpcoming(ActionKind.OfferStart, session));
        Assert.False(LinuxScheduledSessionPolicy.ShouldNotifyUpcoming(ActionKind.Warn, null));
        Assert.Contains("Maths", LinuxScheduledSessionPolicy.UpcomingReminder(session), StringComparison.Ordinal);
    }

    private static PlanSession CreateSession(DateTimeOffset start, DateTimeOffset end, int minutes) => new()
    {
        Id = "slot-1",
        StartsAt = start,
        EndsAt = end,
        Minutes = minutes
    };
}
