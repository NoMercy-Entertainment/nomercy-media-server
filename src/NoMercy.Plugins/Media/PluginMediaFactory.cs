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

using Microsoft.Extensions.Logging;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Capabilities;
using NoMercy.PluginSdk.Lan;
using NoMercy.PluginSdk.Network;
using NoMercy.PluginSdk.Quotas;
using NoMercy.Storage;

namespace NoMercy.PluginSdk.Media;

/// <summary>
/// Builds one plugin's media facade.
/// <para>
/// The client it hands the proxy has no timeout, because a live stream never
/// finishes and a fixed one would cut it mid-song. It runs through the same
/// allowlist handler every other plugin request does, so the broker check in
/// the proxy is the second lock on that door rather than the only one.
/// </para>
/// </summary>
public class PluginMediaFactory(
    IPluginManifestSource manifests,
    IPluginCapabilityBroker broker,
    IPluginGrantStore grants,
    PluginMediaTicketMinter minter,
    IPluginCallerAccessor caller,
    IPluginLiveStore live,
    ILoggerFactory loggers,
    PluginQuotaMeter? quotas = null,
    string? pluginsRoot = null,
    IStorage? files = null,
    IPluginLanCallerAccessor? lanCaller = null,
    PluginHostOptions? options = null
) : IPluginMediaFactory
{
    public IPluginMedia CreateFor(Ulid pluginId) =>
        new PluginMedia(pluginId, Build(pluginId), new PluginMediaLive(pluginId, broker, live));

    public IPluginMediaFetcher FetcherFor(Ulid pluginId) => Build(pluginId);

    private PluginMediaProxy Build(Ulid pluginId)
    {
        PluginInfo? info = manifests.Find(pluginId);

        HttpClient http = PluginHttpClientFactory.Create(
            info?.Capabilities,
            () => grants.Granted(pluginId, PluginGrantKind.NetworkHost),
            pluginId,
            info?.Name,
            info?.Version
        );

        http.Timeout = Timeout.InfiniteTimeSpan;

        return new(
            pluginId,
            caller,
            broker,
            minter,
            http,
            loggers.CreateLogger($"NoMercy.Plugins.Media.{pluginId}"),
            quotas,
            // The plugin's own folder, where MintFileAsync serves from. The
            // same folder as context.Storage.Private and DataFolderPath.
            pluginsRoot switch
            {
                null => null,
                _ => Path.Combine(pluginsRoot, "data", pluginId.ToString()),
            },
            files,
            lanCaller,
            options
        );
    }
}
