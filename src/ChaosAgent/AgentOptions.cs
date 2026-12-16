namespace ChaosLab.ChaosAgent;

/// <summary>
/// Settings of the local chaos agent, bound from the "Agent" configuration section
/// (environment variables such as Agent__ListenPort).
/// </summary>
public sealed class AgentOptions
{
    /// <summary>Address of the control API that injects and removes faults.</summary>
    public string ControlUrl { get; set; } = "http://127.0.0.1:5199";

    /// <summary>Port the network proxy listens on; the gateway calls the stops API through it.</summary>
    public int ListenPort { get; set; } = 5101;

    /// <summary>Host of the service behind the proxy.</summary>
    public string TargetHost { get; set; } = "127.0.0.1";

    /// <summary>Port of the service behind the proxy.</summary>
    public int TargetPort { get; set; } = 5100;

    /// <summary>Program that starts the supervised service, for example the dotnet host. Empty disables supervision.</summary>
    public string ServiceFileName { get; set; } = string.Empty;

    /// <summary>Arguments of the supervised service.</summary>
    public string ServiceArguments { get; set; } = string.Empty;
}
