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

using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Users;

namespace NoMercy.Service.Devices;

/// <summary>A user's own device row by its client device id.</summary>
internal sealed class OwnedDevices(IDbContextFactory<MediaContext> contexts)
{
    // Another user's device is not found: the caller learns nothing about its id.
    public async Task<Device?> Find(Guid ownerId, string deviceId)
    {
        await using MediaContext context = await contexts.CreateDbContextAsync();

        return await context
            .Devices.AsNoTracking()
            .FirstOrDefaultAsync(row => row.DeviceId == deviceId && row.OwnerUserId == ownerId);
    }
}
