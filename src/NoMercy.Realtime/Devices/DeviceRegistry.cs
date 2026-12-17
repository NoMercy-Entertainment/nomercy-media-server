// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using Microsoft.Extensions.Logging;
using NoMercy.Realtime.Callers;

namespace NoMercy.Realtime.Devices;

/// <summary>
/// The devices this server has seen since it started: owner, open connections and the last hello.
/// Online means at least one open connection; the owner hears device.online and device.offline.
/// </summary>
public sealed class DeviceRegistry(
    IRealtimePublisher publisher,
    TimeProvider time,
    IDeviceStore store,
    DeviceUplink uplink,
    ILogger<DeviceRegistry> logger
)
{
    public sealed record KnownDevice(
        string Id,
        Guid OwnerId,
        int Connections,
        DeviceHello? Hello,
        DateTimeOffset LastSeen
    )
    {
        public bool IsOnline => Connections > 0;

        public string Name { get; init; } = string.Empty;

        public string Kind { get; init; } = string.Empty;

        public IReadOnlyList<string> StoredKinds { get; init; } = [];

        /// <summary>Never sent device.hello and never opened /realtime: it listens on the old device hub only.</summary>
        public bool IsOldClient { get; init; }

        /// <summary>The last device.state of the device; both false until it sends one.</summary>
        public bool Foreground { get; init; }

        public bool ScreenOn { get; init; }

        public IReadOnlyList<string> Kinds => Hello?.Capabilities?.Kinds ?? StoredKinds;
    }

    public sealed record ListedDevice(
        string Id,
        string Name,
        string Kind,
        IReadOnlyList<string> Kinds,
        bool Online,
        DateTimeOffset? LastSeen
    )
    {
        public DeviceLan? Lan { get; init; }

        /// <summary>The server the device is on.</summary>
        public DeviceServer? Server { get; init; }

        /// <summary>The device's fingerprint of the old device list; null when this server has none.</summary>
        public string? Fingerprint { get; init; }

        /// <summary>The app is in front.</summary>
        public bool Foreground { get; init; }

        /// <summary>The display is on. The picker skips the Cast wake when both are true.</summary>
        public bool ScreenOn { get; init; }

        /// <summary>Seen on the LAN by Cast.</summary>
        public bool CastReachable { get; init; }

        /// <summary>False for a Cast device that never ran the app.</summary>
        public bool IsRegisteredClient { get; init; } = true;

        /// <summary>True when the old device hub's list shows this device: the rows a picker drew before.</summary>
        public bool InOldList { get; init; }
    }

    /// <summary>The live entry, or the stored row of a device that is offline or an old client.</summary>
    public async Task<KnownDevice?> Load(string deviceId)
    {
        if (Find(deviceId) is { } live)
            return live;

        return await store.Find(deviceId) switch
        {
            null => null,
            { } row => new(row.Id, row.OwnerId, 0, null, row.LastSeen ?? DateTimeOffset.MinValue)
            {
                Name = row.Name,
                Kind = row.Kind,
                StoredKinds = row.Kinds,
                IsOldClient = !row.SpeaksRealtime,
            },
        };
    }

    /// <summary>The owner's devices whose kinds hold the session kind (all of them without one), online from presence.</summary>
    public async Task<IReadOnlyList<ListedDevice>> For(Guid ownerId, string? sessionKind)
    {
        IReadOnlyList<StoredDevice> rows = await store.OwnedBy(ownerId);
        List<KnownDevice> live;
        lock (_lock)
            live = _devices.Values.Where(device => device.OwnerId == ownerId).ToList();

        // A live device whose row write failed is still listed from memory.
        IEnumerable<ListedDevice> stored = rows.Select(row => Listed(row, Find(row.Id)));
        IEnumerable<ListedDevice> unstored = live.Where(device =>
                device.Hello is not null && rows.All(row => row.Id != device.Id)
            )
            .Select(device => new ListedDevice(
                device.Id,
                device.Hello!.Name!,
                device.Hello.Kind!,
                device.Kinds,
                device.IsOnline,
                device.LastSeen
            )
            {
                Lan = device.Hello.Lan,
            });

        return stored
            .Concat(unstored)
            .Where(device => sessionKind is null || device.Kinds.Contains(sessionKind))
            .ToList();
    }

    private static ListedDevice Listed(StoredDevice row, KnownDevice? live) =>
        live?.Hello switch
        {
            { } hello => new(
                row.Id,
                hello.Name!,
                hello.Kind!,
                live.Kinds,
                live.IsOnline,
                live.LastSeen
            )
            {
                Lan = hello.Lan ?? row.Lan,
            },
            _ => new(row.Id, row.Name, row.Kind, row.Kinds, live?.IsOnline ?? false, row.LastSeen)
            {
                Lan = row.Lan,
            },
        };

    private readonly Dictionary<string, KnownDevice> _devices = [];
    private readonly Lock _lock = new();

    public KnownDevice? Find(string deviceId)
    {
        lock (_lock)
            return _devices.GetValueOrDefault(deviceId);
    }

    /// <summary>The ids of the owner's devices with at least one open /realtime connection.</summary>
    public IReadOnlyList<string> OnlineOf(Guid ownerId)
    {
        lock (_lock)
            return
            [
                .. _devices
                    .Values.Where(device => device.OwnerId == ownerId && device.IsOnline)
                    .Select(device => device.Id),
            ];
    }

    /// <summary>Drops a forgotten device from memory: the list must not show it while its last connection closes.</summary>
    public void Forget(string deviceId)
    {
        lock (_lock)
            _devices.Remove(deviceId);
    }

    /// <summary>True when the device is known and belongs to the caller's account. A guest owns no device here.</summary>
    public bool Owns(RealtimeCaller caller, string deviceId) =>
        caller is { IsGuest: false, UserId: { } userId } && Find(deviceId)?.OwnerId == userId;

    public Task Connected(RealtimeCaller caller)
    {
        if (caller is not { DeviceId: { } deviceId, UserId: { } ownerId })
            return Task.CompletedTask;

        lock (_lock)
        {
            KnownDevice? known = _devices.GetValueOrDefault(deviceId);
            _devices[deviceId] = known switch
            {
                null => new(deviceId, ownerId, 1, null, time.GetUtcNow()),
                _ => known with
                {
                    OwnerId = ownerId,
                    Connections = known.Connections + 1,
                    LastSeen = time.GetUtcNow(),
                },
            };
        }

        return Task.CompletedTask;
    }

    public Task Disconnected(RealtimeCaller caller)
    {
        if (caller.DeviceId is not { } deviceId)
            return Task.CompletedTask;

        KnownDevice? gone;
        lock (_lock)
        {
            if (!_devices.TryGetValue(deviceId, out KnownDevice? known) || known.Connections == 0)
                return Task.CompletedTask;

            KnownDevice left = known with
            {
                Connections = known.Connections - 1,
                LastSeen = time.GetUtcNow(),
            };
            _devices[deviceId] = left;
            gone = left.IsOnline switch
            {
                true => null,
                false => left,
            };
        }

        return gone switch
        {
            null => Task.CompletedTask,
            _ => Offline(gone),
        };
    }

    private async Task Offline(KnownDevice gone)
    {
        await Stored(() => store.Seen(gone.Id, gone.LastSeen), gone.Id);

        if (gone.Hello is { } hello)
            uplink.Changed(
                new(
                    gone.OwnerId,
                    gone.Id,
                    hello.Name!,
                    hello.Kind!,
                    gone.Kinds,
                    hello.Lan,
                    false,
                    gone.LastSeen
                )
            );

        await publisher.ToUser(
            gone.OwnerId,
            DeviceEvents.Offline,
            new DeviceOffline(gone.Id, gone.LastSeen)
        );
    }

    // A failed row write never drops the connection: the device stays known in memory.
    private async Task Stored(Func<Task> write, string deviceId)
    {
        try
        {
            await write();
        }
#pragma warning disable NMS106 // By design: For() still lists the live device from memory.
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not store device {DeviceId}", deviceId);
        }
#pragma warning restore NMS106
    }

    /// <summary>Keeps the hello, writes the device row and tells the owner the device is online.</summary>
    public async Task Describe(RealtimeCaller caller, DeviceHello hello)
    {
        if (caller is not { DeviceId: { } deviceId, UserId: { } ownerId })
            return;

        Keep(deviceId, ownerId, hello);
        await Stored(() => store.Save(ownerId, deviceId, hello, time.GetUtcNow()), deviceId);
        uplink.Changed(
            new(
                ownerId,
                deviceId,
                hello.Name!,
                hello.Kind!,
                hello.Capabilities!.Kinds,
                hello.Lan,
                true,
                time.GetUtcNow()
            )
        );

        DeviceOnline online = new(
            deviceId,
            hello.Name!,
            hello.Kind!,
            hello.Capabilities!.Kinds,
            hello.Lan
        );
        await publisher.ToUser(ownerId, DeviceEvents.Online, online);
    }

    /// <summary>Keeps the device's own state and tells the owner. An unknown device is left alone.</summary>
    public Task State(RealtimeCaller caller, DeviceState state)
    {
        if (caller is not { DeviceId: { } deviceId, UserId: { } ownerId })
            return Task.CompletedTask;

        lock (_lock)
        {
            if (!_devices.TryGetValue(deviceId, out KnownDevice? known))
                return Task.CompletedTask;

            _devices[deviceId] = known with
            {
                Foreground = state.Foreground,
                ScreenOn = state.ScreenOn,
            };
        }

        return publisher.ToUser(
            ownerId,
            DeviceEvents.State,
            new DeviceStateChanged(deviceId, state.Foreground, state.ScreenOn)
        );
    }

    private void Keep(string deviceId, Guid ownerId, DeviceHello hello)
    {
        lock (_lock)
        {
            KnownDevice? known = _devices.GetValueOrDefault(deviceId);
            _devices[deviceId] = known switch
            {
                null => new(deviceId, ownerId, 0, hello, time.GetUtcNow()),
                _ => known with { Hello = hello },
            };
        }
    }
}
