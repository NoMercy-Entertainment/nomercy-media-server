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

/// <summary>
/// The user's devices on the nomercy-tv account: this server reports its own rows up and reads the user's
/// devices on every server of that user. The service side implements it; a failed call throws.
/// </summary>
public interface IAccountDevices
{
    DeviceServer ThisServer { get; }

    Task<UplinkReply> Report(
        IReadOnlyList<UplinkDevice> devices,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<DeviceRegistry.ListedDevice>> Of(
        string userToken,
        string? kind,
        CancellationToken cancellationToken = default
    );
}

public sealed record DeviceServer(string Id, string Name, bool Online);

/// <summary>One row of POST server/devices.</summary>
public sealed record UplinkDevice(
    Guid UserId,
    string DeviceId,
    string Name,
    string Kind,
    IReadOnlyList<string> Kinds,
    DeviceLan? Lan,
    bool Online,
    DateTimeOffset? LastSeen
);

public sealed record UplinkReply(int Accepted, IReadOnlyList<RefusedDevice> Refused);

public sealed record RefusedDevice(string DeviceId, string Reason);

internal sealed class NoAccountDevices : IAccountDevices
{
    public DeviceServer ThisServer { get; } = new(string.Empty, string.Empty, true);

    public Task<UplinkReply> Report(
        IReadOnlyList<UplinkDevice> devices,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(new UplinkReply(devices.Count, []));

    public Task<IReadOnlyList<DeviceRegistry.ListedDevice>> Of(
        string userToken,
        string? kind,
        CancellationToken cancellationToken = default
    ) => Task.FromResult<IReadOnlyList<DeviceRegistry.ListedDevice>>([]);
}
