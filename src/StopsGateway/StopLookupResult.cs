namespace ChaosLab.StopsGateway;

/// <summary>Outcome of reading one stop through the gateway.</summary>
/// <param name="StatusCode">HTTP status to return: 200, 404 or 503.</param>
/// <param name="Source">"live" (from the stops API), "cache" (fallback) or "none".</param>
/// <param name="Json">Body to return, for status 200.</param>
/// <param name="Reason">Why the stops API could not answer, for fallbacks and errors.</param>
public sealed record StopLookupResult(int StatusCode, string Source, string? Json, string? Reason)
{
    /// <summary>
    /// A fresh answer from the stops API.
    /// </summary>
    /// <param name="json">Response body.</param>
    /// <returns>The result.</returns>
    public static StopLookupResult Live(string json)
    {
        return new StopLookupResult(200, "live", json, null);
    }

    /// <summary>
    /// The last good answer, served because the stops API failed.
    /// </summary>
    /// <param name="json">Stored body.</param>
    /// <param name="reason">Why the stops API failed.</param>
    /// <returns>The result.</returns>
    public static StopLookupResult Cached(string json, string reason)
    {
        return new StopLookupResult(200, "cache", json, reason);
    }

    /// <summary>
    /// The stop does not exist for this tenant.
    /// </summary>
    /// <returns>The result.</returns>
    public static StopLookupResult NotFound()
    {
        return new StopLookupResult(404, "live", null, null);
    }

    /// <summary>
    /// The stops API failed and there is no fallback.
    /// </summary>
    /// <param name="reason">Why the stops API failed.</param>
    /// <returns>The result.</returns>
    public static StopLookupResult Unavailable(string reason)
    {
        return new StopLookupResult(503, "none", null, reason);
    }
}
