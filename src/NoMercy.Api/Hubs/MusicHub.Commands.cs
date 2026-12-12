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

using NoMercy.Api.DTOs.Music;
using NoMercy.Api.Services.Music;
using NoMercy.Api.Services.Playback;
using NoMercy.Authorization;

namespace NoMercy.Api.Hubs;

public partial class MusicHub
{
    private MusicPlaybackCommands Commands() =>
        new(_parts, UserCacheService, _logger, PlaybackCallers.Of(this, _httpContextAccessor));

    public Task<HubCommandResult> StartPlaybackCommand(string? type, Guid? listId, Guid? trackId) =>
        Commands().StartPlaybackCommand(type, listId, trackId);

    public MusicPlayerState? GetStateCommand() => Commands().GetStateCommand();

    public Task<HubCommandResult> PlaybackCommand(string? command, object? data = null) =>
        Commands().PlaybackCommand(command, data);

    public Task<HubCommandResult> CurrentTimeCommand(int? time) =>
        Commands().CurrentTimeCommand(time);

    public Task<HubCommandResult> ReportPositionCommand(int? positionMs) =>
        Commands().ReportPositionCommand(positionMs);

    public Task<HubCommandResult> ReportPositionAtCommand(int? positionMs, long? capturedAtMs) =>
        Commands().ReportPositionAtCommand(positionMs, capturedAtMs);

    public Task<HubCommandResult> CurrentTimeForItemCommand(double? seconds, string? itemId) =>
        Commands().CurrentTimeForItemCommand(seconds, itemId);

    public Task<HubCommandResult> ReportPositionForItemCommand(long? positionMs, string? itemId) =>
        Commands().ReportPositionForItemCommand(positionMs, itemId);

    public long GetServerTime() => Commands().GetServerTime();

    public Task<HubCommandResult> CrossfadeStartCommand(int? fadeDurationMs) =>
        Commands().CrossfadeStartCommand(fadeDurationMs);

    public Task<HubCommandResult> CrossfadeCompleteCommand(Guid? newTrackId) =>
        Commands().CrossfadeCompleteCommand(newTrackId);

    public Task<HubCommandResult> CrossfadeCompleteAtCommand(Guid? newTrackId, int? positionMs) =>
        Commands().CrossfadeCompleteAtCommand(newTrackId, positionMs);

    public Task<HubCommandResult> ChangeDeviceCommand(string? deviceId) =>
        Commands().ChangeDeviceCommand(deviceId);

    public Task<HubCommandResult> ChangeVolumeCommand(int? volume) =>
        Commands().ChangeVolumeCommand(volume);

    public Task<HubCommandResult> SetDeviceVolumeCommand(string? deviceId, int? volume) =>
        Commands().SetDeviceVolumeCommand(deviceId, volume);
}
