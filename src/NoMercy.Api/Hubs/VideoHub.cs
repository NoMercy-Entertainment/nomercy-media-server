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
using NoMercy.Api.Services.Video;
using NoMercy.Api.WebSockets;
using NoMercy.Authorization;
using NoMercy.Data.Activity;
using NoMercy.Data.Repositories;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Users;
using NoMercy.Networking;
using NoMercy.Networking.Discovery;
using NoMercy.Networking.Http;
using NoMercy.Networking.Messaging;
using NoMercy.Setup.Cast;

namespace NoMercy.Api.Hubs;

[Authorize(Policy = MediaPermissionKeys.PlaybackControl)]
public partial class VideoHub : ConnectionHub
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly VideoPlaybackParts _parts;
    private readonly ILogger<VideoHub> _logger;

    public VideoHub(
        ILogger<VideoHub> logger,
        IHttpContextAccessor httpContextAccessor,
        IDbContextFactory<MediaContext> contextFactory,
        VideoPlaybackParts parts
    )
        : base(httpContextAccessor, contextFactory, parts.ConnectedClients, parts.ActivityLogger)
    {
        _logger = logger;
        _httpContextAccessor = httpContextAccessor;
        _parts = parts;
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        Guid userId = Context.User.UserId();
        User? user = UserCacheService.GetUser(userId);
        if (user is null)
        {
            await ReleaseUnknownUserAsync(exception, userId);
            return;
        }

        StoppedPlayback stopped = StoppedPlaybackOf(user);

        await base.OnDisconnectedAsync(exception);

        VideoPlayerState? playerState = StateAfterDisconnect(user, stopped.Stopped);
        await _parts.PlaybackService.UpdatePlaybackState(user, playerState);

        RemoveStateWithoutConnections(user.Id);

        await LogStoppedPlaybackAsync(user, stopped);

        _logger.LogDebug("Video client disconnected");
    }

    private async Task ReleaseUnknownUserAsync(Exception? exception, Guid userId)
    {
        await base.OnDisconnectedAsync(exception);
        RemoveStateWithoutConnections(userId);
    }

    private void RemoveStateWithoutConnections(Guid userId)
    {
        if (ConnectedClients.ConnectionsFor(userId, VideoPlaybackService.HubName).Count == 0)
            _parts.PlaybackService.RemoveDisconnectedUserState(userId);
    }

    // Read before the base call: it removes this connection from the client list.
    private StoppedPlayback StoppedPlaybackOf(User user)
    {
        if (!ConnectedClients.Clients.TryGetValue(Context.ConnectionId, out Client? client))
            return default;
        if (!_parts.StateManager.TryGetValue(user.Id, out VideoPlayerState? state))
            return default;
        if (state.DeviceId != client.DeviceId || HasOtherConnection(user, client))
            return default;

        return new(
            true,
            client.Id,
            state.CurrentItem?.VideoId ?? Ulid.Empty,
            state.CurrentItem?.Title
        );
    }

    private bool HasOtherConnection(User user, Client client) =>
        ConnectedClients.Clients.Any(other =>
            other.Key != Context.ConnectionId
            && other.Value.Sub.Equals(user.Id)
            && other.Value.Endpoint == $"/{VideoPlaybackService.HubName}"
            && other.Value.DeviceId.Equals(client.DeviceId, StringComparison.OrdinalIgnoreCase)
        );

    private VideoPlayerState? StateAfterDisconnect(User user, bool stopPlayback)
    {
        if (!_parts.StateManager.TryGetValue(user.Id, out VideoPlayerState? playerState))
            return null;

        if (Devices().Count == 0)
        {
            _parts.StateManager.RemoveState(user.Id);
            return null;
        }

        if (stopPlayback)
            DetachActiveDevice(playerState);

        return playerState;
    }

    private static void DetachActiveDevice(VideoPlayerState playerState)
    {
        playerState.DeviceId = null;
        playerState.PlayState = false;
        playerState.Actions = new()
        {
            Disallows = new()
            {
                Pausing = !playerState.PlayState,
                Resuming = playerState.PlayState,
                Stopping = true,
                Seeking = true,
                Muting = true,
                Previous =
                    playerState.CurrentItem is null
                    || playerState.Playlist.IndexOf(playerState.CurrentItem) == 0,
                Next =
                    playerState.CurrentItem is null
                    || playerState.Playlist.IndexOf(playerState.CurrentItem)
                        == playerState.Playlist.Count - 1,
            },
        };
    }

    private async Task LogStoppedPlaybackAsync(User user, StoppedPlayback stopped)
    {
        if (!stopped.Stopped || stopped.DeviceId == Ulid.Empty || stopped.MediaId == Ulid.Empty)
            return;

        try
        {
            await ActivityLogger.LogPlaybackAsync(
                "playback.stopped",
                user.Id,
                stopped.DeviceId,
                stopped.MediaId,
                new { media_type = "video", title = stopped.Title }
            );
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Failed to log playback.stopped: {Message}", ex.Message);
        }
    }

    private readonly record struct StoppedPlayback(
        bool Stopped,
        Ulid DeviceId,
        Ulid MediaId,
        string? Title
    );
}
