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

using NoMercy.Events;
using NoMercy.Events.Plugins;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Capabilities;

namespace NoMercy.PluginSdk;

/// <summary>
/// One plugin's view of the grant store.
/// <para>
/// The plugin id is bound here rather than passed by the caller, so a plugin
/// cannot read or request against another plugin's id by supplying one.
/// </para>
/// </summary>
public class PluginGrants(Ulid pluginId, IPluginGrantStore store, IEventBus? events = null)
    : IPluginGrants
{
    private const int MaxReasonLength = 500;

    private readonly IEventBus? _events = events;

    public Task<bool> HasAsync(string kind, string value, CancellationToken ct = default) =>
        Task.FromResult(store.Holds(pluginId, kind, value));

    public Task<IReadOnlyList<string>> GetAsync(string kind, CancellationToken ct = default) =>
        Task.FromResult(store.Granted(pluginId, kind));

    public async Task RequestAsync(
        string kind,
        string value,
        string reason,
        CancellationToken ct = default
    )
    {
        if (
            string.IsNullOrWhiteSpace(kind)
            || string.IsNullOrWhiteSpace(value)
            || !PluginGrantDeclarations.CanBeGranted(kind, value)
        )
            return;

        // The reason is shown to the owner, so it is plugin-authored text on a
        // trusted surface. Bounded here; escaped where it is rendered.
        string trimmed = (reason.Length > MaxReasonLength) switch
        {
            true => reason[..MaxReasonLength],
            false => reason,
        };

        bool known =
            store.Holds(pluginId, kind, value)
            || store
                .PendingRequests()
                .Any(request =>
                    request.PluginId == pluginId
                    && string.Equals(request.Kind, kind, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(request.Value, value, StringComparison.OrdinalIgnoreCase)
                );

        store.Request(pluginId, kind, value, trimmed);

        if (!known && _events is not null)
            await _events.PublishAsync(
                new PluginGrantRequestedEvent
                {
                    PluginId = pluginId.ToString(),
                    Kind = kind,
                    Value = value,
                },
                ct
            );
    }
}
