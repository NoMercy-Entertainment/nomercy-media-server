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
using NoMercy.Authorization;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Pages.Media.Activity;
using NoMercy.Rune;
using DeviceData = NoMercy.Database.Models.Users.Device;

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>
/// What one device did, found by the id the client announced itself with (the id of a notification's device).
/// Only a caller who manages devices reads it.
/// </summary>
[Authorize(Policy = MediaPermissionKeys.DevicesManage)]
[Tags("Dashboard Notifications")]
[Page("pages/dashboard/notifications/{id}", Title = "dashboard.notifications.device")]
public class NotificationDevicePageController(
    AdminDetailQueries queries,
    ActivityFeedReader feed,
    IDeviceOnline online
) : DashboardPage
{
    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<DeviceData>]
    public Task<NMDataTable?> Device(string id) =>
        TableOf(
            MediaPermissionKeys.DevicesManage,
            async () =>
                await Found(id) switch
                {
                    { } row => [row],
                    _ => [],
                },
            DeviceTable.Columns(online),
            row => DeviceTable.Prefix + row.Id,
            null,
            DeviceTable.ByName
        );

    [Slot]
    [UpdateOn<ActivityLog>]
    [UpdateOn(When.PageLoad)]
    [ShowFor(Screen.Tv, Screen.Phone, Screen.Desktop)]
    public async Task<IEnumerable<NMActivityItem>> Activity(string id)
    {
        DeviceRow? row = await Found(id);

        if (row is null || !ClientInfo.Account.Can(MediaPermissionKeys.DevicesManage))
            return [];

        return await feed.Read(ClientInfo.Account, new() { DeviceId = row.Id }, Aborted);
    }

    private Task<DeviceRow?> Found(string clientId) => queries.DeviceByClientId(clientId, Aborted);
}
