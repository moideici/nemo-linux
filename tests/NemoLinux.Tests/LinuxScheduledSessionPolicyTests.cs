using NemoLinux;
using NemoPc.Core.Models;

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

    private static PlanSession CreateSession(DateTimeOffset start, DateTimeOffset end, int minutes) => new()
    {
        Id = "slot-1",
        StartsAt = start,
        EndsAt = end,
        Minutes = minutes
    };
}
