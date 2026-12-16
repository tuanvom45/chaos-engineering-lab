// Local stand-in for the Azure Chaos Studio agent: a TCP proxy in front of the stops API that can add latency,
// hold or reset traffic, a CPU pressure generator, and a supervisor that can stop and restart the stops API.
using ChaosLab.ChaosAgent;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddFilter("Microsoft", LogLevel.Warning);
builder.Logging.AddSimpleConsole(console =>
{
    console.SingleLine = true;
    console.TimestampFormat = "HH:mm:ss.fff ";
});

var options = builder.Configuration.GetSection("Agent").Get<AgentOptions>() ?? new AgentOptions();
builder.WebHost.UseUrls(options.ControlUrl);
builder.Services.AddSingleton(options);
builder.Services.AddSingleton<NetworkFaultState>();
builder.Services.AddSingleton<CpuPressure>();
builder.Services.AddSingleton<ServiceSupervisor>();
builder.Services.AddHostedService(provider => provider.GetRequiredService<ServiceSupervisor>());
builder.Services.AddSingleton<FaultCoordinator>();
builder.Services.AddHostedService<TcpForwarder>();

var app = builder.Build();
app.MapFaultEndpoints();
app.Run();
