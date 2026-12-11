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

/// <summary>What the old device list tells of a user's devices, read from the same source. The service side implements it.</summary>
public interface IDeviceSigns
{
    Task<IReadOnlyList<DeviceSign>> Of(Guid ownerId);
}

/// <summary>One device as the old list sees it. A Cast device that never ran the app has IsRegisteredClient false.</summary>
public sealed record DeviceSign(string DeviceId, string Fingerprint)
{
    public bool Foreground { get; init; }

    public bool ScreenOn { get; init; }

    /// <summary>Seen on the LAN by Cast.</summary>
    public bool CastReachable { get; init; }

    public bool IsRegisteredClient { get; init; } = true;

    public string Name { get; init; } = string.Empty;

    public DeviceLan? Lan { get; init; }

    public DateTimeOffset? LastSeen { get; init; }
}

internal sealed class NoDeviceSigns : IDeviceSigns
{
    public Task<IReadOnlyList<DeviceSign>> Of(Guid ownerId) =>
        Task.FromResult<IReadOnlyList<DeviceSign>>([]);
}
