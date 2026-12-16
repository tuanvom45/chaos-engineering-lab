namespace ChaosLab.StopsGateway;

/// <summary>
/// Switches for the fault injection built into the gateway's HTTP pipeline (Polly chaos strategy).
/// A fault switches itself off when its duration ends.
/// </summary>
public sealed class ChaosSettings : IDisposable
{
    private readonly object _gate = new();
    private CancellationTokenSource? _expiry;

    /// <summary>True while faults are injected.</summary>
    public bool FaultEnabled { get; private set; }

    /// <summary>Share of calls that get an injected 503 response, 0 to 1.</summary>
    public double FaultRate { get; private set; }

    /// <summary>When the fault was switched on.</summary>
    public DateTimeOffset? Since { get; private set; }

    /// <summary>
    /// Injects a 503 response into the given share of calls to the stops API.
    /// </summary>
    /// <param name="rate">Share of calls, clamped to 0..1.</param>
    /// <param name="seconds">Duration after which the fault switches itself off.</param>
    public void EnableFault(double rate, int seconds)
    {
        lock (_gate)
        {
            CancelExpiry();
            FaultRate = Math.Clamp(rate, 0, 1);
            FaultEnabled = FaultRate > 0;
            Since = DateTimeOffset.UtcNow;
            _expiry = new CancellationTokenSource();
            _ = ExpireAsync(seconds, _expiry.Token);
        }
    }

    /// <summary>
    /// Stops injecting faults.
    /// </summary>
    public void Disable()
    {
        lock (_gate)
        {
            CancelExpiry();
            DisableCore();
        }
    }

    /// <summary>
    /// Releases the expiry timer.
    /// </summary>
    public void Dispose()
    {
        _expiry?.Dispose();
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
                DisableCore();
            }
        }
    }

    private void CancelExpiry()
    {
        _expiry?.Cancel();
        _expiry?.Dispose();
        _expiry = null;
    }

    private void DisableCore()
    {
        FaultEnabled = false;
        FaultRate = 0;
        Since = null;
    }
}
