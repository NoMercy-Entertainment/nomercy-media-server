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
using NoMercy.Database.Models.Users;

namespace NoMercy.Database.Queries.Activity;

public sealed class ActivityQueries(IDbContextFactory<MediaContext> contextFactory)
{
    /// <summary>The newest <paramref name="limit"/> rows the viewer may see, narrowed by the filter.</summary>
    public async Task<List<ActivityFeedRow>> Feed(
        ActivityFeedFilter filter,
        int limit,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await Seen(context.ActivityLogs.AsNoTracking(), filter)
            .OrderByDescending(row => row.Time)
            .ThenByDescending(row => row.Id)
            .Take(limit)
            .Select(row => new ActivityFeedRow(
                row.Id,
                row.Category,
                row.Type,
                row.Time,
                row.Success,
                row.ErrorCode,
                row.Metadata,
                row.UserId,
                row.User!.Name,
                row.DeviceId,
                row.Device!.CustomName ?? row.Device.Name,
                row.Device.Ip
            ))
            .ToListAsync(ct);
    }

    // Privacy: anyone but the owner sees their own rows, whatever user the filter names.
    private static IQueryable<ActivityLog> Seen(
        IQueryable<ActivityLog> rows,
        ActivityFeedFilter filter
    )
    {
        if (!filter.ViewerIsOwner)
            rows = rows.Where(row => row.UserId == filter.ViewerId);
        else if (filter.UserId is { } userId)
            rows = rows.Where(row => row.UserId == userId);

        if (filter.DeviceId is { } deviceId)
            rows = rows.Where(row => row.DeviceId == deviceId);
        if (filter.Category is { } category)
            rows = rows.Where(row => row.Category == category);
        if (filter.ProblemsOnly)
            rows = rows.Where(row => !row.Success);

        return Older(rows, filter.After);
    }

    // Rows can share a time: the id orders them, as in the feed itself.
    private static IQueryable<ActivityLog> Older(
        IQueryable<ActivityLog> rows,
        ActivityCursor? after
    ) =>
        after switch
        {
            null => rows,
            _ => rows.Where(row =>
                row.Time < after.Time || (row.Time == after.Time && row.Id < after.Id)
            ),
        };

    /// <summary>Every user and device by name. Only the owner's page may ask: it names other people.</summary>
    public async Task<ActivityFilterChoices> FilterChoices(CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        List<ActivityUserChoice> users = await context
            .Users.AsNoTracking()
            .Select(user => new ActivityUserChoice(user.Id, user.Name))
            .ToListAsync(ct);

        List<ActivityDeviceChoice> devices = await context
            .Devices.AsNoTracking()
            .Select(device => new ActivityDeviceChoice(
                device.Id,
                device.CustomName ?? device.Name,
                device.OwnerUser != null ? device.OwnerUser.Name : null
            ))
            .ToListAsync(ct);

        return new(
            [.. users.OrderBy(user => user.Name, StringComparer.OrdinalIgnoreCase)],
            [.. devices.OrderBy(device => device.Name, StringComparer.OrdinalIgnoreCase)]
        );
    }
}
