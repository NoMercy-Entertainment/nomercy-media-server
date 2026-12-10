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

using NoMercy.Realtime.Callers;

namespace NoMercy.Realtime.Devices;

/// <summary>
/// The devices this server has seen since it started: owner, open connections and the last hello.
/// Online means at least one open connection; the owner hears device.online and device.offline.
/// </summary>
public sealed class DeviceRegistry(IRealtimePublisher publisher, TimeProvider time)
{
    public sealed record KnownDevice(string Id, Guid OwnerId, int Connections, DeviceHello? Hello, DateTimeOffset LastSeen)
    {
        public bool IsOnline => Connections > 0;
    }

    private readonly Dictionary<string, KnownDevice> _devices = [];
    private readonly Lock _lock = new();

    public KnownDevice? Find(string deviceId)
    {
        lock (_lock)
            return _devices.GetValueOrDefault(deviceId);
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
                _ => known with { OwnerId = ownerId, Connections = known.Connections + 1, LastSeen = time.GetUtcNow() },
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

            KnownDevice left = known with { Connections = known.Connections - 1, LastSeen = time.GetUtcNow() };
            _devices[deviceId] = left;
            gone = left.IsOnline ? null : left;
        }

        return gone switch
        {
            null => Task.CompletedTask,
            _ => publisher.ToUser(gone.OwnerId, DeviceEvents.Offline, new DeviceOffline(gone.Id, gone.LastSeen)),
        };
    }

    /// <summary>Keeps the hello (in memory until the typed device columns exist) and tells the owner the device is online.</summary>
    public Task Describe(RealtimeCaller caller, DeviceHello hello)
    {
        if (caller is not { DeviceId: { } deviceId, UserId: { } ownerId })
            return Task.CompletedTask;

        lock (_lock)
        {
            KnownDevice? known = _devices.GetValueOrDefault(deviceId);
            _devices[deviceId] = known switch
            {
                null => new(deviceId, ownerId, 0, hello, time.GetUtcNow()),
                _ => known with { Hello = hello },
            };
        }

        DeviceOnline online = new(deviceId, hello.Name!, hello.Kind!, hello.Capabilities!.Kinds, hello.Lan);
        return publisher.ToUser(ownerId, DeviceEvents.Online, online);
    }
}
