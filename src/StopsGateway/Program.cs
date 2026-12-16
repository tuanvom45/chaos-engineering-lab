// Gateway in front of the stops API, the way an orchestration service calls a data service.
// With Gateway__Resilience=on (default) calls go through timeout, retry and circuit breaker, and a failed read
// falls back to the last good answer of the same tenant. With "off" it is a plain HTTP client.
using ChaosLab.StopsGateway;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddFilter("Microsoft", LogLevel.Warning);
builder.Logging.AddFilter("System.Net.Http", LogLevel.Warning);
builder.Logging.AddFilter("Polly", LogLevel.None);
builder.Logging.AddSimpleConsole(console =>
{
    console.SingleLine = true;
    console.TimestampFormat = "HH:mm:ss.fff ";
});

var options = builder.Configuration.GetSection("Gateway").Get<GatewayOptions>() ?? new GatewayOptions();
builder.Services.AddSingleton(options);
builder.Services.AddSingleton<LastKnownGoodCache>();
builder.Services.AddSingleton<ChaosSettings>();
builder.Services.AddSingleton<CircuitStatus>();

builder.Services
    .AddHttpClient<StopLookup>(client =>
    {
        client.BaseAddress = new Uri(options.UpstreamBaseAddress);
        client.Timeout = TimeSpan.FromSeconds(options.ClientTimeoutSeconds);
    })
    .AddResilienceHandler("stops-upstream", (pipeline, context) =>
    {
        UpstreamPipeline.Configure(
            pipeline,
            options,
            context.ServiceProvider.GetRequiredService<ChaosSettings>(),
            context.ServiceProvider.GetRequiredService<CircuitStatus>(),
            context.ServiceProvider.GetRequiredService<ILogger<StopLookup>>());
    });

builder.Services.AddHttpClient("upstream-probe", client =>
{
    client.BaseAddress = new Uri(options.UpstreamBaseAddress);
    client.Timeout = TimeSpan.FromMilliseconds(500);
});

var app = builder.Build();
app.MapGatewayEndpoints();
app.Run();
