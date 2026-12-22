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

using System.Globalization;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json.Linq;
using NoMercy.Api.DTOs.Media;
using NoMercy.Api.Hubs;
using NoMercy.Api.Hubs.Shared;
using NoMercy.Api.Services.Cast;
using NoMercy.Api.Services.Playback;
using NoMercy.Api.WebSockets;
using NoMercy.Authorization;
using NoMercy.Data.Repositories;
using NoMercy.Database.Activity;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Users;
using NoMercy.Networking.Cast;
using NoMercy.Networking.Discovery;
using NoMercy.Networking.Http;
using NoMercy.Networking.Messaging;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Extensions;
using NoMercy.NmSystem.Information;
using NoMercy.Setup.Cast;

namespace NoMercy.Api.Services.Video;

/// <summary>The video playback commands for one caller; the video hub and /realtime both run them here.</summary>
public sealed partial class VideoPlaybackCommands
{
    private readonly VideoPlaybackParts _parts;
    private readonly PlaybackCaller _caller;
    private readonly IUserCache _users;
    private readonly ILogger _logger;
    private readonly VideoDeviceHandover _handover;

    public VideoPlaybackCommands(
        VideoPlaybackParts parts,
        IUserCache users,
        ILogger logger,
        PlaybackCaller caller
    )
    {
        _parts = parts;
        _caller = caller;
        _users = users;
        _logger = logger;
        _handover = new(
            messenger: parts.ClientMessenger,
            playback: parts.PlaybackService,
            states: parts.StateManager,
            logger: logger
        );
    }

    private List<Device> Devices() =>
        _parts.ConnectedClients.DevicesOf(_users, _caller.UserId, _caller.Endpoint);

    public async Task<HubCommandResult> SetTime(VideoProgressRequest request)
    {
        HubCommandResult? error = ValidateProgressRequest(request);
        if (error is not null)
            return error;
        if (request.VideoId == Ulid.Empty)
            return HubCommandResult.Invalid("Video id is required.");
        if (_users.GetUser(_caller.UserId) is null)
            return HubCommandResult.Forbidden("Caller is not available.");

        try
        {
            if (!await _parts.VideoFiles.ExistsAsync(request.VideoId))
                return HubCommandResult.NotFound("Video was not found.");
            await SetTimeCoreAsync(request);
            return HubCommandResult.Success();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Could not set video time");
            return HubCommandResult.Failed();
        }
    }

    private async Task SetTimeCoreAsync(VideoProgressRequest request)
    {
        Guid userId = _caller.UserId;

        User? user = _users.Users.FirstOrDefault(x => x.Id.Equals(userId));

        if (user is null)
            return;

        // Only the active device owns the clock; a passive device's report never moves it.
        if (
            _parts.StateManager.TryGetValue(user.Id, out VideoPlayerState? playerState)
            && ReportsFromActiveDevice(playerState)
        )
        {
            await _parts.PlaybackService.ApplyClientProgress(
                user,
                playerState,
                request.Time * 1000
            );
            AdoptReportedAudio(playerState, request.Audio);
        }

        await SaveWatchProgressAsync(user.Id, request);
        await RelayCastDeviceStateAsync(user.Id, request);
    }

    private Task SaveWatchProgressAsync(Guid userId, VideoProgressRequest request) =>
        _parts.UserDataEdits.UpsertWatchProgressAsync(
            new(
                userId,
                request.PlaylistType,
                Convert.ToString((object?)request.PlaylistId) ?? string.Empty,
                request.TmdbId,
                request.VideoId,
                request.Time,
                request.Audio,
                request.Subtitle,
                request.SubtitleType
            )
        );

    // A device switch hands the TV the session audio (IntentFor), so it must be the track the active device plays.
    private static void AdoptReportedAudio(VideoPlayerState state, string? language)
    {
        if (string.IsNullOrEmpty(language))
            return;
        IAudio? match = state.Audio.FirstOrDefault(track =>
            string.Equals(track.Language, language, StringComparison.OrdinalIgnoreCase)
        );
        if (match is not null)
            state.CurrentAudio = match;
    }

