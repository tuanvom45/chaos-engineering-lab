using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

namespace ChaosLab.ChaosAgent;

/// <summary>
/// TCP proxy between the gateway and the stops API. Every chunk it forwards goes through
/// <see cref="NetworkFaultState"/>, which adds latency, holds the traffic or drops the connection.
/// </summary>
public sealed class TcpForwarder : BackgroundService
{
    private const int BufferSize = 16 * 1024;
    private readonly AgentOptions _options;
    private readonly NetworkFaultState _faultState;
    private readonly ILogger<TcpForwarder> _logger;
    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> _connections = new();

    /// <summary>
    /// Creates the proxy.
    /// </summary>
    /// <param name="options">Agent settings: listen port and target.</param>
    /// <param name="faultState">Network fault to apply.</param>
    /// <param name="logger">Logger.</param>
    public TcpForwarder(AgentOptions options, NetworkFaultState faultState, ILogger<TcpForwarder> logger)
    {
        _options = options;
        _faultState = faultState;
        _logger = logger;
    }

    /// <summary>
    /// Accepts connections until the host stops.
    /// </summary>
    /// <param name="stoppingToken">Cancelled when the host stops.</param>
    /// <returns>A task that completes when the proxy stops.</returns>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var listener = new TcpListener(IPAddress.Loopback, _options.ListenPort);
        listener.Start();
        _faultState.ConnectionsReset += DropAllConnections;
        _logger.LogInformation(
            "Proxy listening on port {ListenPort}, forwarding to {TargetHost}:{TargetPort}",
            _options.ListenPort,
            _options.TargetHost,
            _options.TargetPort);
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var client = await listener.AcceptTcpClientAsync(stoppingToken);
                _ = HandleClientAsync(client, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host is stopping.
        }
        finally
        {
            _faultState.ConnectionsReset -= DropAllConnections;
            listener.Stop();
        }
    }

    private static void Abort(TcpClient client)
    {
        try
        {
            client.Client.LingerState = new LingerOption(true, 0);
        }
        catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
        {
            // Socket already closed.
        }

        client.Dispose();
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken stoppingToken)
    {
        if (_faultState.Fault == NetworkFault.Reject)
        {
            Abort(client);
            return;
        }

        using var upstream = new TcpClient();
        try
        {
            await upstream.ConnectAsync(_options.TargetHost, _options.TargetPort, stoppingToken);
        }
        catch (Exception exception) when (exception is SocketException or OperationCanceledException)
        {
            Abort(client);
            return;
        }

        var connectionId = Guid.NewGuid();
        using var connection = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        _connections[connectionId] = connection;
        try
        {
            var clientStream = client.GetStream();
            var upstreamStream = upstream.GetStream();
            var requests = PumpAsync(clientStream, upstreamStream, true, connection.Token);
            var responses = PumpAsync(upstreamStream, clientStream, false, connection.Token);
            await Task.WhenAny(requests, responses);
            await connection.CancelAsync();
            await Task.WhenAll(requests, responses);
        }
        finally
        {
            _connections.TryRemove(connectionId, out _);
            if (_faultState.Fault == NetworkFault.Reject)
            {
                Abort(client);
            }
            else
            {
                client.Dispose();
            }
        }
    }

    private async Task PumpAsync(NetworkStream source, NetworkStream destination, bool isRequest, CancellationToken cancellationToken)
    {
        var buffer = new byte[BufferSize];
        try
        {
            while (true)
            {
                var read = await source.ReadAsync(buffer, cancellationToken);
                if (read == 0)
                {
                    return;
                }

                await _faultState.ApplyAsync(isRequest, cancellationToken);
                await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }
        }
        catch (Exception exception) when (exception is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
        {
            // The connection closed or was dropped by a fault.
        }
    }

    private void DropAllConnections()
    {
        foreach (var connection in _connections.Values)
        {
            try
            {
                connection.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Connection already finished.
            }
        }
    }
}
