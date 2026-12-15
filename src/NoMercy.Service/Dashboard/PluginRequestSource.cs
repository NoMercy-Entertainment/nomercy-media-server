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

using NoMercy.Pages.Dashboard.Admin;
using NoMercy.PluginSdk.Capabilities;

namespace NoMercy.Service.Dashboard;

public sealed class PluginRequestSource(IPluginGrantStore grants) : IPluginRequestSource
{
    public IReadOnlyList<PluginRequestRow> For(Ulid pluginId) =>
        grants
            .PendingRequests()
            .Where(request => request.PluginId == pluginId)
            .Select(request => new PluginRequestRow(request.Kind, request.Value, request.Reason))
            .ToList();
}
