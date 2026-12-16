namespace ChaosLab.StopsGateway;

/// <summary>
/// Settings of the gateway, bound from the "Gateway" configuration section
/// (environment variables such as Gateway__Resilience=off).
/// </summary>
public sealed class GatewayOptions
{
    /// <summary>Base address of the stops API (through the chaos agent proxy). Must end with a slash.</summary>
    public string UpstreamBaseAddress { get; set; } = "http://127.0.0.1:5101/";

    /// <summary>"on" for the resilience pipeline and fallback, "off" for a plain HTTP client.</summary>
    public string Resilience { get; set; } = "on";

    /// <summary>True unless <see cref="Resilience"/> is "off".</summary>
    public bool ResilienceEnabled => !string.Equals(Resilience, "off", StringComparison.OrdinalIgnoreCase);

    /// <summary>Timeout of one attempt to the stops API.</summary>
    public int AttemptTimeoutMilliseconds { get; set; } = 500;

    /// <summary>Retries after a failed attempt.</summary>
    public int MaxRetryAttempts { get; set; } = 2;

    /// <summary>Timeout of a whole call, retries included.</summary>
    public int TotalTimeoutMilliseconds { get; set; } = 2000;

    /// <summary>Timeout of the HTTP client itself; the only timeout when resilience is off.</summary>
    public int ClientTimeoutSeconds { get; set; } = 10;
}
