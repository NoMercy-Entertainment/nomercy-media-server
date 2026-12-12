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

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NoMercy.Api.WebSockets;
using NoMercy.Authorization;
using NoMercy.Data.Activity;
using NoMercy.Database;
using NoMercy.Networking;
using NoMercy.Networking.Http;
using NoMercy.Networking.Messaging;

namespace NoMercy.Api.Hubs;

[Authorize]
public class DashboardHub : ConnectionHub
{
    public const string DashboardGroup = "dashboard";

    private readonly IClientMessenger _clientMessenger;
    private readonly ILogBroadcastService _logBroadcastService;
    private readonly IResourceMonitorService _resourceMonitorService;

    private readonly ILogger<DashboardHub> _logger;

    public DashboardHub(
        ILogger<DashboardHub> logger,
        IHttpContextAccessor httpContextAccessor,
        IDbContextFactory<MediaContext> contextFactory,
        ConnectedClients connectedClients,
        IClientMessenger clientMessenger,
        ILogBroadcastService logBroadcastService,
        IResourceMonitorService resourceMonitorService,
        IActivityLogger activityLogger
    )
        : base(httpContextAccessor, contextFactory, connectedClients, activityLogger)
    {
        _logger = logger;
        _clientMessenger = clientMessenger;
        _logBroadcastService = logBroadcastService;
        _resourceMonitorService = resourceMonitorService;
    }

    public override async Task OnConnectedAsync()
    {
        await base.OnConnectedAsync();
        if (AuthPolicy.Holds(Context.User, MediaPermissionKeys.LogsRead))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, DashboardGroup);
            if (ConnectedClients.Clients.TryGetValue(Context.ConnectionId, out Client? client))
                client.ReceivesDashboard = true;

            _logBroadcastService.Start();
        }

        _logger.LogDebug("Dashboard client connected");
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        await base.OnDisconnectedAsync(exception);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, DashboardGroup);
        _logger.LogDebug("Dashboard client disconnected");

        // Teardown when the last dashboard client leaves must NOT depend on the
        // disconnecting client's rights — otherwise a client without the server status
        // right being the last to leave would leak the shared monitor/log-broadcast
        // services. The public StopResources RPC stays right-gated; this path does not.
        StopResourcesIfLastClient();
    }

    public HubCommandResult StartResources()
    {
        if (!AuthPolicy.Holds(Context.User, MediaPermissionKeys.ServerStatus))
        {
            _logger.LogDebug(
                "Client without the server status right attempted to start dashboard resource monitoring"
            );
            return HubCommandResult.Forbidden("Moderator access is required.");
        }

        try
        {
            _resourceMonitorService.Start();
            return HubCommandResult.Success();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Could not start dashboard resources");
            return HubCommandResult.Failed();
        }
    }

    public HubCommandResult StopResources()
    {
        if (!AuthPolicy.Holds(Context.User, MediaPermissionKeys.ServerStatus))
        {
            _logger.LogDebug(
                "Client without the server status right attempted to stop dashboard resource monitoring"
            );
            return HubCommandResult.Forbidden("Moderator access is required.");
        }

        try
        {
            StopResourcesIfLastClient();
            return HubCommandResult.Success();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Could not stop dashboard resources");
            return HubCommandResult.Failed();
        }
    }

    private void StopResourcesIfLastClient()
    {
        if (ConnectedClients.Clients.Values.All(x => x.Endpoint != "/dashboardHub"))
        {
            _resourceMonitorService.Stop();
            _logBroadcastService.Stop();
        }
    }
}
