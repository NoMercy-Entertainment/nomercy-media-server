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

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>The writes of the devices table. The server implements them with the code the old devices routes use.</summary>
public interface IDeviceWrites
{
    Task ClearLogs(CancellationToken ct);

    /// <summary>The number of devices removed.</summary>
    Task<int> RemoveOffline(CancellationToken ct);

    /// <summary>False when no such device exists.</summary>
    Task<bool> RemoveOne(Ulid deviceId, CancellationToken ct);
}
