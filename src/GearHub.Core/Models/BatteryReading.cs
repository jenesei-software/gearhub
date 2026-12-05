namespace GearHub.Core.Models;

/// <summary>Coarse battery level that some devices report (for example, XInput).</summary>
public enum CoarseBatteryLevel
{
    Unknown = 0,
    Empty,
    Low,
    Medium,
    High,
    Full,
}

/// <summary>Device battery. The percentage is not always known — then only <see cref="Coarse"/> is set.</summary>
public sealed record BatteryReading
{
    public static BatteryReading Unknown { get; } = new();

    public int? Percent { get; init; }

    public CoarseBatteryLevel Coarse { get; init; } = CoarseBatteryLevel.Unknown;

    public bool IsCharging { get; init; }

    public bool IsAvailable => Percent is not null || Coarse != CoarseBatteryLevel.Unknown || IsCharging;

    /// <summary>
    /// Some devices stop reporting the level while charging: the status says "charging" but the
    /// counter is zero. Keep the last known level instead of replacing it with nothing.
    /// </summary>
    public static BatteryReading PreserveKnownLevel(BatteryReading? previous, BatteryReading current)
    {
        if (previous is null)
        {
            return current;
        }

        if (!current.IsAvailable)
        {
            return previous;
        }

        if (current.IsCharging
            && current.Percent is null
            && current.Coarse == CoarseBatteryLevel.Unknown)
        {
            return current with
            {
                Percent = previous.Percent,
                Coarse = previous.Coarse,
            };
        }

        return current;
    }
}
