namespace ChaosLab.StopsGateway;

/// <summary>
/// Endpoints of the gateway: the stops read API, health probes and the chaos admin API.
/// </summary>
public static class GatewayEndpoints
{
    private const int DefaultChaosSeconds = 60;
    private const int MaximumChaosSeconds = 600;

    /// <summary>
    /// Maps all endpoints.
    /// </summary>
    /// <param name="app">The web application.</param>
    public static void MapGatewayEndpoints(this WebApplication app)
    {
        app.MapGet("/api/stops/{id:int}", GetStopAsync);
        app.MapGet("/health/live", () => Results.Ok(new { status = "Healthy" }));
        app.MapGet("/health/ready", GetReadinessAsync);
        app.MapGet("/admin/chaos", (ChaosSettings chaos) => Results.Ok(Describe(chaos)));
        app.MapPost("/admin/chaos/fault", EnableFault);
        app.MapDelete("/admin/chaos", (ChaosSettings chaos) =>
        {
            chaos.Disable();
            return Results.Ok(Describe(chaos));
        });
    }

    /// <summary>
    /// GET /api/stops/{id}: reads a stop of the caller's tenant (X-Tenant-Id header).
    /// The X-Data-Source response header says whether the answer is live or a fallback copy.
    /// </summary>
    /// <param name="id">Stop id.</param>
    /// <param name="context">HTTP context of the call.</param>
    /// <param name="lookup">Stop reader.</param>
    /// <returns>200 with the stop, 400 without tenant, 404 when the tenant has no such stop, 503 when unavailable.</returns>
    private static async Task<IResult> GetStopAsync(int id, HttpContext context, StopLookup lookup)
    {
        var tenantId = context.Request.Headers["X-Tenant-Id"].ToString();
        if (string.IsNullOrWhiteSpace(tenantId))
        {
            return Results.Problem(statusCode: 400, title: "X-Tenant-Id header is required");
        }

        var result = await lookup.GetAsync(tenantId, id, context.RequestAborted);
        context.Response.Headers["X-Data-Source"] = result.Source;
        return result.StatusCode switch
        {
            200 => Results.Content(result.Json, "application/json"),
            404 => Results.NotFound(),
            _ => Results.Problem(statusCode: 503, title: "Stops service unavailable", detail: result.Reason),
        };
    }

    /// <summary>
    /// GET /health/ready: reports whether the stops API answers within 500 ms, the circuit breaker state and any
    /// injected fault. The gateway stays ready (Degraded) while the stops API is down, because it can still serve fallbacks.
    /// </summary>
    /// <param name="clientFactory">Creates the probe client.</param>
    /// <param name="options">Gateway settings.</param>
    /// <param name="circuit">Circuit breaker state.</param>
    /// <param name="chaos">Injected fault switches.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away.</param>
    /// <returns>200 with the readiness details.</returns>
    private static async Task<IResult> GetReadinessAsync(
        IHttpClientFactory clientFactory,
        GatewayOptions options,
        CircuitStatus circuit,
        ChaosSettings chaos,
        CancellationToken cancellationToken)
    {
        var upstreamUp = false;
        try
        {
            using var response = await clientFactory.CreateClient("upstream-probe").GetAsync("health/live", cancellationToken);
            upstreamUp = response.IsSuccessStatusCode;
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
        {
            upstreamUp = false;
        }

        return Results.Ok(new
        {
            status = upstreamUp ? "Healthy" : "Degraded",
            upstream = upstreamUp ? "up" : "no answer",
            circuit = options.ResilienceEnabled ? circuit.State : "n/a",
            resilience = options.ResilienceEnabled ? "on" : "off",
            chaos = Describe(chaos),
        });
    }

    /// <summary>
    /// POST /admin/chaos/fault: makes the Polly chaos strategy return 503 for a share of the calls to the stops API.
    /// </summary>
    /// <param name="rate">Share of calls, greater than 0 and at most 1.</param>
    /// <param name="seconds">Duration after which the fault switches itself off (default 60, at most 600).</param>
    /// <param name="chaos">Injected fault switches.</param>
    /// <returns>200 with the new state, or 400 for invalid values.</returns>
    private static IResult EnableFault(double rate, int? seconds, ChaosSettings chaos)
    {
        var duration = seconds ?? DefaultChaosSeconds;
        if (rate is <= 0 or > 1 || duration is < 1 or > MaximumChaosSeconds)
        {
            return Results.Problem(statusCode: 400, title: $"rate must be in (0, 1] and seconds in [1, {MaximumChaosSeconds}]");
        }

        chaos.EnableFault(rate, duration);
        return Results.Ok(Describe(chaos));
    }

    private static object Describe(ChaosSettings chaos)
    {
        return new
        {
            fault = chaos.FaultEnabled ? $"inject 503 into {chaos.FaultRate:P0} of calls" : "none",
            since = chaos.Since,
        };
    }
}
