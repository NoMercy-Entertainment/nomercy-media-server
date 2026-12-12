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

using Newtonsoft.Json.Linq;
using NoMercy.Api.Services.Playback;
using NoMercy.Api.Services.Video;
using NoMercy.Authorization;

namespace NoMercy.Api.Hubs;

public partial class VideoHub
{
    private VideoPlaybackCommands Commands() =>
        new(
            new(
                ConnectedClients,
                ActivityLogger,
                _clientMessenger,
                _videoPlaybackService,
                _videoPlayerStateManager,
                _videoPlaylistManager,
                _commandHandler,
                _castTokenService,
                _busRegistry,
                _castPanelWakeLauncher,
                _userDataRepository,
                _videoFileRepository,
                _networkDiscovery
            ),
            UserCacheService,
            _logger,
            PlaybackCallers.Of(this, _httpContextAccessor)
        );

    public Task<HubCommandResult> SetTime(VideoProgressRequest request) =>
        Commands().SetTime(request);

    public Task<HubCommandResult> RemoveWatched(VideoProgressRequest request) =>
        Commands().RemoveWatched(request);

    public Task<HubCommandResult> StartPlaybackCommand(
        string? type,
        dynamic? listId,
        int? itemId
    ) => Commands().StartPlaybackCommand(type, (object?)listId, itemId);

    public VideoPlayerState? GetStateCommand() => Commands().GetStateCommand();

    public Task<HubCommandResult> PlaybackCommand(string? command, object? data = null) =>
        Commands().PlaybackCommand(command, data);

    public Task<HubCommandResult> ChangeDeviceCommand(string? deviceId) =>
        Commands().ChangeDeviceCommand(deviceId);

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

        return (delivered > 0) switch
        {
            true => HubCommandResult.Success(),
            false => HubCommandResult.NotFound("Device is not connected."),
        };
    }

    // The hub protocol delivers a loose value as a JValue; a direct call passes the plain value.
    private static bool IsValidCastDeviceData(string command, object? data)
    {
        object? value = data switch
        {
            JValue json => json.Value,
            _ => data,
        };

        return command switch
        {
            "seek" => value is int or long or float or double
                && Convert.ToDouble(value) is >= 0 and <= int.MaxValue / 1000,
            "audio" or "subtitle" => value is string { Length: <= 16 },
            "item" => value is int or long && Convert.ToInt64(value) is >= 0 and <= 100_000,
            _ => true,
        };
    }
}
