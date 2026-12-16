namespace ChaosLab.ChaosAgent;

/// <summary>
/// Injects one fault at a time and removes it on request or when its duration ends,
/// so a fault never stays active if the experiment runner dies (the same safety as a Chaos Studio fault duration).
/// </summary>
public sealed class FaultCoordinator : IDisposable
{
    private const string NoFault = "none";
    private readonly object _gate = new();
    private readonly NetworkFaultState _network;
    private readonly CpuPressure _cpu;
    private readonly ServiceSupervisor _service;
    private readonly ILogger<FaultCoordinator> _logger;
    private CancellationTokenSource? _expiry;

    /// <summary>
    /// Creates the coordinator.
    /// </summary>
    /// <param name="network">Network fault state of the proxy.</param>
    /// <param name="cpu">CPU pressure generator.</param>
    /// <param name="service">Supervisor of the service under test.</param>
    /// <param name="logger">Logger.</param>
    public FaultCoordinator(NetworkFaultState network, CpuPressure cpu, ServiceSupervisor service, ILogger<FaultCoordinator> logger)
    {
        _network = network;
        _cpu = cpu;
        _service = service;
        _logger = logger;
    }

    /// <summary>Description of the active fault, or "none".</summary>
    public string ActiveFault { get; private set; } = NoFault;

    /// <summary>When the active fault was injected.</summary>
    public DateTimeOffset? Since { get; private set; }

    /// <summary>
    /// Adds latency to every request that goes through the proxy.
    /// </summary>
    /// <param name="milliseconds">Latency in milliseconds.</param>
    /// <param name="seconds">Maximum duration of the fault.</param>
    public void InjectLatency(int milliseconds, int seconds)
    {
        Inject($"latency {milliseconds} ms", seconds, () => _network.SetLatency(milliseconds));
    }

    /// <summary>
    /// Holds all traffic through the proxy.
    /// </summary>
    /// <param name="seconds">Maximum duration of the fault.</param>
    public void InjectBlackhole(int seconds)
    {
        Inject("blackhole", seconds, _network.SetBlackhole);
    }

    /// <summary>
    /// Resets all connections through the proxy.
    /// </summary>
    /// <param name="seconds">Maximum duration of the fault.</param>
    public void InjectReject(int seconds)
    {
        Inject("reject connections", seconds, _network.SetReject);
    }

    /// <summary>
    /// Burns CPU on every logical processor.
    /// </summary>
    /// <param name="level">Busy percent per core.</param>
    /// <param name="seconds">Maximum duration of the fault.</param>
    public void InjectCpuPressure(int level, int seconds)
    {
        Inject($"cpu pressure {level}%", seconds, () => _cpu.Start(level, Environment.ProcessorCount));
    }

    /// <summary>
    /// Kills the supervised service; it is started again when the fault is removed.
    /// </summary>
    /// <param name="seconds">Maximum duration of the fault.</param>
    public void InjectServiceStop(int seconds)
    {
        Inject("service stopped", seconds, _service.StopService);
    }

    /// <summary>
    /// Removes the active fault.
    /// </summary>
    public void Reset()
    {
        lock (_gate)
        {
            ResetCore();
        }
    }

    /// <summary>
    /// Describes the current state for the control API.
    /// </summary>
    /// <returns>The active fault and the process id of the service.</returns>
    public FaultSnapshot Snapshot()
    {
        lock (_gate)
        {
            return new FaultSnapshot(ActiveFault, Since, _service.ProcessId);
        }
    }

    /// <summary>
    /// Cancels the expiry timer.
    /// </summary>
    public void Dispose()
    {
        _expiry?.Dispose();
    }

    private void Inject(string description, int seconds, Action apply)
    {
        lock (_gate)
        {
            ResetCore();
            apply();
            ActiveFault = description;
            Since = DateTimeOffset.UtcNow;
            _expiry = new CancellationTokenSource();
            _ = ExpireAsync(seconds, _expiry.Token);
            _logger.LogWarning("FAULT INJECTED: {Fault} (removed automatically after {Seconds} s)", description, seconds);
        }
    }

    private async Task ExpireAsync(int seconds, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(seconds), cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        lock (_gate)
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning("Fault duration ended");
                ResetCore();
            }
        }
    }

    private void ResetCore()
    {
        _expiry?.Cancel();
        _expiry?.Dispose();
        _expiry = null;
        _network.Reset();
        _cpu.Stop();
        _service.StartService();
        if (ActiveFault != NoFault)
        {
            _logger.LogWarning("FAULT REMOVED: {Fault}", ActiveFault);
        }

        ActiveFault = NoFault;
        Since = null;
    }
}

/// <summary>State of the agent returned by the control API.</summary>
/// <param name="Fault">Active fault, or "none".</param>
/// <param name="Since">When the fault was injected.</param>
/// <param name="ServiceProcessId">Process id of the supervised service, or null when it is down.</param>
public sealed record FaultSnapshot(string Fault, DateTimeOffset? Since, int? ServiceProcessId);
