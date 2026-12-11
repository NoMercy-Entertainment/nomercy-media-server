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
using Microsoft.Extensions.DependencyInjection;
using NoMercy.Api.WebSockets;
using NoMercy.Database;
using NoMercy.Realtime;
using NoMercy.Realtime.Devices;

namespace NoMercy.Service.Devices;

/// <summary>A change of a user's device list goes to /realtime too, right after the old device hub sent its own.
/// A forget, a drop, a rename and a scan all pass the one broadcast of the bus registry.</summary>
internal sealed class RealtimeDeviceListChanges(
    IServiceProvider services,
    IDbContextFactory<MediaContext> contexts
)
{
    /// <summary>The bus registry, built as before, with this class told after each list broadcast.</summary>
    public static DeviceBusRegistry Watched(IServiceProvider services)
    {
        DeviceBusRegistry registry = ActivatorUtilities.CreateInstance<DeviceBusRegistry>(services);
        registry.AfterListChange = services.GetRequiredService<RealtimeDeviceListChanges>().Tell;

        return registry;
    }

    public async Task Tell(Guid ownerId)
    {
        // Read late: the publisher needs the hub, and the hub is built after this registry.
        IRealtimePublisher realtime = services.GetRequiredService<IRealtimePublisher>();
        await realtime.ToUser(ownerId, DeviceEvents.ListChanged, null);

        if (await HasNotices(ownerId))
            await realtime.ToUser(ownerId, DeviceEvents.NoticesPending, null);
    }

    private async Task<bool> HasNotices(Guid userId)
    {
        await using MediaContext context = await contexts.CreateDbContextAsync();

        return await context.DeviceDropNotices.AnyAsync(notice =>
            notice.UserId == userId && !notice.Acknowledged
        );
    }
}
