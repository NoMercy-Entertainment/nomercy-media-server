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
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Pages.Drawers;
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
    // A page draws its slots in this order: the note about the list, its filters, then the list.

    /// <summary>The button that opens the side panel about this list; quiet, as the list is the page's task.</summary>
    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    public NMButton AboutButton() =>
        new NMButton()
            .WithLabel(AboutLabel)
            .WithVariant(ButtonVariant.Secondary)
            .WithOn(
                Triggers.Press,
                DrawerActions.Open(
                    DrawerActions.IdOf<ActivityPageController>(nameof(About), AboutName)
                )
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
                DeviceOptions(choices.Devices),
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

    // A name two devices share gets its owner; still the same, the devices are numbered by id.
    private static IEnumerable<ActivityFilterOption> DeviceOptions(
        IReadOnlyList<ActivityDeviceChoice> devices
    ) =>
        devices
            .GroupBy(device => device.Name, StringComparer.OrdinalIgnoreCase)
            .SelectMany(sameName =>
                sameName.Count() switch
                {
                    1 => sameName.Select(device => DeviceOption(device, device.Name)),
                    _ => Numbered(sameName.GroupBy(OwnedName)),
                }
            );

    private static string OwnedName(ActivityDeviceChoice device) =>
        device.Owner switch
        {
            null => device.Name,
            { } owner => $"{device.Name} · {owner}",
        };

    private static IEnumerable<ActivityFilterOption> Numbered(
        IEnumerable<IGrouping<string, ActivityDeviceChoice>> labels
    ) =>
        labels.SelectMany(label =>
            label.Count() switch
            {
                1 => label.Select(device => DeviceOption(device, label.Key)),
                _ => label
                    .OrderBy(device => device.Id)
                    .Select((device, at) => DeviceOption(device, $"{label.Key} · {at + 1}")),
            }
        );

    private static ActivityFilterOption DeviceOption(ActivityDeviceChoice device, string label) =>
        new(device.Id.ToString(), label);

    // The kit line has no tablet case yet: a tablet keeps the app's own activity list.
    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<ActivityLog>]
    public Task<IEnumerable<NMActivityItem>> Feed([FromBody] ActivityFeedRequest? filter) =>
        feed.Read(ClientInfo.Account, filter, Aborted);

    /// <summary>A side panel that says whose rows this list shows, which differs for the owner and a moderator.</summary>
    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    public NMDrawer About() =>
        new NMDrawer()
            .WithId(AboutName)
            .WithTitle(AboutLabel)
            .WithBodyText(AboutBody(ClientInfo.Account.Can(MediaPermissionKeys.ServerWorkload)))
            .WithPosition(DrawerPosition.Right)
            .WithSize(DrawerSize.Sm);

    public const string AboutName = "about";
    public const string AboutLabel = "About this list";
    public const string OwnerAbout =
        "You see the activity of every user and device on this server.";
    public const string ModeratorAbout =
        "You see your own activity. Only the owner sees other people.";

    private static Text AboutBody(bool isOwner) =>
        isOwner switch
        {
            true => new Text(OwnerAbout),
            false => new Text(ModeratorAbout),
        };

    private static NMActivityFilter Filter(
        string name,
        IEnumerable<ActivityFilterOption> options,
        string? selected
    ) => TableFilter.Of<ActivityPageController>(name, nameof(Feed), options, selected);
}

/// <summary>One choice of an activity filter: the value it sends and the label it shows.</summary>
public sealed record ActivityFilterOption(string Value, string Label);