    // The report is also what a casting device (the web receiver) says about itself, so the
    // user's other connections, such as the web sender's cast remote, can mirror it.
    private async Task RelayCastDeviceStateAsync(Guid userId, VideoProgressRequest request)
    {
        if (!_parts.ConnectedClients.Clients.TryGetValue(_caller.ConnectionId, out Client? caller))
            return;

        bool? playState = (
            _parts.StateManager.TryGetValue(userId, out VideoPlayerState? playerState)
            && ReportsFromActiveDevice(playerState)
        ) switch
        {
            true => playerState.PlayState,
            false => null,
        };

        await _parts.ClientMessenger.SendToOthers(
            "CastDeviceState",
            VideoPlaybackService.HubName,
            userId,
            _caller.ConnectionId,
            new CastDeviceStateDto
            {
                DeviceId = caller.DeviceId,
                VideoId = request.VideoId.ToString(),
                TmdbId = request.TmdbId,
                PlaylistType = request.PlaylistType,
                Time = request.Time,
                PlayState = playState,
                Audio = request.Audio,
                Subtitle = request.Subtitle,
                SubtitleType = request.SubtitleType ?? string.Empty,
            }
        );
    }

    // Rule (nomercy-media-server#701, session model I7): with no active device, a time report
    // is ignored. A reporter does not claim the session; only a start or a device change does.
    private bool ReportsFromActiveDevice(VideoPlayerState state) =>
        state.DeviceId is not null
        && _parts.ConnectedClients.Clients.TryGetValue(_caller.ConnectionId, out Client? caller)
        && caller.DeviceId.Equals(state.DeviceId, StringComparison.OrdinalIgnoreCase);

    public async Task<HubCommandResult> RemoveWatched(VideoProgressRequest request)
    {
        HubCommandResult? error = ValidateProgressRequest(request);
        if (error is not null)
            return error;

        try
        {
            int removed = await RemoveWatchedCoreAsync(request);
            return (removed > 0) switch
            {
                true => HubCommandResult.Success(),
                false => HubCommandResult.NotFound("Watched item was not found."),
            };
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Could not remove watched item");
            return HubCommandResult.Failed();
        }
    }

    private async Task<int> RemoveWatchedCoreAsync(VideoProgressRequest request)
    {
        User? user = _users.Users.FirstOrDefault(x => x.Id.Equals(_caller.UserId));

        if (user is null)
            return 0;

        // Scope the delete to the single requested item by its typed id. The old
        // predicate OR-ed MovieId/TvId/SpecialId/CollectionId == the request ids;
        // because a movie row has null Tv/Special/Collection ids (and vice versa),
        // a null request id matched EVERY row of that type — so finishing/removing
        // one item wiped the user's whole continue-watching list.
        int? intId = request.PlaylistType switch
        {
            MediaTypes.MovieMediaType or MediaTypes.TvMediaType or MediaTypes.CollectionMediaType =>
                request.TmdbId,
            _ => null,
        };
        Ulid? ulidId = request.PlaylistType switch
        {
            MediaTypes.SpecialMediaType => request.SpecialId,
            _ => null,
        };

        return await _parts.UserDataEdits.RemoveForItemAsync(
            user.Id,
            request.PlaylistType,
            intId,
            ulidId
        );
    }

    private async Task HandlePlaybackState(
        User user,
        string type,
        dynamic listId,
        VideoPlaylistResponseDto item,
        List<VideoPlaylistResponseDto> playlist
    )
    {
        VideoPlayerState? playerState = _parts.StateManager.GetState(user.Id);

        if (
            playerState is null
            || playerState.CurrentItem is null
            || playerState.Playlist.Count == 0
        )
            await HandleNewPlayerState(
                user,
                type,
                listId,
                item,
                playlist,
                ReachableActiveDevice(user, playerState)
            );
        else if (IsCurrentPlaylist(playerState, type, listId, item.Id))
            await HandleExistingPlaylistState(user, playerState);
        else
            await HandlePlaylistChange(user, playerState, type, listId, item, playlist);
    }

    private async Task HandleNewPlayerState(
        User user,
        string type,
        dynamic listId,
        VideoPlaylistResponseDto item,
        List<VideoPlaylistResponseDto> playlist,
        Client? activeDevice
    )
    {
        Device device = GetCallingDevice();
        // Cast/remote-control needs the current item's structured chapter/audio/
        // caption/quality lists, which live on Metadata, not the slim wire DTO.
        Metadata? metadata = await _parts.VideoFiles.GetMetadataAsync(item.VideoId);
        User? userPreference = await _parts.UserData.GetWithPlaybackPreferencesAsync(user.Id);
        VideoPlayerState videoPlayerState = VideoPlayerStateFactory.Create(
            userPreference,
            metadata,
            device,
            item,
            playlist,
            type,
            listId
        );

        if (activeDevice is not null)
        {
            videoPlayerState.DeviceId = activeDevice.DeviceId;
            videoPlayerState.VolumePercentage = activeDevice.VolumePercent
                ?? Device.DefaultVolumePercent;
        }

        _parts.StateManager.UpdateState(user.Id, videoPlayerState);
        await _parts.PlaybackService.UpdatePlaybackState(user, videoPlayerState);
        await _parts.PlaybackService.PublishStartedEventAsync(user.Id, videoPlayerState);
        await LogPlaybackStartedAsync(user, device, item);
    }

