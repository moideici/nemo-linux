namespace NemoLinux;

internal static class LinuxStudySessionOptions
{
    public static IReadOnlyList<int> Durations { get; } = [15, 25, 40, 60, 90];

    public static int Normalize(int? minutes) => minutes is { } value && Durations.Contains(value) ? value : 25;
}
