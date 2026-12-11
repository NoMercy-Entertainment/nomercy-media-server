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

public partial class VideoHub : ConnectionHub
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IClientMessenger _clientMessenger;
    private readonly VideoPlaybackService _videoPlaybackService;
    private readonly VideoPlayerStateManager _videoPlayerStateManager;
    private readonly VideoPlaylistManager _videoPlaylistManager;
    private readonly VideoPlaybackCommandHandler _commandHandler;
    private readonly CastSessionTokenService _castTokenService;
    private readonly DeviceBusRegistry _busRegistry;
    private readonly INetworkDiscovery? _networkDiscovery;
    private readonly IUserDataRepository _userDataRepository;

    private readonly IVideoFileRepository _videoFileRepository;

    private readonly CastPanelWakeLauncher _castPanelWakeLauncher;

    private readonly ILogger<VideoHub> _logger;

    public VideoHub(
        ILogger<VideoHub> logger,
        IHttpContextAccessor httpContextAccessor,
        IDbContextFactory<MediaContext> contextFactory,
        ConnectedClients connectedClients,
        IClientMessenger clientMessenger,
        VideoPlaybackService videoPlaybackService,
        VideoPlayerStateManager videoPlayerStateManager,
        VideoPlaylistManager videoPlaylistManager,
        VideoPlaybackCommandHandler commandHandler,
        IActivityLogger activityLogger,
        CastSessionTokenService castTokenService,
        DeviceBusRegistry busRegistry,
        CastPanelWakeLauncher castPanelWakeLauncher,
        IUserDataRepository userDataRepository,
        IVideoFileRepository videoFileRepository,
        INetworkDiscovery? networkDiscovery = null
    )
        : base(httpContextAccessor, contextFactory, connectedClients, activityLogger)
    {
        _logger = logger;
        _httpContextAccessor = httpContextAccessor;
        _clientMessenger = clientMessenger;
        _videoPlaybackService = videoPlaybackService;
        _videoPlayerStateManager = videoPlayerStateManager;
        _videoPlaylistManager = videoPlaylistManager;
        _commandHandler = commandHandler;
        _castTokenService = castTokenService;
        _busRegistry = busRegistry;
        _castPanelWakeLauncher = castPanelWakeLauncher;
        _networkDiscovery = networkDiscovery;
        _userDataRepository = userDataRepository;
        _videoFileRepository = videoFileRepository;
    }

    // ── Cast-receiver helpers (Phase 0) ──────────────────────────────────────

    private CastIntent ResolveVideoIntent(Guid userId) =>
        // If the user has a live video player state when handing off to the TV,
        // resume that exact item. Otherwise idle — receiver shows the splash.
        _videoPlayerStateManager.TryGetValue(userId, out VideoPlayerState? state) switch
        {
            true => IntentFor(state),
            false => CastIntent.Idle(),
        };

    internal static CastIntent IntentFor(VideoPlayerState state)
    {
        if (state.CurrentItem is null)
            return CastIntent.Idle();

        // CurrentList is "/{type}/{listId}/watch" — extract type for navigation.
        string path = state.CurrentList.ToString().TrimStart('/');
        string[] parts = path.Split('/');
        if (parts.Length < 2)
            return CastIntent.Idle();

        string mediaType = parts[0];
        // The list id (the show or movie): receivers open /{type}/{id}/watch, and an episode id there is a 404.
        string mediaId = parts[1];
        int? resumeAt = (state.Time > 0) switch
        {
            true => state.Time / 1000,
            false => null,
        };
        // The language the handing-off device was playing travels with the
        // position, for the same reason the position does: the receiver opens
        // its own session and would otherwise start the episode over in whatever
        // the file declares.
        string? audioLanguage = state.CurrentAudio?.Language;
        // The caption travels the same way: the television keeps its own pick.
        ISubtitle? caption = state.CurrentCaption;
        // Movies in a collection reuse Season/Episode as an index, so only a show carries them.
        bool isEpisode = mediaType == "tv";
        return CastIntent.PlayVideo(
            mediaType,
            mediaId,
            resumeAt,
            audioLanguage,
            caption?.Language,
            caption?.Type,
            caption?.Codec,
            isEpisode switch
            {
                true => state.CurrentItem.Season,
                false => null,
            },
            isEpisode switch
            {
                true => state.CurrentItem.Episode,
                false => null,
            }
        );
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        Guid userId = Context.User.UserId();
        User? user = UserCacheService.GetUser(userId);
        if (user == null)
        {
            await base.OnDisconnectedAsync(exception);

            if (ConnectedClients.ConnectionsFor(userId, "videoHub").Count == 0)
                _videoPlaybackService.RemoveDisconnectedUserState(userId);

            return;
        }

        bool stopPlayback = false;
        Ulid stoppedDeviceId = Ulid.Empty;
        Ulid stoppedMediaId = Ulid.Empty;
        string? stoppedTitle = null;

        if (ConnectedClients.Clients.TryGetValue(Context.ConnectionId, out Client? client))
            if (_videoPlayerStateManager.TryGetValue(user.Id, out VideoPlayerState? state))
                if (
                    state.DeviceId == client.DeviceId
                    && !ConnectedClients.Clients.Any(other =>
                        other.Key != Context.ConnectionId
                        && other.Value.Sub.Equals(user.Id)
                        && other.Value.Endpoint == "/videoHub"
                        && other.Value.DeviceId.Equals(
                            client.DeviceId,
                            StringComparison.OrdinalIgnoreCase
                        )
                    )
                )
                {
                    stopPlayback = true;
                    stoppedDeviceId = client.Id;
                    stoppedMediaId = state.CurrentItem?.VideoId ?? Ulid.Empty;
                    stoppedTitle = state.CurrentItem?.Title;
                }

        await base.OnDisconnectedAsync(exception);

        if (_videoPlayerStateManager.TryGetValue(user.Id, out VideoPlayerState? playerState))
        {
            List<Device> connectedDevices = Devices();

            if (connectedDevices.Count == 0)
            {
                _videoPlayerStateManager.RemoveState(user.Id);
                playerState = null;
            }
            else if (stopPlayback)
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
        }

        await _videoPlaybackService.UpdatePlaybackState(user, playerState);

        if (ConnectedClients.ConnectionsFor(user.Id, "videoHub").Count == 0)
            _videoPlaybackService.RemoveDisconnectedUserState(user.Id);

        if (stopPlayback && stoppedDeviceId != Ulid.Empty && stoppedMediaId != Ulid.Empty)
        {
            try
            {
                await ActivityLogger.LogPlaybackAsync(
                    "playback.stopped",
                    user.Id,
                    stoppedDeviceId,
                    stoppedMediaId,
                    new { media_type = "video", title = stoppedTitle }
                );
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Failed to log playback.stopped: {Message}", ex.Message);
            }
        }

        _logger.LogDebug("Video client disconnected");
    }
}
