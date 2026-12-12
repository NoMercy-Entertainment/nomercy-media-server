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
using NoMercy.Api.DTOs.Media;
using NoMercy.Api.Hubs;
using NoMercy.Database.Models.Users;
using NoMercy.Networking.Http;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Api.Services.Video;

public sealed partial class VideoPlaybackCommands
{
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
        User? user = _users.GetUser(_caller.UserId);
        if (user is null)
            return;

        if (string.IsNullOrEmpty(type) || listId is null)
        {
            LogIgnoredStart(user, type, (object?)listId);
            return;
        }

        await StartPlaylistAsync(user, type, (object)listId, itemId);
    }

    private void LogIgnoredStart(User user, string? type, object? listId) =>
        _logger.LogWarning(
            "{Name}: [VideoHub.StartPlaybackCommand] ignored — null arg (type='{Null}', listId={Set})",
            user.Name,
            type ?? "<null>",
            listId switch
            {
                null => "<null>",
                _ => "set",
            }
        );

    private async Task StartPlaylistAsync(User user, string type, object listId, int? itemId)
    {
        VideoPlaylistResponseDto? playbackItem = null;

        try
        {
            dynamic playlistResult = await LoadPlaylistAsync(user, type, listId, itemId);
            playbackItem = playlistResult.Item1;

            await HandlePlaybackState(
                user,
                type,
                listId,
                playlistResult.Item1,
                playlistResult.Item2
            );
        }
        catch (Exception ex)
        {
            LogStartError(ex, playbackItem, itemId);
            await LogStartFailureActivityAsync(ex, playbackItem, itemId);
            throw;
        }
    }

    private async Task<dynamic> LoadPlaylistAsync(
        User user,
        string type,
        object listId,
        int? itemId
    ) =>
        await _parts.PlaylistManager.GetPlaylist(
            user.Id,
            type,
            listId,
            itemId,
            _caller.Language,
            _caller.Country
        );

    private void LogStartError(Exception ex, VideoPlaylistResponseDto? item, int? itemId)
    {
        if (ex is ArgumentException)
        {
            _logger.LogInformation(
                "Invalid playlist type for {Title} ({ItemId}): {Message}",
                item?.Title,
                item?.Id ?? itemId,
                ex.Message
            );
            return;
        }

        _logger.LogError(
            ex,
            "Error in StartPlaybackCommand for {Title} ({ItemId})",
            item?.Title,
            item?.Id ?? itemId
        );
    }

    private async Task LogStartFailureActivityAsync(
        Exception ex,
        VideoPlaylistResponseDto? item,
        int? itemId
    )
    {
        User? user = _users.GetUser(_caller.UserId);
        if (user is null)
            return;

        _parts.ConnectedClients.Clients.TryGetValue(_caller.ConnectionId, out Client? client);
        try
        {
            await _parts.ActivityLogger.LogFailureAsync(
                "failure.playback_start",
                user.Id,
                client?.Id ?? Ulid.Empty,
                errorCode: ex.GetType().Name,
                message: $"Playback start failed for {item?.Title ?? "<unknown>"} (item {item?.Id ?? itemId}): {ex.Message}"
            );
        }
        catch (Exception logEx)
        {
            _logger.LogWarning("Failed to log failure.playback_start: {Message}", logEx.Message);
        }
    }
}
