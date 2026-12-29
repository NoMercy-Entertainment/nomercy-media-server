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
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json.Linq;
using NoMercy.Api.DTOs.Media;
using NoMercy.Api.Hubs.Shared;
using NoMercy.Api.Services.Cast;
using NoMercy.Api.Services.Video;
using NoMercy.Authorization;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Users;
using NoMercy.Networking.Cast;
using NoMercy.Networking.Http;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Extensions;
using NoMercy.NmSystem.Information;
using NoMercy.Setup.Cast;

namespace NoMercy.Api.Hubs;

public partial class VideoHub
{
    // A control press for a casting device (the web receiver): relayed to that one device of the
    // caller's own user. It changes no player state or saved preference on the server.
    public async Task<HubCommandResult> CastDeviceCommand(CastDeviceCommandRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.DeviceId))
            return HubCommandResult.Invalid("Device id is required.");
        if (!CastDeviceCommandRequest.Known.Contains(request.Command, StringComparer.Ordinal))
            return HubCommandResult.Invalid("Unknown cast device command.");
        if (!IsValidCastDeviceData(request.Command, request.Data))
            return HubCommandResult.Invalid("Cast device command data is out of range.");
        if (UserCacheService.GetUser(Context.User.UserId()) is null)
            return HubCommandResult.Forbidden("Caller is not available.");

        int delivered = await _clientMessenger.SendToDevice(
            "CastDeviceCommand",
            "videoHub",
            Context.User.UserId(),
            request.DeviceId,
            new CastDeviceCommandRequest
            {
                DeviceId = request.DeviceId,
                Command = request.Command,
                Data = request.Data,
            }
        );

        return delivered > 0
            ? HubCommandResult.Success()
            : HubCommandResult.NotFound("Device is not connected.");
    }

    // The hub protocol delivers a loose value as a JValue; a direct call passes the plain value.
    private static bool IsValidCastDeviceData(string command, object? data)
    {
        object? value = data is JValue json ? json.Value : data;

        return command switch
        {
            "seek" => value is int or long or float or double
                && Convert.ToDouble(value) is >= 0 and <= int.MaxValue / 1000,
            "audio" or "subtitle" => value is string { Length: <= 16 },
            "item" => value is int or long && Convert.ToInt64(value) is >= 0 and <= 100_000,
            _ => true,
        };
    }

    public async Task<HubCommandResult> SetTime(VideoProgressRequest request)
    {
        HubCommandResult? error = ValidateProgressRequest(request);
        if (error is not null)
            return error;
        if (request.VideoId == Ulid.Empty)
            return HubCommandResult.Invalid("Video id is required.");
        if (UserCacheService.GetUser(Context.User.UserId()) is null)
            return HubCommandResult.Forbidden("Caller is not available.");

        try
        {
            if (!await _videoFileRepository.ExistsAsync(request.VideoId))
                return HubCommandResult.NotFound("Video was not found.");
            return await SetTimeCoreAsync(request);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Could not set video time");
            return HubCommandResult.Failed();
        }
    }

    private async Task<HubCommandResult> SetTimeCoreAsync(VideoProgressRequest request)
    {
        Guid userId = Context.User.UserId();

        User? user = UserCacheService.Users.FirstOrDefault(x => x.Id.Equals(userId));

        if (user is null)
            return HubCommandResult.Forbidden("Caller is not available.");

        _videoPlayerStateManager.TryGetValue(user.Id, out VideoPlayerState? playerState);
        bool staleCopy =
            playerState is not null && IsNotThePlayer(user.Id, playerState, request.VideoId);

        // Only the active device owns the clock; a passive device's report never moves it.
        if (playerState is not null && ReportsFromActiveDevice(playerState))
        {
            await _videoPlaybackService.ApplyClientProgress(user, playerState, request.Time * 1000);
            AdoptReportedAudio(playerState, request.Audio);
        }

        if (!staleCopy)
            await _userDataRepository.UpsertWatchProgressAsync(
                new(
                    user.Id,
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

        await RelayCastDeviceStateAsync(user.Id, request);

        return staleCopy
            ? HubCommandResult.Dropped(HubCommandResult.NotThePlayer)
            : HubCommandResult.Success();
    }

    // Another device plays this very item, so the caller's time is a copy of an older one.
    private bool IsNotThePlayer(Guid userId, VideoPlayerState state, Ulid videoId) =>
        state.CurrentItem?.VideoId == videoId
        && ReachableActiveDevice(userId, state) is not null
        && !ReportsFromActiveDevice(state)
        && !ReportsFromReleasedDevice(state);

    private bool ReportsFromReleasedDevice(VideoPlayerState state) =>
        ConnectedClients.Clients.TryGetValue(Context.ConnectionId, out Client? caller)
        && state.WasJustReleasedBy(caller.DeviceId);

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
        if (!ConnectedClients.Clients.TryGetValue(Context.ConnectionId, out Client? caller))
            return;

        bool? playState =
            _videoPlayerStateManager.TryGetValue(userId, out VideoPlayerState? playerState)
            && ReportsFromActiveDevice(playerState)
                ? playerState.PlayState
                : null;

        await _clientMessenger.SendToOthers(
            "CastDeviceState",
            "videoHub",
            userId,
            Context.ConnectionId,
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
        && ConnectedClients.Clients.TryGetValue(Context.ConnectionId, out Client? caller)
        && caller.DeviceId.Equals(state.DeviceId, StringComparison.OrdinalIgnoreCase);

    public async Task<HubCommandResult> RemoveWatched(VideoProgressRequest request)
    {
        HubCommandResult? error = ValidateProgressRequest(request);
        if (error is not null)
            return error;

        try
        {
            int removed = await RemoveWatchedCoreAsync(request);
            return removed > 0
                ? HubCommandResult.Success()
                : HubCommandResult.NotFound("Watched item was not found.");
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Could not remove watched item");
            return HubCommandResult.Failed();
        }
    }

    private async Task<int> RemoveWatchedCoreAsync(VideoProgressRequest request)
    {
        string? guid = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(guid, out Guid userId))
            return 0;

        User? user = UserCacheService.Users.FirstOrDefault(x => x.Id.Equals(userId));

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
        Ulid? ulidId =
            request.PlaylistType == MediaTypes.SpecialMediaType ? request.SpecialId : null;

        return await _userDataRepository.RemoveForItemAsync(
            user.Id,
            request.PlaylistType,
            intId,
            ulidId
        );
    }

    public Task<HubCommandResult> StartPlaybackCommand(string? type, dynamic? listId, int? itemId)
    {
        if (
            string.IsNullOrWhiteSpace(type)
            || type
                is not (
                    MediaTypes.MovieMediaType
                    or MediaTypes.TvMediaType
                    or MediaTypes.CollectionMediaType
                    or MediaTypes.SpecialMediaType
                )
            || listId is null
            || itemId is <= 0
        )
            return Task.FromResult(
                HubCommandResult.Invalid("Playback type or item id is invalid.")
            );

        // Clients send the list id as a string or a JSON number (a long); the
        // playlist lookup parses text, so normalize both here.
        string listIdText = Convert.ToString((object)listId, CultureInfo.InvariantCulture) ?? "";
        if (string.IsNullOrWhiteSpace(listIdText))
            return Task.FromResult(HubCommandResult.Invalid("Playback list id is invalid."));

        return HubCommandResult.ExecuteAsync(
            () => StartPlaybackCoreAsync(type, listIdText, itemId),
            _logger
        );
    }

    private async Task StartPlaybackCoreAsync(string? type, dynamic? listId, int? itemId)
    {
        User? user = UserCacheService.GetUser(Context.User.UserId());
        if (user is null)
            return;

        if (string.IsNullOrEmpty(type) || listId is null)
        {
            _logger.LogWarning(
                "{Name}: [VideoHub.StartPlaybackCommand] ignored — null arg (type='{Null}', listId={Set})",
                user.Name,
                type ?? "<null>",
                (listId is null ? "<null>" : "set")
            );
            return;
        }

        string language = GetLanguageFromContext();
        string country = GetCountryFromContext();
        VideoPlaylistResponseDto? playbackItem = null;

        try
        {
            dynamic? playlistResult = await _videoPlaylistManager.GetPlaylist(
                user.Id,
                type,
                listId,
                itemId,
                language,
                country
            );
            playbackItem = playlistResult.Item1;

            await HandlePlaybackState(
                user,
                type,
                listId,
                playlistResult.Item1,
                playlistResult.Item2
            );
        }
        catch (ArgumentException ex)
        {
            _logger.LogInformation(
                "Invalid playlist type for {Title} ({ItemId}): {Message}",
                playbackItem?.Title,
                playbackItem?.Id ?? itemId,
                ex.Message
            );

            User? user2 = UserCacheService.GetUser(Context.User.UserId());
            if (user2 is not null)
            {
                ConnectedClients.Clients.TryGetValue(Context.ConnectionId, out Client? client2);
                Ulid deviceId2 = client2?.Id ?? Ulid.Empty;
                try
                {
                    await ActivityLogger.LogFailureAsync(
                        "failure.playback_start",
                        user2.Id,
                        deviceId2,
                        errorCode: ex.GetType().Name,
                        message: $"Playback start failed for {playbackItem?.Title ?? "<unknown>"} (item {playbackItem?.Id ?? itemId}): {ex.Message}"
                    );
                }
                catch (Exception logEx)
                {
                    _logger.LogWarning(
                        "Failed to log failure.playback_start: {Message}",
                        logEx.Message
                    );
                }
            }
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Error in StartPlaybackCommand for {Title} ({ItemId})",
                playbackItem?.Title,
                playbackItem?.Id ?? itemId
            );

            User? user2 = UserCacheService.GetUser(Context.User.UserId());
            if (user2 is not null)
            {
                ConnectedClients.Clients.TryGetValue(Context.ConnectionId, out Client? client2);
                Ulid deviceId2 = client2?.Id ?? Ulid.Empty;
                try
                {
                    await ActivityLogger.LogFailureAsync(
                        "failure.playback_start",
                        user2.Id,
                        deviceId2,
                        errorCode: ex.GetType().Name,
                        message: $"Playback start failed for {playbackItem?.Title ?? "<unknown>"} (item {playbackItem?.Id ?? itemId}): {ex.Message}"
                    );
                }
                catch (Exception logEx)
                {
                    _logger.LogWarning(
                        "Failed to log failure.playback_start: {Message}",
                        logEx.Message
                    );
                }
            }
            throw;
        }
    }

    private async Task HandlePlaybackState(
        User user,
        string type,
        dynamic listId,
        VideoPlaylistResponseDto item,
        List<VideoPlaylistResponseDto> playlist
    )
    {
        VideoPlayerState? playerState = _videoPlayerStateManager.GetState(user.Id);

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
        Metadata? metadata = await _videoFileRepository.GetMetadataAsync(item.VideoId);
        User? userPreference = await _userDataRepository.GetWithPlaybackPreferencesAsync(user.Id);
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
            videoPlayerState.VolumePercentage =
                activeDevice.VolumePercent ?? Device.DefaultVolumePercent;
        }

        _videoPlayerStateManager.UpdateState(user.Id, videoPlayerState);
        await _videoPlaybackService.UpdatePlaybackState(user, videoPlayerState);
        await _videoPlaybackService.PublishStartedEventAsync(user.Id, videoPlayerState);

        try
        {
            await ActivityLogger.LogPlaybackAsync(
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

    private Device GetCallingDevice() => ConnectedClients.Clients[Context.ConnectionId];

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
        await _videoPlaybackService.UpdatePlaybackState(user, state);
        await _videoPlaybackService.PublishStartedEventAsync(user.Id, state);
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
        await _videoPlaybackService.UpdatePlaybackState(user, state);
        await _videoPlaybackService.PublishStartedEventAsync(user.Id, state);

        Device device = GetCallingDevice();
        try
        {
            await ActivityLogger.LogPlaybackAsync(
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

    private void UpdateDeviceInfo(VideoPlayerState state)
    {
        if (!ConnectedClients.Clients.TryGetValue(Context.ConnectionId, out Client? device))
            return;
        if (ReachableActiveDevice(Context.User.UserId(), state) is not null)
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
        return ConnectedClients
            .ConnectionsFor(userId, "videoHub")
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
        User? user = UserCacheService.GetUser(Context.User.UserId());
        if (user is null)
            return null;

        _videoPlayerStateManager.TryGetValue(user.Id, out VideoPlayerState? playerState);
        if (playerState is null)
            return null;

        return playerState;
    }

    public Task<HubCommandResult> PlaybackCommand(string? command, object? data = null)
    {
        if (
            string.IsNullOrWhiteSpace(command)
            || !new[]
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
            }.Contains(command, StringComparer.Ordinal)
        )
            return Task.FromResult(HubCommandResult.Invalid("Unknown playback command."));

        if (command == "seek" && data is JObject seek)
        {
            JToken? time = seek["time"];
            if (
                time?.Type is not (JTokenType.Integer or JTokenType.Float)
                || !double.IsFinite(time.Value<double>())
                || Math.Abs(time.Value<double>()) > int.MaxValue / 1000
            )
                return Task.FromResult(HubCommandResult.Invalid("Playback data is out of range."));

            data = (int)Math.Round(time.Value<double>(), MidpointRounding.AwayFromZero);
        }

        HubCommandResult? dataError = ValidatePlaybackData(command, data);
        if (dataError is not null)
            return Task.FromResult(dataError);

        return HubCommandResult.ReportAsync(() => PlaybackCoreAsync(command, data), _logger);
    }

    private async Task<HubCommandResult> PlaybackCoreAsync(string? command, object? data = null)
    {
        User? user = UserCacheService.GetUser(Context.User.UserId());
        if (user is null)
            return HubCommandResult.Forbidden("Caller is not available.");

        if (string.IsNullOrEmpty(command))
        {
            _logger.LogWarning(
                "{Name}: [VideoHub.PlaybackCommand] ignored — command was null/empty",
                user.Name
            );
            return HubCommandResult.Invalid("Playback command is required.");
        }

        if (!_videoPlayerStateManager.TryGetValue(user.Id, out VideoPlayerState? state))
        {
            await _videoPlaybackService.UpdatePlaybackState(user, null);
            return HubCommandResult.Dropped(HubCommandResult.NoSession);
        }

        ConnectedClients.Clients.TryGetValue(Context.ConnectionId, out Client? device);

        // A stopped session has nothing to give back.
        if (command.Equals("stop", StringComparison.OrdinalIgnoreCase))
            _videoPlayerStateManager.HandOvers.Void(user.Id);

        await _commandHandler.HandleCommand(user, command, data, state, device);

        // A stop releases the device. Its sender must not become the active device,
        // or the next start on the TV plays on the phone.
        if (state.DeviceId is null && command != "stop" && device is not null)
        {
            state.DeviceId = device.DeviceId;
            state.VolumePercentage = device.VolumePercent ?? Device.DefaultVolumePercent;
        }

        await _videoPlaybackService.UpdatePlaybackState(user, state);
        return HubCommandResult.Success();
    }

    public async Task<HubCommandResult> ChangeDeviceCommand(string? deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
            return HubCommandResult.Invalid("Device id is required.");

        User? user = UserCacheService.GetUser(Context.User.UserId());
        if (user is null)
            return HubCommandResult.Forbidden("Caller is not available.");

        try
        {
            (List<Device> connectedDevices, _) = await _busRegistry.WithOwnedTvsAsync(
                user.Id,
                Devices()
            );
            if (
                !connectedDevices.Any(device =>
                    device.DeviceId.Equals(deviceId, StringComparison.OrdinalIgnoreCase)
                )
            )
                return HubCommandResult.NotFound("Device was not found for this user.");

            return await ChangeDeviceCoreAsync(deviceId, connectedDevices);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Could not change video device");
            return HubCommandResult.Failed();
        }
    }

    private async Task<HubCommandResult> ChangeDeviceCoreAsync(
        string? deviceId,
        List<Device> connectedDevices
    )
    {
        User? user = UserCacheService.GetUser(Context.User.UserId());
        if (user is null)
            return HubCommandResult.Forbidden("Caller is not available.");

        if (string.IsNullOrEmpty(deviceId))
        {
            _logger.LogWarning(
                "{Name}: [VideoHub.ChangeDeviceCommand] ignored — deviceId was null/empty",
                user.Name
            );
            return HubCommandResult.Invalid("Device id is required.");
        }

        // Extend connected-device list with owned TVs from the Devices table —
        // mirrors MusicHub.MusicDevicesAsync. Without this, the picker can't
        // hand video off to a sleeping TV. Live MusicHub clients are merged
        // with registered TV devices (online or not).
        await _clientMessenger.SendTo(
            "ConnectedDevicesState",
            "videoHub",
            user.Id,
            connectedDevices
        );

        // TV-target branch: when handing off video to a TV, mint a cast session
        // bundle and LAUNCH the receiver. Mirrors MusicHub.ChangeDeviceCommand.
        // Cast Connect routes APK-installed TVs to the native APK and Web-only
        // TVs to cast.nomercy.tv — both consume customData.
        Device? targetTv = connectedDevices.FirstOrDefault(d =>
            d.DeviceId.Equals(deviceId, StringComparison.OrdinalIgnoreCase) && d.Type == "tv"
        );

        // A TV only ever seen from outside this network has no address a Cast LAUNCH could
        // reach, so the panel wake is skipped — never the handoff itself, which is what the
        // rest of this method performs.
        string? targetIp = targetTv is null ? null : _busRegistry.ResolveCastAddress(targetTv);

        CastHandoverOrigin origin = CaptureVideoOrigin(user.Id);
        Task<CastLaunchOutcome>? launch = null;

        if (targetTv is not null && targetIp is null)
        {
            _logger.LogWarning(
                "No LAN address recorded for TV {DeviceId} — skipping panel wake",
                deviceId
            );
            launch = Task.FromResult(CastLaunchOutcome.NoAddress);
        }

        // A running web receiver swallows a repeat LAUNCH by restarting, which drops the playing item.
        // A hub client can linger after its receiver closed, so the TV itself is asked.
        VideoPlayerState? currentState = _videoPlayerStateManager.GetState(user.Id);
        bool receiverRunning =
            targetTv is not null
            && targetIp is not null
            && ReceiverAlreadyPlaysItem(currentState, deviceId, receiverRunning: true)
            && await _castPanelWakeLauncher.IsReceiverRunningAsync(targetIp);
        bool receiverAlreadyPlays = ReceiverAlreadyPlaysItem(
            currentState,
            deviceId,
            receiverRunning
        );

        if (receiverAlreadyPlays)
            _logger.LogInformation(
                "Cast launch skipped: {DeviceId} already plays the item user={User}",
                deviceId,
                UserLogText.Of(user)
            );

        if (targetTv is not null && targetIp is not null && !receiverAlreadyPlays)
        {
            Ulid targetUlid = targetTv.Id;
            string serverIdString = Info.DeviceId.ToString();
            string serverUrl = CastLaunchOrigin.ServerUrl(_networkDiscovery);
            string locale = CastLaunchOrigin.SenderLocale(
                _httpContextAccessor.HttpContext?.Request.Headers.AcceptLanguage.ToString()
            );
            CastIntent intent = ResolveVideoIntent(user.Id);
            string? callerBearer = CallerBearer.From(Context);
            bool targetHasApp = CastAppPresence.HasApp(
                _busRegistry.AppSeenAt(targetTv.Id),
                DateTime.UtcNow,
                onDeviceBus: _busRegistry.IsOnline(targetTv.Id)
            );

            // A handoff always wakes the panel, so the target is treated as cold.
            // Not awaited: a Cast launch takes seconds and must not hold up the handoff.
            launch = _castPanelWakeLauncher.LaunchIfColdAsync(
                targetIsLive: false,
                targetIp,
                // Not "a hub connection with this device id": the web receiver on a TV without
                // the app connects with the same id, and a Cast Connect launch then drops its video.
                useAndroidReceiver: targetHasApp,
                resolveLaunchData: () =>
                    _castTokenService.MintAsync(
                        callerBearer: callerBearer,
                        userId: user.Id,
                        serverId: serverIdString,
                        serverUrl: serverUrl,
                        deviceId: targetUlid,
                        intent: intent,
                        clientLocale: locale,
                        deviceFingerprint: targetTv.DeviceId,
                        deviceName: targetTv.CustomName ?? targetTv.Name
                    ),
                isAppOnlineNow: () => _busRegistry.IsAppConnected(targetTv),
                targetHasApp: targetHasApp
            );
        }

        // Every pick voids the wait of the pick before it.
        CastHandover? handover = null;
        if (launch is null)
            _videoPlayerStateManager.HandOvers.Void(user.Id);
        else
            handover = _videoPlayerStateManager.HandOvers.Begin(user.Id, origin, deviceId);

        if (_videoPlayerStateManager.TryGetValue(user.Id, out VideoPlayerState? playerState))
        {
            _logger.LogInformation(
                "Active video device changed user={User} from={From} to={To}",
                UserLogText.Of(user),
                playerState.DeviceId,
                deviceId
            );
            playerState.DeviceId = deviceId;
        }
        else
        {
            _logger.LogInformation(
                "Video device {DeviceId} chosen user={User} without playback: no playback was moved",
                deviceId,
                UserLogText.Of(user)
            );
            VideoPlayerState claimed = VideoPlayerStateFactory.CreateClaimed(
                deviceId,
                connectedDevices
                    .FirstOrDefault(d =>
                        d.DeviceId.Equals(deviceId, StringComparison.OrdinalIgnoreCase)
                    )
                    ?.VolumePercent
                    ?? Device.DefaultVolumePercent
            );
            _videoPlayerStateManager.UpdateState(user.Id, claimed);
            await _videoPlaybackService.UpdatePlaybackState(user, claimed);
            if (launch is not null && targetTv is not null && handover is not null)
                _ = FinishVideoLaunchAsync(launch, user, targetTv, deviceId, handover);
            return HubCommandResult.NoPlaybackMoved();
        }

        EventPayload<BroadcastEventPayload<VideoEventType>> payload = new()
        {
            Events =
            [
                new()
                {
                    DeviceBroadcastStatus = new()
                    {
                        Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                        BroadcastStatus = VideoEventType.BroadcastUnavailable,
                        DeviceId = deviceId,
                    },
                },
            ],
        };

        await _clientMessenger.SendTo("ChangeDevice", "videoHub", user.Id, payload);

        // Last, so a launch that fails at once undoes a finished hand-over.
        if (launch is not null && targetTv is not null && handover is not null)
            _ = FinishVideoLaunchAsync(launch, user, targetTv, deviceId, handover);

        return HubCommandResult.Success();
    }

    internal static bool ReceiverAlreadyPlaysItem(
        VideoPlayerState? state,
        string deviceId,
        bool receiverRunning
    ) =>
        receiverRunning
        && state?.CurrentItem is not null
        && state.PlayState
        && string.Equals(state.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase);

    private void LogVideoCastLaunch(string deviceId, string user, CastLaunchOutcome outcome)
    {
        _logger.Log(
            outcome switch
            {
                CastLaunchOutcome.Launched => LogLevel.Information,
                CastLaunchOutcome.Failed => LogLevel.Error,
                _ => LogLevel.Warning,
            },
            "Video cast launch to {DeviceId} user={User}: {Outcome}",
            deviceId,
            user,
            outcome
        );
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

        object? value = data is JValue token ? token.Value : data;
        string? raw = Convert.ToString(value, CultureInfo.InvariantCulture);
        if (raw is null && command is "forward" or "backward")
            raw = "10";
        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number))
            return HubCommandResult.Invalid("Playback data must be an integer.");

        if (
            command is "volume" && number is < 0 or > 100
            || command is "seek" && number is < -(int.MaxValue / 1000) or > int.MaxValue / 1000
            || command is "forward" or "backward" && number is < 0 or > int.MaxValue / 1000
            || command is "item" && number < 0
            || command is "audio" or "caption" or "quality" && number < -1
        )
            return HubCommandResult.Invalid("Playback data is out of range.");
        return null;
    }
}
