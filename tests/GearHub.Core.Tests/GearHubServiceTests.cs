using GearHub.Core.Abstractions;
using GearHub.Core.Models;
using GearHub.Core.Persistence;
using GearHub.Core.Services;
using Xunit;

namespace GearHub.Core.Tests;

public class GearHubServiceTests
{
    private static readonly DateTimeOffset Start = new(2026, 9, 13, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task TracksDeviceLifecycle_Online_Attention_Lost()
    {
        var time = new FakeTimeProvider(Start);
        var store = new MemoryStore();
        var provider = new FakeProvider();
        var service = new GearHubService([provider], store, new DeviceFilter(), new StatusPolicy(), time);

        // 1. Device is connected.
        provider.Observations =
        [
            new GearObservation
            {
                DeviceId = "ble:mouse",
                Name = "MX Master 3S",
                Source = "Bluetooth LE",
                Kind = GearKind.Mouse,
                Battery = new BatteryReading { Percent = 75 },
            },
        ];

        var online = await service.ScanAsync();
        var device = Assert.Single(online.Devices);
        Assert.Equal(GearStatus.Online, device.Status);
        Assert.Equal(75, device.Battery.Percent);
        Assert.Equal(Start, device.LastSeenUtc);

        // 2. After 2 hours the device went offline — yellow.
        time.Now = Start + TimeSpan.FromHours(2);
        provider.Observations = [];

        var recentlyOffline = await service.ScanAsync();
        device = Assert.Single(recentlyOffline.Devices);
        Assert.Equal(GearStatus.Attention, device.Status);
        Assert.False(device.IsConnected);
        Assert.Equal(Start, device.LastSeenUtc);

        // 3. After a day — red, battery from history is preserved.
        time.Now = Start + TimeSpan.FromHours(25);

        var lost = await service.ScanAsync();
        device = Assert.Single(lost.Devices);
        Assert.Equal(GearStatus.Lost, device.Status);
        Assert.Equal(75, device.Battery.Percent);
    }

    [Fact]
    public async Task KeepsLastKnownBatteryWhenDeviceIsAsleep()
    {
        var time = new FakeTimeProvider(Start);
        var store = new MemoryStore();
        var provider = new FakeProvider
        {
            Observations =
            [
                new GearObservation
                {
                    DeviceId = "hidpp:1",
                    Name = "Logitech-мышь",
                    Source = "Logitech HID++",
                    Kind = GearKind.Mouse,
                    Battery = new BatteryReading { Percent = 75 },
                },
            ],
        };

        var service = new GearHubService([provider], store, new DeviceFilter(), new StatusPolicy(), time);

        var first = await service.ScanAsync();
        Assert.Equal(75, Assert.Single(first.Devices).Battery.Percent);

        // The device fell asleep: the battery could not be read.
        time.Now = Start + TimeSpan.FromMinutes(1);
        provider.Observations =
        [
            new GearObservation
            {
                DeviceId = "hidpp:1",
                Name = "Logitech-мышь",
                Source = "Logitech HID++",
                Kind = GearKind.Mouse,
            },
        ];

        var second = await service.ScanAsync();
        Assert.Equal(75, Assert.Single(second.Devices).Battery.Percent);
    }

    [Fact]
    public async Task KeepsLastKnownBatteryWhileCharging()
    {
        var time = new FakeTimeProvider(Start);
        var provider = new FakeProvider
        {
            Observations =
            [
                new GearObservation
                {
                    DeviceId = "hidpp:keyboard",
                    Name = "MX Keys",
                    Source = "Logitech HID++",
                    Kind = GearKind.Keyboard,
                    Battery = new BatteryReading { Percent = 50 },
                },
            ],
        };

        var service = new GearHubService(
            [provider], new MemoryStore(), new DeviceFilter(), new StatusPolicy(), time);

        Assert.Equal(50, Assert.Single((await service.ScanAsync()).Devices).Battery.Percent);

        // While charging the keyboard reports the status but no percentage: do not lose the last known level.
        time.Now = Start + TimeSpan.FromMinutes(1);
        provider.Observations =
        [
            new GearObservation
            {
                DeviceId = "hidpp:keyboard",
                Name = "MX Keys",
                Source = "Logitech HID++",
                Kind = GearKind.Keyboard,
                Battery = new BatteryReading { IsCharging = true },
            },
        ];

        var charging = Assert.Single((await service.ScanAsync()).Devices).Battery;
        Assert.Equal(50, charging.Percent);
        Assert.True(charging.IsCharging);
    }

    [Fact]
    public async Task CollapsesTwinsOfTheSameDeviceAcrossConnectionModes()
    {
        var time = new FakeTimeProvider(Start);
        var store = new MemoryStore();
        var provider = new FakeProvider();
        var service = new GearHubService([provider], store, new DeviceFilter(), new StatusPolicy(), time);

        // 1. The headset is connected over its Lightspeed dongle.
        provider.Observations =
        [
            new GearObservation
            {
                DeviceId = "hidpp:g435-dongle",
                Name = "G435 Wireless Gaming Headset",
                Source = "Logitech HID++",
                Kind = GearKind.Headset,
            },
        ];

        var onDongle = await service.ScanAsync();
        Assert.Equal("G435 Wireless Gaming Headset", Assert.Single(onDongle.Devices).Name);

        // 2. The user switches the headset to Bluetooth: both twins exist, the online one wins.
        time.Now = Start + TimeSpan.FromMinutes(5);
        provider.Observations =
        [
            new GearObservation
            {
                DeviceId = "bthfp:40589931C077",
                Name = "G435 Bluetooth Gaming Headset",
                Source = "Bluetooth (HFP)",
                Kind = GearKind.Headset,
                Battery = new BatteryReading { Percent = 100 },
            },
        ];

        var onBluetooth = await service.ScanAsync();
        var device = Assert.Single(onBluetooth.Devices);
        Assert.Equal("G435 Bluetooth Gaming Headset", device.Name);
        Assert.Equal(GearStatus.Online, device.Status);
        Assert.Equal(100, device.Battery.Percent);

        // 3. Both twins are offline — only the freshest one stays visible.
        time.Now = Start + TimeSpan.FromMinutes(10);
        provider.Observations = [];

        var offline = await service.ScanAsync();
        Assert.Equal("G435 Bluetooth Gaming Headset", Assert.Single(offline.Devices).Name);
    }

    [Fact]
    public async Task ForgetsDevicesNotSeenWithinTheRetentionWindow()
    {
        var time = new FakeTimeProvider(Start);
        var store = new MemoryStore();
        var provider = new FakeProvider
        {
            Observations =
            [
                new GearObservation
                {
                    DeviceId = "xinput:0",
                    Name = "Xbox gamepad (slot 1)",
                    Source = "XInput",
                    Kind = GearKind.Gamepad,
                    Battery = new BatteryReading { Coarse = CoarseBatteryLevel.Full },
                },
            ],
        };

        var policy = new StatusPolicy { RetentionWindow = TimeSpan.FromDays(7) };
        var service = new GearHubService([provider], store, new DeviceFilter(), policy, time);

        Assert.Single((await service.ScanAsync()).Devices);

        // A week later the gamepad is still unplugged but still inside the retention window: red, visible.
        time.Now = Start + TimeSpan.FromDays(6);
        provider.Observations = [];

        var kept = await service.ScanAsync();
        Assert.Equal(GearStatus.Lost, Assert.Single(kept.Devices).Status);

        // Past the window it is no longer history worth keeping: the row and the record go away.
        time.Now = Start + TimeSpan.FromDays(8);

        var forgotten = await service.ScanAsync();
        Assert.Empty(forgotten.Devices);
        Assert.Empty(store.GetAll());
    }

    [Fact]
    public async Task ForgetsADeviceThatProvidersKeepReportingAsOffline()
    {
        var time = new FakeTimeProvider(Start);
        var store = new MemoryStore();
        var provider = new FakeProvider
        {
            Observations =
            [
                new GearObservation
                {
                    DeviceId = "hidpp:headset",
                    Name = "G435 Wireless Gaming Headset",
                    Source = "Logitech HID++",
                    Kind = GearKind.Headset,
                    IsConnected = false,
                    IsTrusted = true,
                },
            ],
        };

        var policy = new StatusPolicy { RetentionWindow = TimeSpan.FromDays(7) };
        var service = new GearHubService([provider], store, new DeviceFilter(), policy, time);

        Assert.Single((await service.ScanAsync()).Devices);

        // The dongle keeps reporting its paired headset as absent; after the retention window
        // the row must disappear even though the provider still mentions the device.
        time.Now = Start + TimeSpan.FromDays(8);

        Assert.Empty((await service.ScanAsync()).Devices);
        Assert.Single(store.GetAll());

        // The device reconnects later — it comes back without any extra bookkeeping.
        provider.Observations =
        [
            new GearObservation
            {
                DeviceId = "hidpp:headset",
                Name = "G435 Wireless Gaming Headset",
                Source = "Logitech HID++",
                Kind = GearKind.Headset,
                Battery = new BatteryReading { Percent = 70 },
            },
        ];

        var back = await service.ScanAsync();
        var device = Assert.Single(back.Devices);
        Assert.Equal(GearStatus.Online, device.Status);
        Assert.Equal(70, device.Battery.Percent);
    }

    [Fact]
    public async Task HidesDevicesWhoseNameHasNoLetters()
    {
        var time = new FakeTimeProvider(Start);
        var provider = new FakeProvider
        {
            Observations =
            [
                new GearObservation
                {
                    DeviceId = "hidpp:broken",
                    Name = "\u0010",
                    Source = "Logitech HID++",
                    Kind = GearKind.Headset,
                    Battery = new BatteryReading { IsCharging = true },
                    IsTrusted = true,
                },
            ],
        };

        var service = new GearHubService(
            [provider], new MemoryStore(), new DeviceFilter(), new StatusPolicy(), time);
        var snapshot = await service.ScanAsync();

        // A broken vendor string (the G435 dongle used to report 0x10) must not become a card.
        Assert.Empty(snapshot.Devices);
    }

    [Fact]
    public async Task HidesIgnoredDevices()
    {
        var time = new FakeTimeProvider(Start);
        var store = new MemoryStore();
        store.SetIgnored("ble:junk", true);

        var provider = new FakeProvider
        {
            Observations =
            [
                new GearObservation
                {
                    DeviceId = "ble:junk",
                    Name = "Unknown gadget",
                    Source = "Bluetooth LE",
                    Battery = new BatteryReading { Percent = 10 },
                },
            ],
        };

        var service = new GearHubService([provider], store, new DeviceFilter(), new StatusPolicy(), time);
        var snapshot = await service.ScanAsync();

        Assert.Empty(snapshot.Devices);
    }

    [Fact]
    public async Task ReportsProviderErrors_WithoutFailingScan()
    {
        var time = new FakeTimeProvider(Start);
        var service = new GearHubService([new ThrowingProvider()], new MemoryStore(), new DeviceFilter(), new StatusPolicy(), time);

        var snapshot = await service.ScanAsync();

        Assert.Empty(snapshot.Devices);
        Assert.Single(snapshot.ProviderErrors);
    }

    private sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeProvider : IGearProvider
    {
        public string ProviderName => "Fake";

        public IReadOnlyList<GearObservation> Observations { get; set; } = [];

        public Task<IReadOnlyList<GearObservation>> DiscoverAsync(CancellationToken cancellationToken)
            => Task.FromResult(Observations);
    }

    private sealed class ThrowingProvider : IGearProvider
    {
        public string ProviderName => "Throwing";

        public Task<IReadOnlyList<GearObservation>> DiscoverAsync(CancellationToken cancellationToken)
            => throw new InvalidOperationException("boom");
    }

    private sealed class MemoryStore : IPresenceStore
    {
        private readonly Dictionary<string, GearPresenceRecord> _records = new(StringComparer.Ordinal);
        private readonly HashSet<string> _ignored = new(StringComparer.Ordinal);

        public IReadOnlySet<string> IgnoredIds => new HashSet<string>(_ignored, StringComparer.Ordinal);

        public IReadOnlyCollection<GearPresenceRecord> GetAll() => _records.Values.ToList();

        public bool IsIgnored(string deviceId) => _ignored.Contains(deviceId);

        public void Replace(IEnumerable<GearPresenceRecord> records)
        {
            _records.Clear();
            foreach (var record in records)
            {
                _records[record.DeviceId] = record;
            }
        }

        public void SetIgnored(string deviceId, bool ignored)
        {
            if (ignored)
            {
                _ignored.Add(deviceId);
            }
            else
            {
                _ignored.Remove(deviceId);
            }
        }
    }
}
