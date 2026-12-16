namespace ChaosLab.ChaosAgent;

/// <summary>
/// Control API of the agent. Each POST injects one fault for at most <c>seconds</c>; DELETE removes it.
/// </summary>
public static class FaultEndpoints
{
    private const int DefaultSeconds = 60;
    private const int MaximumSeconds = 600;

    /// <summary>
    /// Maps the control endpoints.
    /// </summary>
    /// <param name="app">The web application.</param>
    public static void MapFaultEndpoints(this WebApplication app)
    {
        app.MapGet("/faults", (FaultCoordinator coordinator) => Results.Ok(coordinator.Snapshot()));

        app.MapPost("/faults/latency", (int milliseconds, int? seconds, FaultCoordinator coordinator) =>
        {
            if (milliseconds is < 1 or > 30_000)
            {
                return Results.Problem(statusCode: 400, title: "milliseconds must be between 1 and 30000");
            }

            return Run(seconds, duration => coordinator.InjectLatency(milliseconds, duration), coordinator);
        });

        app.MapPost("/faults/blackhole", (int? seconds, FaultCoordinator coordinator) =>
            Run(seconds, coordinator.InjectBlackhole, coordinator));

        app.MapPost("/faults/reject", (int? seconds, FaultCoordinator coordinator) =>
            Run(seconds, coordinator.InjectReject, coordinator));

        app.MapPost("/faults/cpu", (int level, int? seconds, FaultCoordinator coordinator) =>
        {
            if (level is < 1 or > 99)
            {
                return Results.Problem(statusCode: 400, title: "level must be between 1 and 99");
            }

            return Run(seconds, duration => coordinator.InjectCpuPressure(level, duration), coordinator);
        });

        app.MapPost("/faults/stop-service", (int? seconds, FaultCoordinator coordinator, ServiceSupervisor supervisor) =>
        {
            if (!supervisor.IsEnabled)
            {
                return Results.Problem(statusCode: 409, title: "No supervised service is configured");
            }

            return Run(seconds, coordinator.InjectServiceStop, coordinator);
        });

        app.MapDelete("/faults", (FaultCoordinator coordinator) =>
        {
            coordinator.Reset();
            return Results.Ok(coordinator.Snapshot());
        });
    }

    private static IResult Run(int? seconds, Action<int> inject, FaultCoordinator coordinator)
    {
        var duration = seconds ?? DefaultSeconds;
        if (duration is < 1 or > MaximumSeconds)
        {
            return Results.Problem(statusCode: 400, title: $"seconds must be between 1 and {MaximumSeconds}");
        }

        inject(duration);
        return Results.Ok(coordinator.Snapshot());
    }
}
