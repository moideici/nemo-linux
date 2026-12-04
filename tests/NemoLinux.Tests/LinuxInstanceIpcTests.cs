using NemoLinux;

namespace NemoLinux.Tests;

public sealed class LinuxInstanceIpcTests
{
    [Theory]
    [InlineData("--phiby", "phiby")]
    [InlineData("--jacob", "jacob")]
    [InlineData("--settings", "settings")]
    [InlineData("--ecole", "ecole")]
    [InlineData("--home", "home")]
    [InlineData("phiby", "phiby")]
    [InlineData("--inconnu", "home")]
    [InlineData("", "home")]
    public void Section_is_read_from_the_command_line(string argument, string expected)
    {
        Assert.Equal(expected, LinuxInstanceIpc.SectionFromArgs([argument]));
    }

    [Fact]
    public void The_first_recognised_argument_wins()
    {
        Assert.Equal("jacob", LinuxInstanceIpc.SectionFromArgs(["--unknown", "--jacob", "--phiby"]));
    }

    [Theory]
    [InlineData("home", 0)]
    [InlineData("ecole", 1)]
    [InlineData("phiby", 2)]
    [InlineData("jacob", 3)]
    [InlineData("settings", 4)]
    [InlineData("inconnu", 0)]
    [InlineData(null, 0)]
    public void Section_maps_to_the_matching_tab(string? section, int expected)
    {
        Assert.Equal(expected, LinuxInstanceIpc.TabIndex(section));
    }

    [Theory]
    [InlineData("phiby")]
    [InlineData("jacob")]
    [InlineData("settings")]
    [InlineData("home")]
    public void Section_message_round_trips(string section)
    {
        Assert.Equal(section, LinuxInstanceIpc.ParseSection(LinuxInstanceIpc.FormatSection(section)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("section")]
    [InlineData("section inconnu")]
    [InlineData("autre phiby")]
    public void Unknown_messages_are_ignored(string line)
    {
        Assert.Null(LinuxInstanceIpc.ParseSection(line));
    }

    [Fact]
    public void Unknown_section_falls_back_to_home()
    {
        Assert.Equal("home", LinuxInstanceIpc.NormalizeSection("inconnu"));
        Assert.Equal("jacob", LinuxInstanceIpc.NormalizeSection("jacob"));
    }

    [Fact]
    public void Socket_lives_under_the_user_runtime_directory()
    {
        Assert.Equal(
            Path.Combine("/run/user/1000", "nemo-linux", "instance.sock"),
            LinuxInstanceIpc.SocketPath("/run/user/1000"));
    }

    [Fact]
    public void Sending_without_an_instance_reports_failure()
    {
        var path = Path.Combine(Path.GetTempPath(), "nemo-ipc-missing-" + Guid.NewGuid().ToString("N") + ".sock");

        Assert.False(LinuxInstanceIpc.TrySend(path, "phiby"));
    }

    [Fact]
    public async Task Socket_round_trip_delivers_the_section()
    {
        if (!OperatingSystem.IsLinux()) return;
        var root = Path.Combine(Path.GetTempPath(), "nemo-ipc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var socket = LinuxInstanceIpc.SocketPath(root);
        var received = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var server = new LinuxInstanceServer(socket, section => received.TrySetResult(section));
        try
        {
            Assert.True(server.Start());

            Assert.True(LinuxInstanceIpc.TrySend(socket, "phiby"));

            Assert.Equal("phiby", await received.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        }
        finally
        {
            server.Dispose();
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void A_stale_socket_file_is_replaced_at_startup()
    {
        if (!OperatingSystem.IsLinux()) return;
        var root = Path.Combine(Path.GetTempPath(), "nemo-ipc-stale-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var socket = LinuxInstanceIpc.SocketPath(root);
        Directory.CreateDirectory(Path.GetDirectoryName(socket)!);
        File.WriteAllText(socket, "périmé");
        using var server = new LinuxInstanceServer(socket, _ => { });
        try
        {
            Assert.True(server.Start());
        }
        finally
        {
            server.Dispose();
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }
}
