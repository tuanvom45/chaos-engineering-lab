namespace ChaosLab.StopsGateway;

/// <summary>
/// Last known state of the circuit breaker in front of the stops API, shown by the readiness endpoint.
/// </summary>
public sealed class CircuitStatus
{
    private string _state = "Closed";

    /// <summary>Closed, Open or HalfOpen.</summary>
    public string State => Volatile.Read(ref _state);

    /// <summary>
    /// Records a state change.
    /// </summary>
    /// <param name="state">The new state.</param>
    public void Set(string state)
    {
        Volatile.Write(ref _state, state);
    }
}
