using System.Diagnostics;

namespace ChaosLab.ChaosAgent;

/// <summary>
/// Starts the service under test as a child process and can stop it, like the Stop Service fault
/// of the Chaos Studio agent: the service is down while the fault is active and started again when it is removed.
/// </summary>
public sealed class ServiceSupervisor : IHostedService, IDisposable
{
    private readonly object _gate = new();
    private readonly AgentOptions _options;
    private readonly ILogger<ServiceSupervisor> _logger;
    private Process? _process;

    /// <summary>
    /// Creates the supervisor.
    /// </summary>
    /// <param name="options">Agent settings with the service command line.</param>
    /// <param name="logger">Logger.</param>
    public ServiceSupervisor(AgentOptions options, ILogger<ServiceSupervisor> logger)
    {
        _options = options;
        _logger = logger;
    }

    /// <summary>True when a service command line is configured.</summary>
    public bool IsEnabled => !string.IsNullOrWhiteSpace(_options.ServiceFileName);

    /// <summary>Process id of the running service, or null when it is not running.</summary>
    public int? ProcessId
    {
        get
        {
            lock (_gate)
            {
                return _process is { HasExited: false } ? _process.Id : null;
            }
        }
    }

    /// <summary>
    /// Starts the service when the agent starts.
    /// </summary>
    /// <param name="cancellationToken">Not used.</param>
    /// <returns>A completed task.</returns>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        StartService();
        return Task.CompletedTask;
    }

    /// <summary>
    /// Stops the service when the agent stops.
    /// </summary>
    /// <param name="cancellationToken">Not used.</param>
    /// <returns>A completed task.</returns>
    public Task StopAsync(CancellationToken cancellationToken)
    {
        StopService();
        return Task.CompletedTask;
    }

    /// <summary>
    /// Starts the service if it is configured and not already running.
    /// </summary>
    public void StartService()
    {
        if (!IsEnabled)
        {
            return;
        }

        lock (_gate)
        {
            if (_process is { HasExited: false })
            {
                return;
            }

            _process?.Dispose();
            var startInfo = new ProcessStartInfo(_options.ServiceFileName, _options.ServiceArguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            _process = Process.Start(startInfo);
            _logger.LogInformation("Service started, process id {ProcessId}", _process?.Id);
        }
    }

    /// <summary>
    /// Kills the service process if it is running.
    /// </summary>
    public void StopService()
    {
        lock (_gate)
        {
            if (_process is null || _process.HasExited)
            {
                return;
            }

            var processId = _process.Id;
            _process.Kill(entireProcessTree: true);
            _process.WaitForExit(5000);
            _logger.LogInformation("Service process {ProcessId} killed", processId);
        }
    }

    /// <summary>
    /// Releases the process handle.
    /// </summary>
    public void Dispose()
    {
        _process?.Dispose();
    }
}
