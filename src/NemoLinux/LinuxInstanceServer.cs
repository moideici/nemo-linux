using System.Net.Sockets;
using Avalonia.Threading;

namespace NemoLinux;

/// <summary>
/// Écoute le socket d'instance unique : une relance avec <c>--phiby</c> ou <c>--jacob</c> réveille Nemo et ouvre la
/// section demandée, au lieu d'empiler une seconde fenêtre. Les erreurs restent locales et n'empêchent pas l'app de tourner.
/// </summary>
internal sealed class LinuxInstanceServer : IDisposable
{
    private readonly string _socketPath;
    private readonly Action<string> _onSection;
    private readonly CancellationTokenSource _stop = new();
    private Socket? _listener;
    private Task? _acceptLoop;
    private bool _disposed;

    public LinuxInstanceServer(MainWindow window)
        : this(LinuxInstanceIpc.SocketPath(), section => Dispatcher.UIThread.Post(() => window.OpenSection(section)))
    {
    }

    public LinuxInstanceServer(string socketPath, Action<string> onSection)
    {
        _socketPath = socketPath;
        _onSection = onSection;
    }

    public string SocketPath => _socketPath;

    public bool Start()
    {
        if (!OperatingSystem.IsLinux()) return false;
        try
        {
            var directory = Path.GetDirectoryName(_socketPath)!;
            Directory.CreateDirectory(directory);
            File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            if (File.Exists(_socketPath)) File.Delete(_socketPath);

            var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            listener.Bind(new UnixDomainSocketEndPoint(_socketPath));
            File.SetUnixFileMode(_socketPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            listener.Listen(4);
            _listener = listener;
            _acceptLoop = AcceptLoopAsync(_stop.Token);
            return true;
        }
        catch (Exception ex) when (ex is SocketException or IOException or UnauthorizedAccessException)
        {
            LinuxDiagnosticLog.RecordFault("desktop", ex);
            return false;
        }
    }

    private async Task AcceptLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested && _listener is { } listener)
        {
            Socket client;
            try
            {
                client = await listener.AcceptAsync(token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (SocketException)
            {
                continue;
            }

            _ = ReadAsync(client, token);
        }
    }

    private async Task ReadAsync(Socket client, CancellationToken token)
    {
        try
        {
            using (client)
            using (var stream = new NetworkStream(client, ownsSocket: false))
            using (var reader = new StreamReader(stream))
            {
                var line = await reader.ReadLineAsync(token);
                if (LinuxInstanceIpc.ParseSection(line) is { } section) _onSection(section);
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
        {
            // Un client qui se coupe ne doit pas arrêter l'écoute.
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _stop.Cancel(); }
        catch (ObjectDisposedException) { /* déjà arrêté */ }
        _listener?.Dispose();
        _listener = null;
        try { _acceptLoop?.Wait(TimeSpan.FromSeconds(1)); }
        catch (AggregateException) { /* arrêt pendant une acceptation */ }
        try
        {
            if (File.Exists(_socketPath)) File.Delete(_socketPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* socket déjà retiré */ }
        _stop.Dispose();
    }
}
