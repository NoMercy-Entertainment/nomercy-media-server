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
using NoMercy.Api.Services.Music;
using NoMercy.Api.Services.Video;
using NoMercy.Api.WebSockets;
using NoMercy.Authorization;
using NoMercy.Data.Activity;
using NoMercy.Data.Repositories;
using NoMercy.Database;
using NoMercy.Database.Models.Users;
using NoMercy.Networking;
using NoMercy.Networking.Cast;
using NoMercy.Networking.Discovery;
using NoMercy.Networking.Http;
using NoMercy.Networking.Messaging;
using NoMercy.Setup.Cast;

namespace NoMercy.Api.Hubs;

[Authorize(Policy = MediaPermissionKeys.MusicRead)]
public partial class MusicHub : ConnectionHub
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly MusicPlaybackParts _parts;
    private readonly ILogger<MusicHub> _logger;

    public MusicHub(
        ILogger<MusicHub> logger,
        IHttpContextAccessor httpContextAccessor,
        IDbContextFactory<MediaContext> contextFactory,
        ConnectedClients connectedClients,
        IClientMessenger clientMessenger,
        MusicPlaybackService musicPlaybackService,
        MusicPlayerStateManager musicPlayerStateManager,
        MusicPlaylistManager musicPlaylistManager,
        MusicPlaybackCommandHandler commandHandler,
        IActivityLogger activityLogger,
        DeviceBusRegistry busRegistry,
        CastSessionTokenService castTokenService,
        IChromeCastService chromeCast,
        CastPanelWakeLauncher castPanelWakeLauncher,
        MusicActiveDeviceRegistry activeDeviceRegistry,
        IDeviceStateRepository deviceStateRepository,
        INetworkDiscovery? networkDiscovery = null,
        VideoPlayerStateManager? videoPlayerStateManager = null
    )
        : base(httpContextAccessor, contextFactory, connectedClients, activityLogger)
    {
        _logger = logger;
        _httpContextAccessor = httpContextAccessor;
        _parts = new(
            connectedClients,
            activityLogger,
            clientMessenger,
            musicPlaybackService,
            musicPlayerStateManager,
            musicPlaylistManager,
            commandHandler,
            deviceStateRepository,
            busRegistry,
            castTokenService,
            activeDeviceRegistry,
            chromeCast,
            castPanelWakeLauncher,
            networkDiscovery,
            videoPlayerStateManager
        );
    }

    public override async Task OnConnectedAsync()
    {
        await base.OnConnectedAsync();

        // Waits so the 'ConnectedDevicesState' handler exists before the broadcast lands;
        // a dropped connection bails out, since sending to it throws inside the messenger.
        User? user = await ConnectedUserWhenReadyAsync();
        if (user is null)
            return;

        // Send updated device list to all connected devices for this user
        List<Device> connectedDevices = await Commands().MusicDevicesAsync();
        await _parts.ClientMessenger.SendTo(
            "ConnectedDevicesState",
            "musicHub",
            user.Id,
            connectedDevices
        );

        if (_parts.StateManager.TryGetValue(user.Id, out MusicPlayerState? playerState))
        {
            Commands().UpdateActionsDisallows(playerState);

            // A newly-connected device reports its own current volume via the
            // client_volume query param; seed/refresh device_volumes now so a
            // controller opened on another device sees this device's slider
            // immediately, without waiting for a playlist change or volume set.
            Commands().UpdateDeviceVolumes(playerState, user.Id);

            await _parts.PlaybackService.UpdatePlaybackState(user, playerState);
        }
        else
        {
            await _parts.PlaybackService.UpdatePlaybackState(user, new());
        }

        _logger.LogDebug("Music client connected");
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        Guid userId = Context.User.UserId();
        User? user = UserCacheService.GetUser(userId);
        if (user == null)
        {
            await base.OnDisconnectedAsync(exception);
            ReleaseUnknownUser(userId);
            return;
        }

        ConnectedClients.Clients.TryGetValue(Context.ConnectionId, out Client? client);
        DepartedPlayback departed = DepartedPlaybackOf(user, client);

        await base.OnDisconnectedAsync(exception);

        ReleaseRegistryAndLocks(user.Id, client, departed);

        MusicPlayerState? playerState = await SettleStateAsync(user, departed);
        await _parts.PlaybackService.UpdatePlaybackState(user, playerState);

        if (ConnectedClients.ConnectionsFor(user.Id, "musicHub").Count == 0)
            _parts.PlaybackService.RemoveDisconnectedUserState(user.Id);

        await LogStoppedAsync(user, departed);

        _logger.LogDebug("Music client disconnected");
    }

    private void ReleaseRegistryAndLocks(Guid userId, Client? client, DepartedPlayback departed)
    {
        // A device picked with nothing playing lives only in the registry; it must not outlive it.
        if (
            client is not null
            && !departed.ActiveDeviceLeft
            && !HasOtherMusicConnection(client.DeviceId)
        )
            _parts.ActiveDevices.RemoveIfMatches(userId, client.DeviceId);

        // A command can create its per-user lock without ever creating player
        // state. Release it when the last music connection leaves either way.
        if (ConnectedClients.ConnectionsFor(userId, "musicHub").Count == 0)
        {
            MusicCommandLocks.Remove(userId);

            _parts.ActiveDevices.Remove(userId);
        }
    }

    private void ReleaseUnknownUser(Guid userId)
    {
        if (ConnectedClients.ConnectionsFor(userId, "musicHub").Count != 0)
            return;

        MusicCommandLocks.Remove(userId);

        _parts.ActiveDevices.Remove(userId);
        _parts.PlaybackService.RemoveDisconnectedUserState(userId);
    }

    // One device_id can hold several connections (the KMP double-connect): only the last one leaving releases the device.
    private DepartedPlayback DepartedPlaybackOf(User user, Client? client)
    {
        if (
            client is null
            || !_parts.StateManager.TryGetValue(user.Id, out MusicPlayerState? state)
        )
            return default;

        if (state.DeviceId != client.DeviceId || HasOtherMusicConnection(client.DeviceId))
            return default;

        _parts.PlaybackService.RemoveTimer(user.Id);

        return new(
            true,
            client.Id,
            state.CurrentItem?.Id ?? Guid.Empty,
            state.CurrentItem?.Name,
            client.DeviceId
        );
    }

    private async Task<MusicPlayerState?> SettleStateAsync(User user, DepartedPlayback departed)
    {
        if (!_parts.StateManager.TryGetValue(user.Id, out MusicPlayerState? playerState))
            return null;

        List<Device> connectedDevices = await Commands().MusicDevicesAsync();

        // Send updated device list to all remaining connected devices
        await _parts.ClientMessenger.SendTo(
            "ConnectedDevicesState",
            "musicHub",
            user.Id,
            connectedDevices
        );

        // The device list also names sleeping owned TVs; only a live connection keeps the session.
        if (ConnectedClients.ConnectionsFor(user.Id, "musicHub").Count == 0)
        {
            _parts.ActiveDevices.Remove(user.Id);

            _parts.StateManager.RemoveState(user.Id);
            return null;
        }

        if (departed.ActiveDeviceLeft)
            ReleaseSession(user.Id, playerState, departed);

        return playerState;
    }

    // The session survives so a reconnect or another device can claim it; clearing DeviceId
    // (not just the registry entry) lets the next command from any device win active.
    private void ReleaseSession(
        Guid userId,
        MusicPlayerState playerState,
        DepartedPlayback departed
    )
    {
        if (!string.IsNullOrEmpty(departed.ClientDeviceId))
            _parts.ActiveDevices.RemoveIfMatches(userId, departed.ClientDeviceId);

        playerState.PlayState = false;
        playerState.DeviceId = null;
        DisallowWithoutOwner(playerState);
    }

    private static void DisallowWithoutOwner(MusicPlayerState playerState) =>
        playerState.Actions = new()
        {
            Disallows = new()
            {
                Pausing = true,
                Resuming = false,
                Previous = playerState.CurrentItem == null || playerState.Backlog.Count <= 1,
                Next =
                    playerState.CurrentItem == null
                    || (
                        playerState.Playlist.IndexOf(playerState.CurrentItem)
                            >= playerState.Playlist.Count - 1
                        && playerState.Repeat == "off"
                    ),
                Seeking = false,
                Stopping = false,
                Muting = false,
                TogglingShuffle = false,
                TogglingRepeatContext = false,
                TogglingRepeatTrack = false,
            },
        };

    private async Task LogStoppedAsync(User user, DepartedPlayback departed)
    {
        if (!departed.ActiveDeviceLeft || departed.DeviceId == Ulid.Empty)
            return;

        try
        {
            await ActivityLogger.LogPlaybackAsync(
                "playback.stopped",
                user.Id,
                departed.DeviceId,
                Ulid.Empty,
                new
                {
                    media_type = "audio",
                    track_id = departed.TrackId,
                    title = departed.Title,
                }
            );
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Failed to log playback.stopped: {Message}", ex.Message);
        }
    }

    // What the disconnecting active device left behind; default when it was not the active one.
    private readonly record struct DepartedPlayback(
        bool ActiveDeviceLeft,
        Ulid DeviceId,
        Guid TrackId,
        string? Title,
        string? ClientDeviceId
    );

    private bool HasOtherMusicConnection(string deviceId) =>
        ConnectedClients.Clients.Any(kvp =>
            kvp.Key != Context.ConnectionId
            && kvp.Value.DeviceId.Equals(deviceId, StringComparison.OrdinalIgnoreCase)
            && kvp.Value.Endpoint.Contains("musicHub", StringComparison.OrdinalIgnoreCase)
        );
}
