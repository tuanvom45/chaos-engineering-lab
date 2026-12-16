using ChaosLab.StopsGateway;
using NUnit.Framework;

namespace ChaosLab.Tests;

/// <summary>Tests of <see cref="LastKnownGoodCache"/>.</summary>
public class LastKnownGoodCacheTest
{
    /// <summary>A stored answer is found again for the same tenant and stop.</summary>
    [Test]
    public void TryGet_SameTenantAndStop_ReturnsStoredJson()
    {
        var cache = new LastKnownGoodCache();
        cache.Store("tenant-a", 7, "{\"id\":7}");

        var found = cache.TryGet("tenant-a", 7, out var json);

        Assert.That(found, Is.True);
        Assert.That(json, Is.EqualTo("{\"id\":7}"));
    }

    /// <summary>Another tenant never gets the stored answer, even for the same stop id.</summary>
    [Test]
    public void TryGet_OtherTenantSameStopId_ReturnsFalse()
    {
        var cache = new LastKnownGoodCache();
        cache.Store("tenant-a", 7, "{\"id\":7}");

        var found = cache.TryGet("tenant-b", 7, out var json);

        Assert.That(found, Is.False);
        Assert.That(json, Is.Null);
    }
}
