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

        User? user = UserCacheService.GetUser(Context.User.UserId());
        if (user is null)
            return;

        // Wait briefly so the client's 'ConnectedDevicesState' handler is
        // registered before the broadcast lands. If the connection drops
        // during this window, bail out — sending state to a dead connection
        // just throws inside the messenger.
        try
        {
            await Task.Delay(500, Context.ConnectionAborted);
        }
        catch (OperationCanceledException)
        {
            return;
        }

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

            if (ConnectedClients.ConnectionsFor(userId, "musicHub").Count == 0)
            {
                MusicCommandLocks.Remove(userId);

                _parts.ActiveDevices.Remove(userId);
                _parts.PlaybackService.RemoveDisconnectedUserState(userId);
            }

            return;
        }

        bool stopPlayback = false;
        bool wasCurrentDevice = false;
        Ulid stoppedDeviceId = Ulid.Empty;
        Guid stoppedTrackId = Guid.Empty;
        string? stoppedTitle = null;
        string? stoppedClientDeviceId = null;

        if (ConnectedClients.Clients.TryGetValue(Context.ConnectionId, out Client? client))
            if (_parts.StateManager.TryGetValue(user.Id, out MusicPlayerState? state))
                if (state.DeviceId == client.DeviceId)
                {
                    // One device_id can hold several hub connections (e.g. the KMP
                    // double-connect). Only treat this as the active device actually
                    // leaving when no OTHER musicHub connection for the same device_id
                    // survives this disconnect — otherwise tearing down one of two live
                    // connections would wrongly release a device that is still very much
                    // connected on its other socket.
                    bool otherConnectionForDeviceSurvives = ConnectedClients.Clients.Any(kvp =>
                        kvp.Key != Context.ConnectionId
                        && kvp.Value.DeviceId.Equals(
                            client.DeviceId,
                            StringComparison.OrdinalIgnoreCase
                        )
                        && kvp.Value.Endpoint.Contains(
                            "musicHub",
                            StringComparison.OrdinalIgnoreCase
                        )
                    );

                    if (!otherConnectionForDeviceSurvives)
                    {
                        _parts.PlaybackService.RemoveTimer(user.Id);

                        stopPlayback = true;
                        wasCurrentDevice = true;
                        stoppedDeviceId = client.Id;
                        stoppedTrackId = state.CurrentItem?.Id ?? Guid.Empty;
                        stoppedTitle = state.CurrentItem?.Name;
                        stoppedClientDeviceId = client.DeviceId;
                    }
                }

        await base.OnDisconnectedAsync(exception);

        // A device picked with nothing playing lives only in the registry; it must not outlive it.
        if (client is not null && !wasCurrentDevice && !HasOtherMusicConnection(client.DeviceId))
            _parts.ActiveDevices.RemoveIfMatches(user.Id, client.DeviceId);

        // A command can create its per-user lock without ever creating player
        // state. Release it when the last music connection leaves either way.
        if (ConnectedClients.ConnectionsFor(user.Id, "musicHub").Count == 0)
        {
            MusicCommandLocks.Remove(user.Id);

            _parts.ActiveDevices.Remove(user.Id);
        }

        if (_parts.StateManager.TryGetValue(user.Id, out MusicPlayerState? playerState))
        {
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
                playerState = null;
            }
            else if (stopPlayback)
            {
                // Remove current device if it was the disconnecting device
                if (wasCurrentDevice && !string.IsNullOrEmpty(stoppedClientDeviceId))
                {
                    _parts.ActiveDevices.RemoveIfMatches(user.Id, stoppedClientDeviceId);
                }

                // Graceful release regardless of whether the vanished device was mid-play
                // or already paused: this branch only runs while a music connection remains
                // (the no-connection branch above owns genuine session-end),
                // so another device is still around and may want to resume the exact spot
                // this one left off. Ending the session outright here — as a prior revision
                // did for the "already paused" case — wiped CurrentItem/Backlog/Playlist on
                // every remaining device the instant a paused active device disconnected,
                // which the KMP client renders as a hard stop (MusicHubAdapter.stop() on a
                // null item), not a pause. The session survives so a reconnect or another
                // device can claim it, but nobody owns it anymore. Clearing DeviceId here —
                // not just the MusicActiveDeviceRegistry entry above — is what lets the very
                // next command from ANY connected device win active; leaving it set is
                // exactly the divergence MusicActiveDeviceRegistry's own doc comment warns
                // about (the registry says "no active device" while MusicPlayerState.DeviceId
                // still names the device that just vanished), which is what wedged every
                // other device's command into a void during the live incident this fixes.
                playerState.PlayState = false;
                playerState.DeviceId = null;
                playerState.Actions = new()
                {
                    Disallows = new()
                    {
                        Pausing = true,
                        Resuming = false,
                        Previous =
                            playerState.CurrentItem == null || playerState.Backlog.Count <= 1,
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
            }
        }

        await _parts.PlaybackService.UpdatePlaybackState(user, playerState);

        if (ConnectedClients.ConnectionsFor(user.Id, "musicHub").Count == 0)
            _parts.PlaybackService.RemoveDisconnectedUserState(user.Id);

        if (stopPlayback && stoppedDeviceId != Ulid.Empty)
        {
            try
            {
                await ActivityLogger.LogPlaybackAsync(
                    "playback.stopped",
                    user.Id,
                    stoppedDeviceId,
                    Ulid.Empty,
                    new
                    {
                        media_type = "audio",
                        track_id = stoppedTrackId,
                        title = stoppedTitle,
                    }
                );
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Failed to log playback.stopped: {Message}", ex.Message);
            }
        }

        _logger.LogDebug("Music client disconnected");
    }

    private bool HasOtherMusicConnection(string deviceId) =>
        ConnectedClients.Clients.Any(kvp =>
            kvp.Key != Context.ConnectionId
            && kvp.Value.DeviceId.Equals(deviceId, StringComparison.OrdinalIgnoreCase)
            && kvp.Value.Endpoint.Contains("musicHub", StringComparison.OrdinalIgnoreCase)
        );
}
