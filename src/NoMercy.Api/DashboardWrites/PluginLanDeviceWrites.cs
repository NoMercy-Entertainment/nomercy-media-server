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

using NoMercy.Pages.Dashboard.Actions;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Lan;

namespace NoMercy.Api.DashboardWrites;

/// <summary>The devices on the owner's network that a plugin serves: add and revoke, shared by the old route and the page.</summary>
public class PluginLanDeviceWrites(
    IPluginManager plugins,
    IPluginLanDeviceStore store,
    PluginLanDeviceMinter minter
) : IPluginLanDeviceWrites
{
    public IReadOnlyList<PluginLanDeviceRow> Devices(Ulid pluginId) =>
        [
            .. store
                .For(pluginId)
                .Select(device => new PluginLanDeviceRow(
                    pluginId,
                    device.DeviceId,
                    device.Name,
                    device.CreatedAt,
                    device.Revoked
                )),
        ];

    public PluginWrite<PluginLanDeviceAdded> Add(Ulid pluginId, string? name)
    {
        if (plugins.GetPluginInfo(pluginId) is null)
            return Refused(PluginWrite.NotFound("Plugin not found"));

        if (string.IsNullOrWhiteSpace(name))
            return Refused(
                PluginWrite.Invalid(
                    "A device needs a name, so you know which one you are revoking later"
                )
            );

        // The only time the credential exists outside the device: the store
        // keeps a hash, so this answer is the owner's one chance to copy it.
        PluginLanDeviceMinted device = minter.Mint(pluginId, name.Trim());

        return new(
            PluginWriteStatus.Done,
            "Device added",
            new(
                device.DeviceId,
                device.Name,
                device.Credential,
                $"/api/v1/plugins/{pluginId}/lan/{device.DeviceId}/{device.Credential}"
            )
        );
    }

    public PluginWrite Remove(Ulid pluginId, string deviceId)
    {
        if (store.Find(pluginId, deviceId) is null)
            return PluginWrite.NotFound("This plugin has no such device");

        // Through the minter rather than the store, so a stream the device
        // still has open is cut now rather than when it ends.
        minter.Revoke(pluginId, deviceId);

        return PluginWrite.Done("The device can no longer reach this plugin");
    }

    private static PluginWrite<PluginLanDeviceAdded> Refused(PluginWrite refusal) =>
        new(refusal.Status, refusal.Message, null);
}
