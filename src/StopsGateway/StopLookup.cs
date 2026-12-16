using System.Net;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace ChaosLab.StopsGateway;

/// <summary>
/// Reads a stop from the stops API for one tenant. When the call fails and resilience is on,
/// it falls back to the last good answer for the same tenant and stop.
/// </summary>
public sealed class StopLookup
{
    private readonly HttpClient _client;
    private readonly LastKnownGoodCache _cache;
    private readonly GatewayOptions _options;

    /// <summary>
    /// Creates the lookup.
    /// </summary>
    /// <param name="client">HTTP client of the stops API, with or without the resilience pipeline.</param>
    /// <param name="cache">Fallback cache.</param>
    /// <param name="options">Gateway settings.</param>
    public StopLookup(HttpClient client, LastKnownGoodCache cache, GatewayOptions options)
    {
        _client = client;
        _cache = cache;
        _options = options;
    }

    /// <summary>
    /// Reads one stop.
    /// </summary>
    /// <param name="tenantId">Tenant of the caller.</param>
    /// <param name="stopId">Stop id.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away.</param>
    /// <returns>The stop, a fallback copy, not found, or unavailable.</returns>
    public async Task<StopLookupResult> GetAsync(string tenantId, int stopId, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"stops/{stopId}");
            request.Headers.Add("X-Tenant-Id", tenantId);
            using var response = await _client.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return StopLookupResult.NotFound();
            }

            if (!response.IsSuccessStatusCode)
            {
                return Fallback(tenantId, stopId, $"stops API returned {(int)response.StatusCode}");
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            _cache.Store(tenantId, stopId, json);
            return StopLookupResult.Live(json);
        }
        catch (Exception exception) when (IsUpstreamFailure(exception) && !cancellationToken.IsCancellationRequested)
        {
            return Fallback(tenantId, stopId, exception.GetType().Name);
        }
    }

    private static bool IsUpstreamFailure(Exception exception)
    {
        return exception is HttpRequestException
            or TimeoutRejectedException
            or BrokenCircuitException
            or OperationCanceledException;
    }

    private StopLookupResult Fallback(string tenantId, int stopId, string reason)
    {
        if (_options.ResilienceEnabled && _cache.TryGet(tenantId, stopId, out var json))
        {
            return StopLookupResult.Cached(json, reason);
        }

        return StopLookupResult.Unavailable(reason);
    }
}
