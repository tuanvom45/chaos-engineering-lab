namespace ChaosLab.ChaosAgent;

/// <summary>Network fault applied by the proxy.</summary>
public enum NetworkFault
{
    /// <summary>Traffic flows normally.</summary>
    None = 0,

    /// <summary>Every request is delayed by a fixed latency.</summary>
    Latency = 1,

    /// <summary>Traffic is held without an answer, like packets dropped by a firewall.</summary>
    Blackhole = 2,

    /// <summary>Connections are reset at once, like a closed port.</summary>
    Reject = 3,
}
