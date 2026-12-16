namespace ChaosLab.ChaosAgent;

/// <summary>
/// Thread-safe state of the network fault. The proxy asks it, for every chunk of data it forwards,
/// whether to pass the chunk on, delay it or hold it.
/// </summary>
public sealed class NetworkFaultState
{
    private readonly object _gate = new();
    private TaskCompletionSource _changed = NewSignal();

    /// <summary>Raised when existing connections must be dropped (reject fault).</summary>
    public event Action? ConnectionsReset;

    /// <summary>Current fault.</summary>
    public NetworkFault Fault { get; private set; }

    /// <summary>Latency added to each request while the latency fault is active.</summary>
    public int LatencyMilliseconds { get; private set; }

    /// <summary>
    /// Adds a fixed latency to every request.
    /// </summary>
    /// <param name="milliseconds">Latency in milliseconds.</param>
    public void SetLatency(int milliseconds)
    {
        Change(NetworkFault.Latency, milliseconds);
    }

    /// <summary>
    /// Holds all traffic until the fault is removed.
    /// </summary>
    public void SetBlackhole()
    {
        Change(NetworkFault.Blackhole, 0);
    }

    /// <summary>
    /// Resets existing connections and refuses new ones.
    /// </summary>
    public void SetReject()
    {
        Change(NetworkFault.Reject, 0);
        ConnectionsReset?.Invoke();
    }

    /// <summary>
    /// Removes the network fault.
    /// </summary>
    public void Reset()
    {
        Change(NetworkFault.None, 0);
    }

    /// <summary>
    /// Applies the current fault to one chunk of forwarded data: waits for the latency,
    /// or waits while a blackhole is active.
    /// </summary>
    /// <param name="isRequest">True for data sent from the client to the service.</param>
    /// <param name="cancellationToken">Cancelled when the connection closes.</param>
    /// <returns>A task that completes when the chunk may be forwarded.</returns>
    public async Task ApplyAsync(bool isRequest, CancellationToken cancellationToken)
    {
        while (true)
        {
            NetworkFault fault;
            int latency;
            Task changed;
            lock (_gate)
            {
                fault = Fault;
                latency = LatencyMilliseconds;
                changed = _changed.Task;
            }

            if (fault == NetworkFault.Blackhole)
            {
                await changed.WaitAsync(cancellationToken);
                continue;
            }

            if (fault == NetworkFault.Latency && isRequest)
            {
                await Task.Delay(latency, cancellationToken);
            }

            return;
        }
    }

    private static TaskCompletionSource NewSignal()
    {
        return new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private void Change(NetworkFault fault, int latencyMilliseconds)
    {
        TaskCompletionSource previous;
        lock (_gate)
        {
            Fault = fault;
            LatencyMilliseconds = latencyMilliseconds;
            previous = _changed;
            _changed = NewSignal();
        }

        previous.TrySetResult();
    }
}
