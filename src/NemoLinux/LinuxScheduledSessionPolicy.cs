using NemoPc.Core.Models;

namespace NemoLinux;

internal static class LinuxScheduledSessionPolicy
{
    public static bool ShouldStartAutomatically(PlanSession session, DateTimeOffset now, bool enabled, IReadOnlySet<string> attempted) =>
        enabled && !attempted.Contains(session.Id) && TryGetStartMinutes(session, now, out _);

    public static bool TryGetStartMinutes(PlanSession session, DateTimeOffset now, out int minutes)
    {
        var remaining = (int)Math.Floor(Math.Max(0, (session.EndsAt - now).TotalMinutes));
        minutes = Math.Min(session.Minutes, remaining);
        return session.StartsAt <= now && minutes >= 5;
    }
}
