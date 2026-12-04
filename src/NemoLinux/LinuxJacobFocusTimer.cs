namespace NemoLinux;

internal sealed class LinuxJacobFocusTimer
{
    internal sealed record FocusReport(string HomeworkId, int Seconds);

    private string? _homeworkId;
    private int _remainingSeconds;
    private int _totalSeconds;
    private int _unreportedSeconds;

    public bool IsRunning { get; private set; }

    public bool IsRunningFor(string? homeworkId) =>
        IsRunning && !string.IsNullOrWhiteSpace(homeworkId) && homeworkId == _homeworkId;

    public int RemainingFor(string? homeworkId, int focusMinutes) =>
        !string.IsNullOrWhiteSpace(homeworkId) && homeworkId == _homeworkId
            ? _remainingSeconds
            : Math.Clamp(focusMinutes, 5, 90) * 60;

    public bool CanResetFor(string? homeworkId) =>
        !string.IsNullOrWhiteSpace(homeworkId)
        && homeworkId == _homeworkId
        && (IsRunning || _remainingSeconds < _totalSeconds);

    public FocusReport? Toggle(string homeworkId, int focusMinutes)
    {
        if (string.IsNullOrWhiteSpace(homeworkId)) return null;

        if (homeworkId != _homeworkId)
        {
            var report = TakeReport();
            _homeworkId = homeworkId;
            _totalSeconds = Math.Clamp(focusMinutes, 5, 90) * 60;
            _remainingSeconds = _totalSeconds;
            _unreportedSeconds = 0;
            IsRunning = true;
            return report;
        }

        if (IsRunning)
        {
            IsRunning = false;
            return TakeReport();
        }

        if (_remainingSeconds == 0) _remainingSeconds = _totalSeconds;
        IsRunning = true;
        return null;
    }

    public FocusReport? Tick()
    {
        if (!IsRunning || _homeworkId is null) return null;

        _remainingSeconds = Math.Max(0, _remainingSeconds - 1);
        _unreportedSeconds++;
        if (_remainingSeconds == 0) IsRunning = false;
        return _unreportedSeconds >= 60 || _remainingSeconds == 0 ? TakeReport() : null;
    }

    public FocusReport? Reset()
    {
        var report = TakeReport();
        _homeworkId = null;
        _remainingSeconds = 0;
        _totalSeconds = 0;
        IsRunning = false;
        return report;
    }

    public FocusReport? Flush() => TakeReport();

    public static string Format(int seconds) =>
        $"{Math.Max(0, seconds) / 60:D2}:{Math.Max(0, seconds) % 60:D2}";

    private FocusReport? TakeReport()
    {
        if (_homeworkId is null || _unreportedSeconds == 0) return null;

        var report = new FocusReport(_homeworkId, Math.Min(_unreportedSeconds, 7200));
        _unreportedSeconds = 0;
        return report;
    }
}
