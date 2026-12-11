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

namespace NoMercy.Realtime.Devices;

/// <summary>The stored device rows, so a device is known while it is offline. The service side implements it.</summary>
public interface IDeviceStore
{
    Task Save(Guid ownerId, string deviceId, DeviceHello hello, DateTimeOffset seen);

    Task Seen(string deviceId, DateTimeOffset at);

    Task<StoredDevice?> Find(string deviceId);

    Task<IReadOnlyList<StoredDevice>> OwnedBy(Guid ownerId);

    /// <summary>Every device with an owner, for the report to the account at start.</summary>
    Task<IReadOnlyList<StoredDevice>> All();
}

/// <summary>A stored device. SpeaksRealtime is false for an old client that never sent device.hello.</summary>
public sealed record StoredDevice(
    string Id,
    Guid OwnerId,
    string Name,
    string Kind,
    IReadOnlyList<string> Kinds,
    bool SpeaksRealtime,
    DateTimeOffset? LastSeen
)
{
    public DeviceLan? Lan { get; init; }
}

internal sealed class NoDeviceStore : IDeviceStore
{
    public Task Save(Guid ownerId, string deviceId, DeviceHello hello, DateTimeOffset seen) =>
        Task.CompletedTask;

    public Task Seen(string deviceId, DateTimeOffset at) => Task.CompletedTask;

    public Task<StoredDevice?> Find(string deviceId) => Task.FromResult<StoredDevice?>(null);

    public Task<IReadOnlyList<StoredDevice>> OwnedBy(Guid ownerId) =>
        Task.FromResult<IReadOnlyList<StoredDevice>>([]);

    public Task<IReadOnlyList<StoredDevice>> All() =>
        Task.FromResult<IReadOnlyList<StoredDevice>>([]);
}
