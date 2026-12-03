using System.Diagnostics;
using NemoPc.Core.Api;
using NemoPc.Core.Models;
using NemoPc.Core.Scheduling;

namespace NemoLinux;

internal sealed class LinuxScheduledStartLease : IDisposable
{
    private readonly FileStream _stream;

    private LinuxScheduledStartLease(FileStream stream) => _stream = stream;

    public static LinuxScheduledStartLease? TryAcquire(string? stateHome = null)
    {
        var root = stateHome ?? Environment.GetEnvironmentVariable("XDG_STATE_HOME");
        if (string.IsNullOrWhiteSpace(root)) root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "state");
        var directory = Path.Combine(root, "nemo-linux");
        Directory.CreateDirectory(directory);
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var path = Path.Combine(directory, "scheduled-start.lock");
        try
        {
            var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            if (OperatingSystem.IsLinux()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            return new LinuxScheduledStartLease(stream);
        }
        catch (IOException) { return null; }
    }

    public void Dispose() => _stream.Dispose();
}

internal static class LinuxScheduledSessionRunner
{
    public static async Task RunOnceAsync(CancellationToken ct = default)
    {
        using var lease = LinuxScheduledStartLease.TryAcquire();
        if (lease is null) return;

        var state = new LinuxScheduleStateStore();
        if (!state.AutoStartPlannedSessions && !state.BackgroundReminders) return;
        try
        {
            var config = new LinuxSettingsStore().Load();
            if (config is null) return;
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            var api = new NemoApiClient(http, config);
            var plan = await api.GetPlanAsync(7, ct).ConfigureAwait(false);
            var now = DateTimeOffset.Now;
            if (state.BackgroundReminders)
            {
                try
                {
                    var review = await api.GetReviewTodayAsync(ct).ConfigureAwait(false);
                    var activeExercise = new LinuxSessionStore().Load(now) is not null;
                    if (ReviewNotificationPolicy.ShouldNotify(review, plan, now, state.LastReviewNotifiedDay, activeExercise))
                    {
                        state.MarkReviewNotified(now.ToLocalTime().ToString("yyyy-MM-dd"), now);
                        new LinuxNotificationService().Notify(
                            $"{review.Due} notion{(review.Due == 1 ? "" : "s")} à revoir aujourd'hui",
                            "Ouvre Nemo pour lancer la révision du jour.");
                    }
                }
                catch (NemoApiException) { /* Older servers may not expose the review-notification endpoint. Keep schedule handling alive. */ }
            }
            var action = SessionScheduler.Decide(plan, now, now, state.Handled, state.Warned, new SchedulerOptions { LockEnabled = false });
            if (LinuxScheduledSessionPolicy.ShouldNotifyUpcoming(action.Kind, action.Session))
            {
                var upcoming = action.Session!;
                state.MarkWarned(upcoming.Id, now);
                new LinuxNotificationService().Notify("Créneau Nemo proche", LinuxScheduledSessionPolicy.UpcomingReminder(upcoming));
                return;
            }
            if (!state.AutoStartPlannedSessions || action.Kind != ActionKind.OfferStart || action.Session is not { } session ||
                !LinuxScheduledSessionPolicy.ShouldStartAutomatically(session, now, true, state.AutomaticAttempted)) return;

            // A failed automatic request is attempted once for this time slot, like the in-app scheduler.
            state.MarkAutomaticAttempted(session.Id, now);
            if (!LinuxScheduledSessionPolicy.TryGetStartMinutes(session, now, out var minutes)) return;
            var started = await api.StartSessionAsync(minutes, ct: ct).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(started.ExerciseUrl) || SessionStatusPolicy.ExerciseIdOf(started.ExerciseUrl) is not { } exerciseId)
            {
                new LinuxNotificationService().Notify("Créneau Nemo", "Nemo n'a pas reçu de lien de séance valide.");
                return;
            }

            var clampedMinutes = Math.Clamp(started.Minutes, 1, minutes);
            new LinuxSessionStore().Save(new LinuxActiveSession(exerciseId, started.ExerciseUrl, now, clampedMinutes, started.Kind));
            state.MarkHandled(session.Id, now);
            OpenExercise(started.ExerciseUrl);
            new LinuxNotificationService().Notify("Créneau Nemo démarré", "Ta séance planifiée s'ouvre dans le navigateur.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LinuxDiagnosticLog.RecordFault("task", ex);
            try
            {
                if (state.TryMarkBackgroundErrorNotified(DateTimeOffset.Now))
                    new LinuxNotificationService().Notify("Nemo", "La vérification en arrière-plan a échoué. Ouvre Nemo pour consulter ton planning.");
            }
            catch { /* Notification state is best effort; never replace the original background error. */ }
        }
    }

    private static void OpenExercise(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return;
        try
        {
            var start = new ProcessStartInfo("xdg-open") { UseShellExecute = false, CreateNoWindow = true };
            start.ArgumentList.Add(uri.AbsoluteUri);
            using var process = Process.Start(start);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            LinuxDiagnosticLog.RecordFault("task", ex);
        }
    }
}
