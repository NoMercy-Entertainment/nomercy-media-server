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

/// <summary>The writes on a user's stored devices that are not a hello: forget one, and read the drop notices.
/// The service side implements it over the device rows.</summary>
public interface IDeviceLedger
{
    /// <summary>Removes the owner's device with this client device id and signs it out.</summary>
    Task<Found<ForgottenDevice>> Forget(Guid ownerId, string deviceId);

    /// <summary>The notices of devices dropped while the user was away. A plain read: they stay until taken.</summary>
    Task<IReadOnlyList<DeviceNotice>> Notices(Guid ownerId);

    /// <summary>Marks the owner's notices with these ids as shown. An id of another user changes nothing.</summary>
    Task Taken(Guid ownerId, IReadOnlyList<string> ids);
}

public sealed record ForgottenDevice(string DeviceId);

/// <summary>One dropped device: the name the user knew it by, and why it was dropped.</summary>
public sealed record DeviceNotice(string Id, string DeviceName, string Reason);

/// <summary>The body of the acknowledge: the ids of the notices the client showed.</summary>
public sealed record TakenNotices(IReadOnlyList<string>? Ids);

internal sealed class NoDeviceLedger : IDeviceLedger
{
    public Task<Found<ForgottenDevice>> Forget(Guid ownerId, string deviceId) =>
        Task.FromResult<Found<ForgottenDevice>>(new NotFound());

    public Task<IReadOnlyList<DeviceNotice>> Notices(Guid ownerId) =>
        Task.FromResult<IReadOnlyList<DeviceNotice>>([]);

    public Task Taken(Guid ownerId, IReadOnlyList<string> ids) => Task.CompletedTask;
}
