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
using NoMercy.Realtime;
using NoMercy.Realtime.Plugins;
using NoMercy.Realtime.Rooms;

namespace NoMercy.Service.Realtime;

/// <summary>A plugin's push on /realtime: the same message as on the old plugin hub, with the same fields.</summary>
internal static class PluginMessages
{
    public static object Of(Ulid pluginId, string type, object? payload) =>
        new
        {
            pluginId,
            type,
            payload,
        };
}

/// <summary>Answers a plugin's reply to the one connection that sent the message.</summary>
internal sealed class RealtimePluginClient(
    IRealtimePublisher publisher,
    string connectionId,
    string topic,
    Ulid pluginId
) : IPluginHubClient
{
    public Task SendAsync(string type, object? payload) =>
        publisher.ToConnection(
            connectionId,
            topic,
            PluginEvents.Message,
            PluginMessages.Of(pluginId, type, payload)
        );
}

/// <summary>A plugin's pushes go to the old hub's group and to the plugin's /realtime room.</summary>
internal sealed class RealtimePluginHubContext(
    IPluginHubContext old,
    Ulid pluginId,
    IRealtimePublisher publisher
) : IPluginHubContext
{
    public async Task PushAsync(string type, object? payload)
    {
        await old.PushAsync(type, payload);
        await publisher.ToRoom(
            RoomNames.PluginEvents(pluginId.ToString()),
            PluginEvents.Message,
            PluginMessages.Of(pluginId, type, payload)
        );
    }

    public async Task PushToUserAsync(string userId, string type, object? payload)
    {
        await old.PushToUserAsync(userId, type, payload);

        if (Guid.TryParse(userId, out Guid user))
            await publisher.ToUser(
                user,
                PluginEvents.Message,
                PluginMessages.Of(pluginId, type, payload)
            );
    }

    public void Handle(
        string method,
        Func<PluginCaller, System.Text.Json.Nodes.JsonNode?, CancellationToken, Task<object?>> handler
    ) => old.Handle(method, handler);

    public void HandleWithAccess(
        string method,
        PluginRouteAccess access,
        Func<PluginCaller, System.Text.Json.Nodes.JsonNode?, CancellationToken, Task<object?>> handler
    ) => old.HandleWithAccess(method, access, handler);
}
