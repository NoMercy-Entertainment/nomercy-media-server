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
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Pages.Media.Activity;
using NoMercy.Rune;
using DeviceData = NoMercy.Database.Models.Users.Device;

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>One device of this server and what it did. Only a caller who manages devices reads it.</summary>
[Authorize(Policy = MediaPermissionKeys.DevicesManage)]
[Tags("Dashboard Devices")]
[Page("pages/dashboard/devices/{deviceId}", Title = "Device")]
public class DeviceDetailPageController(
    AdminDetailQueries queries,
    ActivityFeedReader feed,
    IDeviceOnline online,
    IDeviceWrites writes
) : ActionTablePage<DeviceRow, DeviceDetailPageController>
{
    public const string Remove = "remove";

    protected override IReadOnlyList<RowAction<DeviceRow>> Actions =>
        [DeviceTable.RemoveOne(Remove, writes)];

    protected override string RowPrefix => DeviceTable.Prefix;

    protected override Change ActionChange { get; } = Change.Of<DeviceData>();

    [Slot]
    [UpdateOn(When.PageLoad), UpdateOn<DeviceData>]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    public Task<NMDataTable?> Device(Ulid deviceId) =>
        OnRoute(deviceId).ActionTableOf(
            MediaPermissionKeys.DevicesManage,
            () => OneOf(deviceId),
            DeviceTable.Columns(online),
            row => row.Id,
            null,
            DeviceTable.ByName,
            Remove
        );

    private async Task<IEnumerable<DeviceRow>> OneOf(Ulid deviceId) =>
        await queries.Device(deviceId, Aborted) switch
        {
            { } row => [row],
            _ => [],
        };

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<ActivityLog>]
    public async Task<IEnumerable<NMActivityItem>> Activity(Ulid deviceId) =>
        await (
            ClientInfo.Account.Can(MediaPermissionKeys.DevicesManage) switch
            {
                true => feed.Read(ClientInfo.Account, new() { DeviceId = deviceId }, Aborted),
                false => Task.FromResult<IEnumerable<NMActivityItem>>([]),
            }
        );
}
