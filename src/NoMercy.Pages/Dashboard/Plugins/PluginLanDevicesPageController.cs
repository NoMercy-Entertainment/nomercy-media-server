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

using Microsoft.AspNetCore.Mvc;
using NoMercy.Authorization;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Problems;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.PluginPages;

public sealed record LanDeviceBody(string? PluginId, string? Name);

/// <summary>The devices on the owner's network that plugins serve. A device is added here and revoked here.</summary>
[Page("pages/dashboard/plugins/lan-devices", Title = "dashboard.plugins.devices")]
public class PluginLanDevicesPageController(IPluginManager plugins, IPluginLanDeviceWrites devices)
    : PluginTablePage<PluginLanDeviceRow, PluginLanDevicesPageController>
{
    public const string Revoke = "revoke";
    public const string AddId = "add-lan-device";
    public const string AddedKey = "dashboard.plugins.device_added";
    private const char Joint = '_';

    protected override string RowPrefix => "device_";

    protected override Change ActionChange => Change.Of<PluginLanDeviceRow>();

    protected override IReadOnlyList<RowAction<PluginLanDeviceRow>> Actions =>
        [
            Manage(
                Revoke,
                "dashboard.plugins.revoke_device",
                (key, _) => Revoked(key),
                device => !device.Revoked
            ),
        ];

    private Task Revoked(string key)
    {
        int joint = key.IndexOf(Joint, StringComparison.Ordinal);
        if (joint < 0)
            throw new ServerError(ProblemCatalogue.Request.Invalid, RowKeys.UnknownRow);

        devices.Remove(RowKeys.UlidOf(key[..joint]), key[(joint + 1)..]).Ensure();

        return Task.CompletedTask;
    }

    private static readonly IReadOnlyList<Column<PluginLanDeviceRow>> Columns =
    [
        new("name", "common.name", ColumnKind.Text, row => row.Name),
        new("plugin", "common.plugin", ColumnKind.Text, row => row.PluginId.ToString()),
        new("created", "common.added", ColumnKind.Time, row => Raw.Time(row.CreatedAt.UtcDateTime)),
        new("revoked", "dashboard.plugins.revoked", ColumnKind.State, row => Raw.Flag(row.Revoked)),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<PluginLanDeviceRow>]
    public Task<NMDataTable?> Devices([FromBody] TableSort? sort) =>
        ActionTableOf(
            MediaPermissionKeys.PluginsManage,
            () =>
                Task.FromResult<IEnumerable<PluginLanDeviceRow>>([
                    .. plugins
                        .GetInstalledPlugins()
                        .SelectMany(plugin => devices.Devices(plugin.Id)),
                ]),
            Columns,
            row => $"{row.PluginId}{Joint}{row.DeviceId}",
            sort,
            ByName,
            Revoke
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    public NMContainer NewDevice() =>
        PluginForms.Form(
            AddId,
            "/pages/dashboard/plugins/lan-devices/add",
            PluginForms.PluginChoice(
                plugins.GetInstalledPlugins().Select(plugin => (plugin.Id, plugin.Name))
            ),
            PluginForms.TextField("name", "dashboard.plugins.device_name", true)
        );

    /// <summary>The address that carries the device's credential is in the answer, once; it is not stored.</summary>
    [HttpPost("add")]
    public async Task<WriteAnswer> Add([FromBody] LanDeviceBody body)
    {
        PluginWrite<PluginLanDeviceAdded> write = devices.Add(
            PluginForms.PluginOf(body.PluginId),
            PluginForms.Needed(body.Name)
        );
        write.Ensure();

        return await Published(new(AddedKey, new { address = write.Value!.Url }));
    }
}