    // A failed activity row never stops the playback that already started.
    private async Task LogPlaybackStartedAsync(
        User user,
        Device device,
        VideoPlaylistResponseDto item
    )
    {
        try
        {
            await _parts.ActivityLogger.LogPlaybackAsync(
                "playback.started",
                user.Id,
                device.Id,
                item.VideoId,
                new { media_type = "video", title = item.Title }
            );
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Failed to log playback.started: {Message}", ex.Message);
        }
    }

    private Device GetCallingDevice() => _parts.ConnectedClients.Clients[_caller.ConnectionId];

    private static bool IsCurrentPlaylist(
        VideoPlayerState state,
        string type,
        dynamic listId,
        int itemId
    )
    {
        return state.CurrentItem is not null
            && state.CurrentList.ToString().Contains($"{type}/{listId}")
            && state.CurrentItem?.Id == itemId;
    }

    private async Task HandleExistingPlaylistState(User user, VideoPlayerState state)
    {
        state.PlayState = true;

        state.Actions.Disallows.Resuming = state.PlayState;
        state.Actions.Disallows.Pausing = !state.PlayState;
        state.Actions.Disallows.Stopping = false;
        state.Actions.Disallows.Seeking = false;
        state.Actions.Disallows.Muting = false;
        state.Actions.Disallows.Previous =
            state.CurrentItem is null || state.Playlist.IndexOf(state.CurrentItem) == 0;
        state.Actions.Disallows.Next =
            state.CurrentItem is null
            || state.Playlist.IndexOf(state.CurrentItem) == state.Playlist.Count - 1;
        UpdateDeviceInfo(state);
        await _parts.PlaybackService.UpdatePlaybackState(user, state);
        await _parts.PlaybackService.PublishStartedEventAsync(user.Id, state);
    }

    private async Task HandlePlaylistChange(
        User user,
        VideoPlayerState state,
        string type,
        dynamic listId,
        VideoPlaylistResponseDto item,
        List<VideoPlaylistResponseDto> playlist
    )
    {
        UpdateDeviceInfo(state);
        UpdatePlaylistInfo(state, type, listId, item, playlist);
        await _parts.PlaybackService.UpdatePlaybackState(user, state);
        await _parts.PlaybackService.PublishStartedEventAsync(user.Id, state);

        await LogPlaybackStartedAsync(user, GetCallingDevice(), item);
    }

    private void UpdateDeviceInfo(VideoPlayerState state)
    {
        if (!_parts.ConnectedClients.Clients.TryGetValue(_caller.ConnectionId, out Client? device))
            return;
        if (ReachableActiveDevice(_caller.UserId, state) is not null)
            return;
        state.DeviceId = device.DeviceId;
        state.VolumePercentage = device.VolumePercent ?? Device.DefaultVolumePercent;
    }

    private Client? ReachableActiveDevice(User user, VideoPlayerState? state) =>
        ReachableActiveDevice(user.Id, state);

    private Client? ReachableActiveDevice(Guid userId, VideoPlayerState? state)
    {
        if (state?.DeviceId is null)
            return null;
        return _parts
            .ConnectedClients.ConnectionsFor(userId, VideoPlaybackService.HubName)
            .Select(connection => connection.Value)
            .FirstOrDefault(client =>
                client.DeviceId.Equals(state.DeviceId, StringComparison.OrdinalIgnoreCase)
            );
    }

    private void UpdatePlaylistInfo(
        VideoPlayerState state,
        string type,
        dynamic listId,
        VideoPlaylistResponseDto item,
        List<VideoPlaylistResponseDto> playlist
    )
    {
        state.CurrentItem = item;
        state.PlayState = true;
        state.Playlist = playlist;
        state.CurrentList = new($"/{type}/{listId}/watch", UriKind.Relative);
        state.Time = item.Progress?.Time * 1000 ?? 0;
        state.Duration = item.Duration.ToMilliSeconds();
        state.Actions = new()
        {
            Disallows = new()
            {
                Stopping = false,
                Seeking = false,
                Muting = false,
                Pausing = !state.PlayState,
                Resuming = state.PlayState,
                Previous = playlist.IndexOf(item) == 0,
                Next = playlist.IndexOf(item) == playlist.Count - 1,
            },
        };
    }

