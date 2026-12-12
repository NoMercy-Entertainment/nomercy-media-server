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

using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Hub;
using NoMercy.Realtime;

namespace NoMercy.Service.Realtime;

internal sealed class RealtimePluginHubContexts(
    IPluginHubContextFactory old,
    IRealtimePublisher publisher
) : IPluginHubContextFactory
{
    public IPluginHubContext For(Ulid pluginId) =>
        new RealtimePluginHubContext(old.For(pluginId), pluginId, publisher);
}
