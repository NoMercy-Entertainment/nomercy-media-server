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

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NoMercy.Api.Components;
using NoMercy.Api.Controllers.V1.Media;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Activity;
using NoMercy.Queue.MediaServer.Jobs;
using NoMercy.Rune;

namespace NoMercy.Api.Controllers.V1.Dashboard;

/// <summary>
/// Who watches or listens to what, live. The owner sees every row and may filter by user,
/// device and category; anyone else sees only their own rows (ActivityQueries enforces it).
/// </summary>
[Tags("Dashboard Activity")]
[Page("pages/dashboard/activity", Title = "Activity")]
public class ActivityPageController(ActivityQueries queries, ActivityLogSettings settings)
    : MediaPage
{
    [Slot]
    [UpdateOn(When.PageLoad), UpdateOn<ActivityLog>]
    public async Task<IEnumerable<NMActivityItem>> Feed([FromBody] ActivityFeedRequest? filter)
    {
        List<ActivityFeedRow> rows = await queries.Feed(
            new(
                ClientInfo.Account.UserId(),
                ClientInfo.Account.Can(MediaPermission.Owner),
                filter?.UserId,
                filter?.DeviceId,
                filter?.Category
            ),
            settings.FeedSize,
            Aborted
        );

        return rows.Select(NMActivityItem.From);
    }

    /// <summary>The owner's user, device and category filters; nobody else gets any, as they name other people.</summary>
    [Slot]
    [UpdateOn(When.PageLoad)]
    public async Task<IEnumerable<NMActivityFilter>> Filters([FromBody] ActivityFeedRequest? filter)
    {
        if (!ClientInfo.Account.Can(MediaPermission.Owner))
            return [];

        ActivityFilterChoices choices = await queries.FilterChoices(Aborted);

        NMActivityFilter[] filters =
        [
            NMActivityFilter.For(
                ActivityFeedRequest.UserField,
                [
                    .. choices.Users.Select(user => new ActivityFilterOption(
                        user.Id.ToString(),
                        user.Name
                    )),
                ],
                filter?.UserId?.ToString()
            ),
            NMActivityFilter.For(
                ActivityFeedRequest.DeviceField,
                [
                    .. choices.Devices.Select(device => new ActivityFilterOption(
                        device.Id.ToString(),
                        device.Name
                    )),
                ],
                filter?.DeviceId?.ToString()
            ),
            NMActivityFilter.For(
                ActivityFeedRequest.CategoryField,
                [
                    .. Enum.GetValues<ActivityCategory>()
                        .Select(category => new ActivityFilterOption(
                            category.ToString(),
                            category.ToString()
                        )),
                ],
                filter?.Category?.ToString()
            ),
        ];

        // A choice asks the feed slot again with { name: value } over what the feed was asked with.
        return filters.Select(choice =>
            choice.Asking(UiActions.Ask<ActivityPageController>(choice.Name, nameof(Feed)))
        );
    }
}
