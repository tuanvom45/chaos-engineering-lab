using ChaosLab.StopsGateway;
using NUnit.Framework;

namespace ChaosLab.Tests;

/// <summary>Tests of <see cref="ChaosSettings"/>.</summary>
public class ChaosSettingsTest
{
    /// <summary>A rate above 1 is clamped to 1.</summary>
    [Test]
    public void EnableFault_RateAboveOne_IsClampedToOne()
    {
        using var chaos = new ChaosSettings();

        chaos.EnableFault(5, 60);

        Assert.That(chaos.FaultEnabled, Is.True);
        Assert.That(chaos.FaultRate, Is.EqualTo(1));
    }

    /// <summary>Disable switches the fault off.</summary>
    [Test]
    public void Disable_AfterEnable_TurnsFaultOff()
    {
        using var chaos = new ChaosSettings();
        chaos.EnableFault(0.3, 60);

        chaos.Disable();

        Assert.That(chaos.FaultEnabled, Is.False);
        Assert.That(chaos.FaultRate, Is.Zero);
    }

    /// <summary>The fault switches itself off when its duration ends.</summary>
    [Test]
    public async Task EnableFault_DurationEnds_TurnsFaultOff()
    {
        using var chaos = new ChaosSettings();

        chaos.EnableFault(0.3, 1);
        await Task.Delay(TimeSpan.FromSeconds(1.5));

        Assert.That(chaos.FaultEnabled, Is.False);
    }
}
