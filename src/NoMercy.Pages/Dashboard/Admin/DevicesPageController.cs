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
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Pages.Media;
using NoMercy.Rune;
using DeviceData = NoMercy.Database.Models.Users.Device;

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>Whether a device has an open connection to this server. The server implements it; a page never reaches the sockets.</summary>
public interface IDeviceOnline
{
    bool IsOnline(Ulid deviceId);
}

/// <summary>The devices of this server and the ones the "remove offline" action would remove. Only a caller who manages devices reads them.</summary>
[Authorize(Policy = MediaPermissionKeys.DevicesManage)]
[Tags("Dashboard Devices")]
[Page("pages/dashboard/devices", Title = "nav.devices")]
public class DevicesPageController(AdminQueries queries, IDeviceOnline online, IDeviceWrites writes)
    : ActionTablePage<DeviceRow, DevicesPageController>
{
    public const string RemoveOne = "remove-one";
    public const string RemoveOffline = "remove-offline";
    public const string ClearLogs = "clear-logs";

    private static readonly TableSort ByName = DeviceTable.ByName;

    protected override string RowPrefix => DeviceTable.Prefix;

    protected override Change ActionChange => Change.Of<DeviceData>();

    protected override IReadOnlyList<RowAction<DeviceRow>> Actions =>
        [
            DeviceTable.RemoveOne(RemoveOne, writes),
            new(
                RemoveOffline,
                "dashboard.devices.remove_all_offline",
                MediaPermissionKeys.DevicesManage,
                (_, ct) => writes.RemoveOffline(ct)
            ),
            new(
                ClearLogs,
                "dashboard.devices.clear_activity_logs",
                MediaPermissionKeys.DevicesManage,
                (_, ct) => writes.ClearLogs(ct)
            ),
        ];

    private readonly IReadOnlyList<Column<DeviceRow>> _columns = DeviceTable.Columns(online);

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<DeviceData>]
    public Task<NMDataTable?> Devices([FromBody] TableSort? sort) =>
        DeviceList(async () => await queries.ListedDevices(Aborted), sort, ClearLogs);

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn<DeviceData>]
    [UpdateOn(When.PageLoad)]
    public Task<NMDataTable?> Offline([FromBody] TableSort? sort) =>
        DeviceList(
            async () => (await queries.AllDevices(Aborted)).Where(row => !online.IsOnline(row.Id)),
            sort,
            RemoveOffline
        );

    /// <summary>The device table with the remove action and the one table action of the slot.</summary>
    internal Task<NMDataTable?> DeviceList(
        Func<Task<IEnumerable<DeviceRow>>> rows,
        TableSort? sort,
        string tableAction
    ) =>
        ActionTableOf(
            MediaPermissionKeys.DevicesManage,
            rows,
            _columns,
            row => row.Id,
            sort,
            ByName,
            RemoveOne,
            tableAction
        );
}
