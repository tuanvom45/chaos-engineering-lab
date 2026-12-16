using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

namespace ChaosLab.StopsGateway;

/// <summary>
/// Last good answer of the stops API per tenant and stop, used as a fallback while the stops API fails.
/// The tenant is part of the key, so a fallback can never return another tenant's data.
/// </summary>
public sealed class LastKnownGoodCache
{
    private readonly ConcurrentDictionary<string, string> _entries = new();

    /// <summary>
    /// Stores the latest answer for a stop.
    /// </summary>
    /// <param name="tenantId">Tenant that read the stop.</param>
    /// <param name="stopId">Stop id.</param>
    /// <param name="json">Response body of the stops API.</param>
    public void Store(string tenantId, int stopId, string json)
    {
        _entries[Key(tenantId, stopId)] = json;
    }

    /// <summary>
    /// Looks up the last answer for a stop of the given tenant.
    /// </summary>
    /// <param name="tenantId">Tenant that asks.</param>
    /// <param name="stopId">Stop id.</param>
    /// <param name="json">The stored body, when found.</param>
    /// <returns>True when the tenant has a stored answer for the stop.</returns>
    public bool TryGet(string tenantId, int stopId, [NotNullWhen(true)] out string? json)
    {
        return _entries.TryGetValue(Key(tenantId, stopId), out json);
    }

    private static string Key(string tenantId, int stopId)
    {
        return $"{tenantId}|{stopId}";
    }
}
