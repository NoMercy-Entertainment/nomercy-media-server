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

using System.Numerics;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Quotas;

namespace NoMercy.Api.DashboardWrites;

/// <summary>What one plugin is allowed on this server: the owner's change, shared by the old route and the page.</summary>
public class PluginQuotaWrites(IPluginManager pluginManager, PluginQuotaStore quotas)
    : IPluginQuotaWrites
{
    public PluginWrite Set(Ulid pluginId, PluginQuotaInput input)
    {
        if (pluginManager.GetPluginInfo(pluginId) is null)
            return PluginWrite.NotFound("Plugin not found");

        quotas.Save(
            pluginId,
            new(
                Allowance(input.CpuPercent, double.MaxValue),
                Allowance(input.MemoryBytes, long.MaxValue),
                Allowance(input.DiskBytes, long.MaxValue),
                Allowance(input.UploadBytesPerSecond, long.MaxValue)
            )
        );

        return PluginWrite.Done("Quota saved");
    }

    /// <summary>
    /// Nothing and below is the owner turning a ceiling off. Expressed as one
    /// rule rather than four, because a page that lets an owner clear a field
    /// must mean the same thing in every field.
    /// </summary>
    private static T Allowance<T>(T asked, T unlimited)
        where T : INumber<T> =>
        (asked <= T.Zero) switch
        {
            true => unlimited,
            false => asked,
        };
}
