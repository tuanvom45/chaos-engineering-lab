using System.Diagnostics;
using ChaosLab.ChaosAgent;
using NUnit.Framework;

namespace ChaosLab.Tests;

/// <summary>Tests of <see cref="NetworkFaultState"/>.</summary>
public class NetworkFaultStateTest
{
    /// <summary>With the latency fault, a request chunk waits at least the latency.</summary>
    [Test]
    public async Task ApplyAsync_LatencyOnRequest_WaitsAtLeastTheLatency()
    {
        var state = new NetworkFaultState();
        state.SetLatency(200);
        var watch = Stopwatch.StartNew();

        await state.ApplyAsync(isRequest: true, CancellationToken.None);

        Assert.That(watch.ElapsedMilliseconds, Is.GreaterThanOrEqualTo(190));
    }

    /// <summary>The latency fault does not delay response chunks, so each call gets the latency once.</summary>
    [Test]
    public async Task ApplyAsync_LatencyOnResponse_DoesNotWait()
    {
        var state = new NetworkFaultState();
        state.SetLatency(2000);
        var watch = Stopwatch.StartNew();

        await state.ApplyAsync(isRequest: false, CancellationToken.None);

        Assert.That(watch.ElapsedMilliseconds, Is.LessThan(500));
    }

    /// <summary>A blackhole holds traffic until the fault is removed.</summary>
    [Test]
    public async Task ApplyAsync_Blackhole_WaitsUntilReset()
    {
        var state = new NetworkFaultState();
        state.SetBlackhole();

        var forwarded = state.ApplyAsync(isRequest: true, CancellationToken.None);
        await Task.Delay(200);
        var heldWhileFaulted = !forwarded.IsCompleted;
        state.Reset();
        await forwarded.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.That(heldWhileFaulted, Is.True);
        Assert.That(forwarded.IsCompletedSuccessfully, Is.True);
    }

    /// <summary>The reject fault tells the proxy to drop open connections.</summary>
    [Test]
    public void SetReject_RaisesConnectionsReset()
    {
        var state = new NetworkFaultState();
        var raised = false;
        state.ConnectionsReset += () => raised = true;

        state.SetReject();

        Assert.That(raised, Is.True);
        Assert.That(state.Fault, Is.EqualTo(NetworkFault.Reject));
    }
}
