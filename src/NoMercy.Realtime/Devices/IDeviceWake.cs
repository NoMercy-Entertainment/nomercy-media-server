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

using NoMercy.NmSystem.Unions;

namespace NoMercy.Realtime.Devices;

/// <summary>Wakes a user's device so a session can move to it. The service side implements it.</summary>
public interface IDeviceWake
{
    /// <summary>Wakes the owner's device with this client device id for a music or a video session.</summary>
    Task<Found<DeviceWoken>> Wake(Guid ownerId, string deviceId, string kind, string? bearer);
}

/// <summary>The answer of a wake: was a wake sent, or was there no way to reach the device.</summary>
public sealed record DeviceWoken(string Status)
{
    public const string Sent = "wake_sent";
    public const string NoRoute = "no_route";

    public static DeviceWoken Of(bool sent) =>
        sent switch
        {
            true => new(Sent),
            false => new(NoRoute),
        };
}

/// <summary>The session kinds a device can be woken for.</summary>
public static class WakeKinds
{
    public const string Music = "music";
    public const string Video = "video";

    public static bool Holds(string? kind) => kind is Music or Video;
}

internal sealed class NoDeviceWake : IDeviceWake
{
    public Task<Found<DeviceWoken>> Wake(
        Guid ownerId,
        string deviceId,
        string kind,
        string? bearer
    ) => Task.FromResult<Found<DeviceWoken>>(new NotFound());
}
