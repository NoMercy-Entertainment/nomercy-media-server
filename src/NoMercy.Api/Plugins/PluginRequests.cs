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

using System.Security.Claims;
using System.Text.Json.Nodes;
using NoMercy.Authorization;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Access;
using NoMercy.PluginSdk.Hub;

namespace NoMercy.Api.Plugins;

/// <summary>One message for a plugin, with the connection it came from and the account that sent it.</summary>
public sealed record PluginRequest(
    Ulid PluginId,
    string Method,
    JsonNode? Payload,
    string ConnectionId,
    ClaimsPrincipal? User,
    string? AcceptLanguage
);

/// <summary>
/// Hands a message to a plugin's handler for a caller who has access. The old plugin hub and /realtime both call it,
/// so the access check and the caller the plugin sees stay the same on both.
/// </summary>
public sealed class PluginRequests(IPluginAccessResolver access, IPluginHubRouter router)
{
    public async Task<bool> Send(
        PluginRequest request,
        IPluginHubClient client,
        CancellationToken ct
    )
    {
        Guid userId = request.User.UserId();
        PluginAccess granted = access.Resolve(request.PluginId, userId);
        if (granted == PluginAccess.None)
            return false;

        PluginHubMessage message = new()
        {
            Method = request.Method,
            Payload = request.Payload,
            ConnectionId = request.ConnectionId,
            UserId = userId.ToString(),
            Caller = PluginCallers.For(
                request.User,
                granted,
                request.AcceptLanguage,
                PluginSurface.Web,
                access
            ),
        };

        return await router.RouteAsync(request.PluginId, message, client, ct);
    }
}
