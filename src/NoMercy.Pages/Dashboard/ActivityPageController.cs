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

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NoMercy.Authorization;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Activity;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media;
using NoMercy.Pages.Media.Activity;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard;

/// <summary>Who watches or listens to what, live. Only the owner and moderators reach the page,
/// as on the old dashboard list. The owner sees every row; a moderator sees their own rows.</summary>
[Authorize(Policy = MediaPermissionKeys.ActivityRead)]
[Tags("Dashboard Activity")]
[Page("pages/dashboard/activity", Title = "Activity")]
public class ActivityPageController(ActivityFeedReader feed, ActivityQueries queries) : MediaPage
{
    // The kit line has no tablet case yet: a tablet keeps the app's own activity list.
    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<ActivityLog>]
    public Task<IEnumerable<NMActivityItem>> Feed([FromBody] ActivityFeedRequest? filter) =>
        feed.Read(
            ClientInfo.Account.UserId(),
            ClientInfo.Account.Can(MediaPermissionKeys.ServerWorkload),
            filter,
            Aborted
        );

    /// <summary>The owner's user, device and category filters; nobody else gets any, as they name other people.</summary>
    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public async Task<IEnumerable<NMActivityFilter>> Filters([FromBody] ActivityFeedRequest? filter)
    {
        if (!ClientInfo.Account.Can(MediaPermissionKeys.ServerWorkload))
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
}

/// <summary>One choice of an activity filter: the value it sends and the label it shows.</summary>
public sealed record ActivityFilterOption(string Value, string Label);
