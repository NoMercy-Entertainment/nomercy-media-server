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
[Page("pages/dashboard/devices", Title = "Devices")]
public class DevicesPageController(AdminQueries queries, IDeviceOnline online, IDeviceWrites writes)
    : ActionTablePage<DeviceRow, DevicesPageController>
{
    public const string RemoveOne = "remove-one";
    public const string RemoveOffline = "remove-offline";
    public const string ClearLogs = "clear-logs";

    private static readonly TableSort ByName = new() { Key = "name", Descending = false };

    protected override string RowPrefix => "device_";

    protected override Change ActionChange => Change.Of<DeviceData>();

    protected override IReadOnlyList<RowAction<DeviceRow>> Actions =>
        [
            new(RemoveOne, "Remove device", MediaPermissionKeys.DevicesManage, async (key, ct) =>
                RowKeys.Found(await writes.RemoveOne(RowKeys.UlidOf(key), ct), "Device not found")
            ),
            new(
                RemoveOffline,
                "Remove all offline devices",
                MediaPermissionKeys.DevicesManage,
                (_, ct) => writes.RemoveOffline(ct)
            ),
            new(ClearLogs, "Clear activity logs", MediaPermissionKeys.DevicesManage, (_, ct) =>
                writes.ClearLogs(ct)
            ),
        ];

    private readonly IReadOnlyList<Column<DeviceRow>> _columns =
    [
        new("name", "Name", ColumnKind.Text, row => row.CustomName ?? row.Name),
        new("type", "Type", ColumnKind.Text, row => row.Type),
        new("os", "OS", ColumnKind.Text, row => row.Os),
        new("browser", "Browser", ColumnKind.Text, row => row.Browser),
        new("version", "Version", ColumnKind.Text, row => row.Version),
        new("ip", "IP", ColumnKind.Text, row => row.Ip),
        new("online", "Online", ColumnKind.State, row => Raw.Flag(online.IsOnline(row.Id))),
        new("created_at", "Added", ColumnKind.Time, row => Raw.Time(row.CreatedAt)),
        new("activity", "Activity", ColumnKind.Number, row => Raw.Number(row.ActivityCount)),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<DeviceData>]
    public Task<NMDataTable?> Devices([FromBody] TableSort? sort) =>
        ActionTableOf(
            MediaPermissionKeys.DevicesManage,
            async () => await queries.ListedDevices(Aborted),
            _columns,
            row => row.Id,
            sort,
            ByName,
            RemoveOne,
            ClearLogs
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<DeviceData>]
    public Task<NMDataTable?> Offline([FromBody] TableSort? sort) =>
        ActionTableOf(
            MediaPermissionKeys.DevicesManage,
            async () => (await queries.AllDevices(Aborted)).Where(row => !online.IsOnline(row.Id)),
            _columns,
            row => row.Id,
            sort,
            ByName,
            RemoveOne,
            RemoveOffline
        );
}
