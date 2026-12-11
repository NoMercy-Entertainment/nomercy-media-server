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
using NoMercy.Database.Models.Users;
using NoMercy.Events;
using NoMercy.Events.Library;
using NoMercy.Events.Media;
using NoMercy.Events.Plugins;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Capabilities;

namespace NoMercy.Api.EventHandlers;

/// <summary>
/// A new runtime request reaches open dashboards at once and tells the owner
/// once; the store only raises the event for a request it did not hold yet.
/// </summary>
public class PluginGrantRequestEventHandler : EventSubscriber
{
    private readonly IEventBus _eventBus;
    private readonly IUserCache _userCache;
    private readonly IPluginManifestSource _manifests;

    public PluginGrantRequestEventHandler(
        IEventBus eventBus,
        IUserCache userCache,
        IPluginManifestSource manifests
    )
    {
        _eventBus = eventBus;
        _userCache = userCache;
        _manifests = manifests;
        Track(eventBus.Subscribe<PluginGrantRequestedEvent>(OnGrantRequested));
    }

    internal async Task OnGrantRequested(PluginGrantRequestedEvent @event, CancellationToken ct)
    {
        await _eventBus.PublishAsync(
            new LibraryRefreshedEvent { QueryKey = ["dashboard", "plugins", "grants"] },
            ct
        );

        User? owner = _userCache.Users.FirstOrDefault(u => u.Owner);
        if (owner is null)
            return;

        PluginInfo? plugin = Ulid.TryParse(@event.PluginId, out Ulid id) switch
        {
            true => _manifests.Find(id),
            false => null,
        };
        string name = plugin?.Name ?? @event.PluginId;

        await _eventBus.PublishAsync(
            new UserNotifiedEvent
            {
                Title = "Plugin asks for access",
                Message = $"{name} is asking for access. Review it in the dashboard.",
                TitleKey = "notifications.plugin_request.title",
                MessageKey = "notifications.plugin_request.message",
                Args = [name],
                Type = "warning",
                UserId = owner.Id,
                Route = "/dashboard/plugins",
            },
            ct
        );
    }
}
