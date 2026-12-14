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

using System.Globalization;
using NoMercy.Authorization;
using NoMercy.Database.Queries.Activity;
using NoMercy.Kit.Own;
using NoMercy.Rune;
using NoMercy.Queue.MediaServer.Jobs;

namespace NoMercy.Pages.Media.Activity;

/// <summary>The activity feed both activity pages answer with: the rows a viewer may see, as kit items.</summary>
public sealed class ActivityFeedReader(ActivityQueries queries, ActivityLogSettings settings)
{
    /// <summary>The feed the account may see: the owner every row, anyone else their own.</summary>
    public Task<IEnumerable<NMActivityItem>> Read(
        Account account,
        ActivityFeedRequest? filter,
        CancellationToken ct
    ) =>
        Read(
            account.UserId(),
            account.Can(MediaPermissionKeys.ServerWorkload),
            filter,
            ct
        );

    /// <summary>With <paramref name="viewerIsOwner"/> every user's rows, else only the viewer's own.</summary>
    public async Task<IEnumerable<NMActivityItem>> Read(
        Guid viewerId,
        bool viewerIsOwner,
        ActivityFeedRequest? filter,
        CancellationToken ct
    )
    {
        List<ActivityFeedRow> rows = await queries.Feed(
            new(viewerId, viewerIsOwner, filter?.UserId, filter?.DeviceId, filter?.Category),
            settings.FeedSize,
            ct
        );

        return rows.Select(Item);
    }

    // The time goes out as ISO 8601 in UTC, as the log stores it; the app writes it for the viewer.
    private static NMActivityItem Item(ActivityFeedRow row)
    {
        NMActivityItem item = new NMActivityItem()
            .WithId($"activity_{row.Id}")
            .WithCategory(row.Category.ToString())
            .WithKind(row.Type)
            .WithTime(
                DateTime
                    .SpecifyKind(row.Time, DateTimeKind.Utc)
                    .ToString("O", CultureInfo.InvariantCulture)
            )
            .WithSuccess(row.Success);

        if (row.ErrorCode is not null)
            item = item.WithErrorCode(row.ErrorCode);
        if (row.UserName is not null)
            item = item.WithUserName(row.UserName);
        if (row.DeviceName is not null)
            item = item.WithDeviceName(row.DeviceName);
        if (row.Metadata is not null)
            item = item.WithDetails(row.Metadata);

        return item;
    }
}