    public VideoPlayerState? GetStateCommand()
    {
        User? user = _users.GetUser(_caller.UserId);
        if (user is null)
            return null;

        _parts.StateManager.TryGetValue(user.Id, out VideoPlayerState? playerState);
        if (playerState is null)
            return null;

        return playerState;
    }

    // The video player's commands, matched exactly as the clients send them.
    private static readonly HashSet<string> VideoCommands = new(StringComparer.Ordinal)
    {
        "play",
        "pause",
        "seek",
        "item",
        "episode",
        "forward",
        "backward",
        "next",
        "previous",
        "nextChapter",
        "previousChapter",
        "stop",
        "mute",
        "volume",
        "audio",
        "cycleAudio",
        "caption",
        "cycleCaption",
        "quality",
    };

    public Task<HubCommandResult> PlaybackCommand(string? command, object? data = null)
    {
        if (!PlaybackCommandNames.IsKnown(command, VideoCommands))
            return PlaybackCommandNames.Unknown();

        if (command == "seek" && data is JObject seek)
        {
            JToken? time = seek["time"];
            if (
                time?.Type is not (JTokenType.Integer or JTokenType.Float)
                || !double.IsFinite(time.Value<double>())
                || time.Value<double>() < 0
                || time.Value<double>() > int.MaxValue / 1000
            )
                return Task.FromResult(HubCommandResult.Invalid("Playback data is out of range."));

            data = (int)Math.Round(time.Value<double>(), MidpointRounding.AwayFromZero);
        }

        HubCommandResult? dataError = ValidatePlaybackData(command, data);
        if (dataError is not null)
            return Task.FromResult(dataError);

        return HubCommandResult.ExecuteAsync(() => PlaybackCoreAsync(command, data), _logger);
    }

    private async Task PlaybackCoreAsync(string? command, object? data = null)
    {
        User? user = _users.GetUser(_caller.UserId);
        if (user is null)
            return;

        if (string.IsNullOrEmpty(command))
        {
            _logger.LogWarning(
                "{Name}: [VideoHub.PlaybackCommand] ignored — command was null/empty",
                user.Name
            );
            return;
        }

        if (!_parts.StateManager.TryGetValue(user.Id, out VideoPlayerState? state))
        {
            await _parts.PlaybackService.UpdatePlaybackState(user, null);
            return;
        }

        _parts.ConnectedClients.Clients.TryGetValue(_caller.ConnectionId, out Client? device);

        await _parts.CommandHandler.HandleCommand(user, command, data, state, device);

        if (state.DeviceId == null)
            if (device is not null)
            {
                state.DeviceId = device.DeviceId;
                state.VolumePercentage = device.VolumePercent ?? Device.DefaultVolumePercent;
            }

        await _parts.PlaybackService.UpdatePlaybackState(user, state);
    }

    private static HubCommandResult? ValidateProgressRequest(VideoProgressRequest? request)
    {
        if (request is null)
            return HubCommandResult.Invalid("Progress request is required.");
        if (
            request.PlaylistType
                is not (
                    MediaTypes.MovieMediaType
                    or MediaTypes.TvMediaType
                    or MediaTypes.CollectionMediaType
                    or MediaTypes.SpecialMediaType
                )
            || request.Time < 0
            || request.Time > int.MaxValue / 1000
        )
            return HubCommandResult.Invalid("Progress request is out of range.");
        if (request.PlaylistType is not MediaTypes.SpecialMediaType && request.TmdbId <= 0)
            return HubCommandResult.Invalid("Media id is required.");
        if (
            request.PlaylistType is MediaTypes.SpecialMediaType
            && request.SpecialId is null
            && request.TmdbId <= 0
        )
            return HubCommandResult.Invalid("Special id is required.");
        return null;
    }

    private static HubCommandResult? ValidatePlaybackData(string command, object? data)
    {
        if (
            command
            is not (
                "seek"
                or "forward"
                or "backward"
                or "volume"
                or "item"
                or "audio"
                or "caption"
                or "quality"
            )
        )
            return null;

        object? value = data switch
        {
            JValue token => token.Value,
            _ => data,
        };
        string? raw = Convert.ToString(value, CultureInfo.InvariantCulture);
        if (raw is null && command is "forward" or "backward")
            raw = "10";
        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number))
            return HubCommandResult.Invalid("Playback data must be an integer.");

        if (
            command is "volume" && number is < 0 or > 100
            || command is "seek" or "forward" or "backward"
                && number is < 0 or > int.MaxValue / 1000
            || command is "item" && number < 0
            || command is "audio" or "caption" or "quality" && number < -1
        )
            return HubCommandResult.Invalid("Playback data is out of range.");
        return null;
    }
}
