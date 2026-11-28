using GearHub.Core.Models;

namespace GearHub.Core.Services;

/// <summary>Rules mapping device state to a color status.</summary>
public sealed class StatusPolicy
{
    /// <summary>How long after the last contact a device is considered "recently offline" (yellow).</summary>
    public TimeSpan RecentlyOfflineWindow { get; init; } = TimeSpan.FromHours(6);

    /// <summary>
    /// How long a device stays in the list after it was last seen. A gamepad unplugged weeks ago
    /// is noise, not history: such records are forgotten on the next scan.
    /// </summary>
    public TimeSpan RetentionWindow { get; init; } = TimeSpan.FromDays(7);

    public GearStatus Evaluate(bool isConnected, bool hasFault, DateTimeOffset lastSeenUtc, DateTimeOffset nowUtc)
    {
        if (isConnected)
        {
            return hasFault ? GearStatus.Attention : GearStatus.Online;
        }

        var offlineFor = nowUtc - lastSeenUtc;
        return offlineFor <= RecentlyOfflineWindow ? GearStatus.Attention : GearStatus.Lost;
    }

    /// <summary>True when the device has been unseen long enough to be dropped from history entirely.</summary>
    public bool ShouldForget(DateTimeOffset lastSeenUtc, DateTimeOffset nowUtc) => nowUtc - lastSeenUtc > RetentionWindow;
}
