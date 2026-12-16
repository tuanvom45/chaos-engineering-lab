// Upstream data service: owns the stops of each tenant.
// Every read is filtered by the X-Tenant-Id header, the way row-level security filters rows per tenant.
var builder = WebApplication.CreateBuilder(args);
builder.Logging.SetMinimumLevel(LogLevel.Warning);
var app = builder.Build();

var stops = Enumerable.Range(1, 100).Select(id => new Stop(id, "tenant-a", $"Stop A-{id:000}"))
    .Concat(Enumerable.Range(101, 100).Select(id => new Stop(id, "tenant-b", $"Stop B-{id:000}")))
    .ToDictionary(stop => stop.Id);

app.MapGet("/health/live", () => Results.Ok(new { status = "Healthy" }));
app.MapGet("/health/ready", () => Results.Ok(new { status = "Healthy" }));

app.MapGet("/stops/{id:int}", (int id, HttpRequest request) =>
{
    var tenantId = request.Headers["X-Tenant-Id"].ToString();
    if (string.IsNullOrWhiteSpace(tenantId))
    {
        return Results.Problem(statusCode: 400, title: "X-Tenant-Id header is required");
    }

    return stops.TryGetValue(id, out var stop) && stop.TenantId == tenantId
        ? Results.Ok(stop)
        : Results.NotFound();
});

app.Run();

/// <summary>A bus stop owned by one tenant.</summary>
/// <param name="Id">Stop id, unique across tenants.</param>
/// <param name="TenantId">Owner tenant.</param>
/// <param name="Name">Display name.</param>
internal sealed record Stop(int Id, string TenantId, string Name);
