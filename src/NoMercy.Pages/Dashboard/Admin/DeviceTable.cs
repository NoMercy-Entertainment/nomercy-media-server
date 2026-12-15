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

using NoMercy.Authorization;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Tables;

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>The columns and the remove action of every table that lists devices.</summary>
public static class DeviceTable
{
    public const string Prefix = "device_";

    public static readonly TableSort ByName = new() { Key = "name", Descending = false };

    public static RowAction<DeviceRow> RemoveOne(string key, IDeviceWrites writes) =>
        new(key, "Remove device", MediaPermissionKeys.DevicesManage, async (id, ct) =>
            RowKeys.Found(await writes.RemoveOne(RowKeys.UlidOf(id), ct), "Device not found")
        );

    public static IReadOnlyList<Column<DeviceRow>> Columns(IDeviceOnline online) =>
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
}
