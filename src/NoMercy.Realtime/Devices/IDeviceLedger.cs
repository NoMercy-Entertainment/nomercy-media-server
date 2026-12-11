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

    /// <summary>The notices of devices dropped while the user was away. A notice is given once.</summary>
    Task<IReadOnlyList<DeviceNotice>> TakeNotices(Guid ownerId);
}

public sealed record ForgottenDevice(string DeviceId);

/// <summary>One dropped device: the name the user knew it by, and why it was dropped.</summary>
public sealed record DeviceNotice(string DeviceName, string Reason);

internal sealed class NoDeviceLedger : IDeviceLedger
{
    public Task<Found<ForgottenDevice>> Forget(Guid ownerId, string deviceId) =>
        Task.FromResult<Found<ForgottenDevice>>(new NotFound());

    public Task<IReadOnlyList<DeviceNotice>> TakeNotices(Guid ownerId) =>
        Task.FromResult<IReadOnlyList<DeviceNotice>>([]);
}
