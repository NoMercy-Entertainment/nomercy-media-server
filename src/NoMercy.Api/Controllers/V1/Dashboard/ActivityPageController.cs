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
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NoMercy.Api.Controllers.V1.Media;
using NoMercy.Authorization;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Activity;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media;
using NoMercy.Queue.MediaServer.Jobs;
using NoMercy.Rune;

namespace NoMercy.Api.Controllers.V1.Dashboard;

/// <summary>Who watches or listens to what, live. Only the owner and moderators reach the page,
/// as on the old dashboard list. The owner sees every row; a moderator sees their own rows.</summary>
[Authorize(Policy = "Moderator")]
[Tags("Dashboard Activity")]
[Page("pages/dashboard/activity", Title = "Activity")]
public class ActivityPageController(ActivityQueries queries, ActivityLogSettings settings)
    : MediaPage
{
    // The kit line has no tablet case yet: a tablet keeps the app's own activity list.
    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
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

        return rows.Select(Item);
    }

    /// <summary>The owner's user, device and category filters; nobody else gets any, as they name other people.</summary>
    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public async Task<IEnumerable<NMActivityFilter>> Filters([FromBody] ActivityFeedRequest? filter)
    {
        if (!ClientInfo.Account.Can(MediaPermission.Owner))
            return [];

        ActivityFilterChoices choices = await queries.FilterChoices(Aborted);

        return
        [
            Filter(
                ActivityFeedRequest.UserField,
                choices.Users.Select(user => new ActivityFilterOption(
                    user.Id.ToString(),
                    user.Name
                )),
                filter?.UserId?.ToString()
            ),
            Filter(
                ActivityFeedRequest.DeviceField,
                choices.Devices.Select(device => new ActivityFilterOption(
                    device.Id.ToString(),
                    device.Name
                )),
                filter?.DeviceId?.ToString()
            ),
            Filter(
                ActivityFeedRequest.CategoryField,
                Enum.GetNames<ActivityCategory>()
                    .Select(category => new ActivityFilterOption(category, category)),
                filter?.Category?.ToString()
            ),
        ];
    }

    // A choice asks the feed slot again with { name: value } over what the feed was asked with.
    private static NMActivityFilter Filter(
        string name,
        IEnumerable<ActivityFilterOption> options,
        string? selected
    )
    {
        NMActivityFilter filter = new NMActivityFilter()
            .WithId(name)
            .WithName(name)
            .WithOptions(options.ToList())
            .WithAction(UiActions.Ask<ActivityPageController>(name, nameof(Feed)).Action);

        if (selected is not null)
            filter = filter.WithSelected(selected);

        return filter;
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

/// <summary>One choice of an activity filter: the value it sends and the label it shows.</summary>
public sealed record ActivityFilterOption(string Value, string Label);
