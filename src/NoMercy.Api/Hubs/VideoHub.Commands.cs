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

using NoMercy.Api.Services.Playback;
using NoMercy.Api.Services.Video;

namespace NoMercy.Api.Hubs;

public partial class VideoHub
{
    private VideoPlaybackCommands Commands() =>
        new(_parts, UserCacheService, _logger, PlaybackCallers.Of(this, _httpContextAccessor));

    public Task<HubCommandResult> SetTime(VideoProgressRequest request) =>
        Commands().SetTime(request);

    public Task<HubCommandResult> RemoveWatched(VideoProgressRequest request) =>
        Commands().RemoveWatched(request);

    public Task<HubCommandResult> StartPlaybackCommand(
        string? type,
        dynamic? listId,
        int? itemId
    ) => Commands().StartPlaybackCommand(type, (object?)listId, itemId);

    public Task<HubCommandResult> PlaybackCommand(string? command, object? data = null) =>
        Commands().PlaybackCommand(command, data);

    public VideoPlayerState? GetStateCommand() => Commands().GetStateCommand();

    public Task<HubCommandResult> ChangeDeviceCommand(string? deviceId) =>
        Commands().ChangeDeviceCommand(deviceId);

    public Task<HubCommandResult> CastDeviceCommand(CastDeviceCommandRequest request) =>
        Commands().CastDeviceCommand(request);
}
