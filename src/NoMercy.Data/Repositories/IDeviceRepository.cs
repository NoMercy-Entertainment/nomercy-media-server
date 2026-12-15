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

using NoMercy.Database.Models.Users;

namespace NoMercy.Data.Repositories;

public interface IDeviceRepository
{
    Task<List<Device>> GetDevices();

    /// <summary>Every row except retired earlier identities: the same set the device picker lists.</summary>
    Task<List<Device>> GetListedDevices();

    Task AddDeviceAsync(Device device);

    Task DeleteDeviceAsync(Device device);

    /// <summary>Records that the owner forgot this device, so it cannot register again until a fresh sign-in.</summary>
    Task RevokeDeviceAsync(Device device, string? sessionId = null);

    Task<Device?> GetOwnerDeviceAsync(Ulid deviceId, Guid ownerUserId);

    Task<List<Device>> GetOwnerDevicesAsync(Guid ownerUserId);

    Task DeleteDeviceWithLogsAsync(Ulid deviceId);

    Task DeleteActivityLogsByOwnerAsync(Guid ownerUserId);

    Task<Device?> GetByIdAsync(Ulid deviceId);

    Task<List<Device>> GetAllAsync();

    Task DeleteAllActivityLogsAsync();

    /// <summary>
    /// The device a user owns with this id and type, or null: by client device id first,
    /// then by row id when the id parses as a Ulid, each time only among that owner's
    /// devices of that type. A device of another owner or type is never returned.
    /// </summary>
    Task<Device?> GetOwnedDeviceAsync(string deviceId, Guid ownerUserId, string type);

    /// <summary>The device registered under a client device id, whoever owns it.</summary>
    Task<Device?> GetByClientDeviceIdAsync(string deviceId);

    /// <summary>
    /// The device with this client device id, or, when none has it and the id parses as a
    /// Ulid, the device with that row id, whoever owns it. The device hub lists devices by
    /// row id, while older callers send the client device id.
    /// </summary>
    Task<Device?> GetByClientOrRowIdAsync(string deviceId);

    // Sets the name a person gave the device; null clears it back to the device's own name.
    Task RenameDeviceAsync(Ulid deviceId, string? customName);
}
