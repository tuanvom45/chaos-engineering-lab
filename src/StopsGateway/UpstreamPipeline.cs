using System.Net;
using Microsoft.Extensions.Http.Resilience;
using Polly;
using Polly.Simmy;
using Polly.Simmy.Outcomes;

namespace ChaosLab.StopsGateway;

/// <summary>
/// Builds the Polly pipeline of the HTTP client that calls the stops API.
/// Order, outer to inner: total timeout, retry, circuit breaker, attempt timeout, chaos.
/// The chaos strategy is innermost, so every attempt can get an injected fault and the retry sees it.
/// </summary>
public static class UpstreamPipeline
{
    /// <summary>
    /// Adds the strategies to the pipeline.
    /// </summary>
    /// <param name="pipeline">Pipeline of the stops API client.</param>
    /// <param name="options">Gateway settings; resilience strategies are added only when resilience is on.</param>
    /// <param name="chaos">Switches of the injected fault.</param>
    /// <param name="circuit">Receives the circuit breaker state changes.</param>
    /// <param name="logger">Logs circuit breaker state changes.</param>
    public static void Configure(
        ResiliencePipelineBuilder<HttpResponseMessage> pipeline,
        GatewayOptions options,
        ChaosSettings chaos,
        CircuitStatus circuit,
        ILogger logger)
    {
        if (options.ResilienceEnabled)
        {
            pipeline.AddTimeout(TimeSpan.FromMilliseconds(options.TotalTimeoutMilliseconds));
            pipeline.AddRetry(new HttpRetryStrategyOptions
            {
                MaxRetryAttempts = options.MaxRetryAttempts,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                Delay = TimeSpan.FromMilliseconds(100),
            });
            pipeline.AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
            {
                FailureRatio = 0.5,
                MinimumThroughput = 10,
                SamplingDuration = TimeSpan.FromSeconds(10),
                BreakDuration = TimeSpan.FromSeconds(5),
                OnOpened = arguments =>
                {
                    circuit.Set("Open");
                    logger.LogWarning("Circuit to the stops API opened for {BreakDuration}", arguments.BreakDuration);
                    return ValueTask.CompletedTask;
                },
                OnHalfOpened = _ =>
                {
                    circuit.Set("HalfOpen");
                    return ValueTask.CompletedTask;
                },
                OnClosed = _ =>
                {
                    circuit.Set("Closed");
                    logger.LogWarning("Circuit to the stops API closed");
                    return ValueTask.CompletedTask;
                },
            });
            pipeline.AddTimeout(TimeSpan.FromMilliseconds(options.AttemptTimeoutMilliseconds));
        }

        pipeline.AddChaosOutcome(new ChaosOutcomeStrategyOptions<HttpResponseMessage>
        {
            EnabledGenerator = _ => ValueTask.FromResult(chaos.FaultEnabled),
            InjectionRateGenerator = _ => ValueTask.FromResult(chaos.FaultRate),
            OutcomeGenerator = _ => ValueTask.FromResult<Outcome<HttpResponseMessage>?>(
                Outcome.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable))),
        });
    }
}
