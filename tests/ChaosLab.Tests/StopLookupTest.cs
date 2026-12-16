using System.Net;
using ChaosLab.StopsGateway;
using NUnit.Framework;

namespace ChaosLab.Tests;

/// <summary>Tests of <see cref="StopLookup"/>: live reads, fallback and tenant isolation of the fallback.</summary>
public class StopLookupTest
{
    private const string StopJson = "{\"id\":7,\"tenantId\":\"tenant-a\",\"name\":\"Stop A-007\"}";

    /// <summary>A successful read is returned as live data and stored for later fallbacks.</summary>
    [Test]
    public async Task GetAsync_UpstreamReturnsStop_ReturnsLiveAndStoresIt()
    {
        var cache = new LastKnownGoodCache();
        var lookup = CreateLookup(new StubHandler(HttpStatusCode.OK, StopJson), cache, resilience: "on");

        var result = await lookup.GetAsync("tenant-a", 7, CancellationToken.None);

        Assert.That(result.StatusCode, Is.EqualTo(200));
        Assert.That(result.Source, Is.EqualTo("live"));
        Assert.That(cache.TryGet("tenant-a", 7, out _), Is.True);
    }

    /// <summary>With resilience on, a failed read returns the last good answer of the same tenant.</summary>
    [Test]
    public async Task GetAsync_UpstreamFailsAndResilienceOn_ReturnsCachedCopy()
    {
        var cache = new LastKnownGoodCache();
        cache.Store("tenant-a", 7, StopJson);
        var lookup = CreateLookup(StubHandler.Throwing(), cache, resilience: "on");

        var result = await lookup.GetAsync("tenant-a", 7, CancellationToken.None);

        Assert.That(result.StatusCode, Is.EqualTo(200));
        Assert.That(result.Source, Is.EqualTo("cache"));
        Assert.That(result.Json, Is.EqualTo(StopJson));
    }

    /// <summary>With resilience off, a failed read is an error even when a cached copy exists.</summary>
    [Test]
    public async Task GetAsync_UpstreamFailsAndResilienceOff_ReturnsUnavailable()
    {
        var cache = new LastKnownGoodCache();
        cache.Store("tenant-a", 7, StopJson);
        var lookup = CreateLookup(StubHandler.Throwing(), cache, resilience: "off");

        var result = await lookup.GetAsync("tenant-a", 7, CancellationToken.None);

        Assert.That(result.StatusCode, Is.EqualTo(503));
    }

    /// <summary>The fallback never serves a copy that another tenant read.</summary>
    [Test]
    public async Task GetAsync_UpstreamFailsAndOnlyOtherTenantCached_ReturnsUnavailable()
    {
        var cache = new LastKnownGoodCache();
        cache.Store("tenant-a", 7, StopJson);
        var lookup = CreateLookup(StubHandler.Throwing(), cache, resilience: "on");

        var result = await lookup.GetAsync("tenant-b", 7, CancellationToken.None);

        Assert.That(result.StatusCode, Is.EqualTo(503));
        Assert.That(result.Json, Is.Null);
    }

    /// <summary>A 5xx answer from the stops API is treated as a failure and falls back.</summary>
    [Test]
    public async Task GetAsync_UpstreamReturns503AndResilienceOn_ReturnsCachedCopy()
    {
        var cache = new LastKnownGoodCache();
        cache.Store("tenant-a", 7, StopJson);
        var lookup = CreateLookup(new StubHandler(HttpStatusCode.ServiceUnavailable, string.Empty), cache, resilience: "on");

        var result = await lookup.GetAsync("tenant-a", 7, CancellationToken.None);

        Assert.That(result.Source, Is.EqualTo("cache"));
    }

    /// <summary>Not found is a valid answer, not a failure, so it does not fall back.</summary>
    [Test]
    public async Task GetAsync_UpstreamReturnsNotFound_ReturnsNotFound()
    {
        var cache = new LastKnownGoodCache();
        var lookup = CreateLookup(new StubHandler(HttpStatusCode.NotFound, string.Empty), cache, resilience: "on");

        var result = await lookup.GetAsync("tenant-a", 150, CancellationToken.None);

        Assert.That(result.StatusCode, Is.EqualTo(404));
    }

    private static StopLookup CreateLookup(HttpMessageHandler handler, LastKnownGoodCache cache, string resilience)
    {
        var client = new HttpClient(handler) { BaseAddress = new Uri("http://stops.test/") };
        return new StopLookup(client, cache, new GatewayOptions { Resilience = resilience });
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _statusCode;
        private readonly string _body;
        private readonly bool _throw;

        public StubHandler(HttpStatusCode statusCode, string body)
            : this(statusCode, body, false)
        {
        }

        private StubHandler(HttpStatusCode statusCode, string body, bool throwException)
        {
            _statusCode = statusCode;
            _body = body;
            _throw = throwException;
        }

        public static StubHandler Throwing()
        {
            return new StubHandler(HttpStatusCode.OK, string.Empty, true);
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (_throw)
            {
                throw new HttpRequestException("connection refused");
            }

            return Task.FromResult(new HttpResponseMessage(_statusCode) { Content = new StringContent(_body) });
        }
    }
}
