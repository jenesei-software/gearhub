using GearHub.Core.Models;
using Xunit;

namespace GearHub.Core.Tests;

public class BatteryReadingTests
{
    [Fact]
    public void ChargingWithoutLevel_KeepsPreviousPercent()
    {
        var previous = new BatteryReading { Percent = 50 };
        var current = new BatteryReading { IsCharging = true };

        var merged = BatteryReading.PreserveKnownLevel(previous, current);

        Assert.Equal(50, merged.Percent);
        Assert.True(merged.IsCharging);
    }

    [Fact]
    public void ChargingWithNewLevel_UsesNewLevel()
    {
        var previous = new BatteryReading { Percent = 50 };
        var current = new BatteryReading { Percent = 80, IsCharging = true };

        var merged = BatteryReading.PreserveKnownLevel(previous, current);

        Assert.Equal(80, merged.Percent);
        Assert.True(merged.IsCharging);
    }

    [Fact]
    public void UnavailableReading_KeepsPrevious()
    {
        var previous = new BatteryReading { Percent = 50 };
        var current = BatteryReading.Unknown;

        var merged = BatteryReading.PreserveKnownLevel(previous, current);

        Assert.Equal(50, merged.Percent);
    }

    [Fact]
    public void NoPrevious_ChargingWithoutLevel_StaysChargingOnly()
    {
        var current = new BatteryReading { IsCharging = true };

        var merged = BatteryReading.PreserveKnownLevel(null, current);

        Assert.Null(merged.Percent);
        Assert.True(merged.IsCharging);
        Assert.True(merged.IsAvailable);
    }
}
