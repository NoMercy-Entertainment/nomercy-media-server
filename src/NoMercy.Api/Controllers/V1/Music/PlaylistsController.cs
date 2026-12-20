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

using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using NoMercy.Api.DTOs.Common;
using NoMercy.Api.DTOs.Media.Components;
using NoMercy.Api.DTOs.Music;
using NoMercy.Authorization;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Queries.Music;
using NoMercy.Events;
using NoMercy.Events.Music;
using NoMercy.MediaProcessing.Images;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Api.Controllers.V1.Music;

[ApiController]
[ApiVersion(1.0)]
[Tags("Music Playlists")]
[Authorize(Policy = MediaPermissionKeys.MusicRead)]
[Route("api/v{version:apiVersion}/music/playlists", Order = 3)]
public class PlaylistsController(
    ILogger<PlaylistsController> logger,
    IMusicRepository musicRepository,
    IEventBus eventBus,
    IJobDispatcher jobDispatcher,
    IMusicCoverStore coverStore
) : MusicEntityController(logger, musicRepository, eventBus, jobDispatcher, coverStore)
{
    private const string UpdatedMessage = "Playlist updated successfully";

    [HttpGet]
    public Task<IActionResult> Index() =>
        WithMusicReadAsync(async userId =>
        {
            List<PlaylistCardDto> playlistCards = await MusicRepository.GetPlaylistCardsAsync(
                userId
            );

            ComponentEnvelope response = Component
                .Grid()
                .WithItems(playlistCards.Select(Component.CoverOrGroupCard));

            return Ok(ComponentResponse.From(response));
        });

    [HttpGet]
    [Route("{id:guid}")]
    public Task<IActionResult> Show(Guid id) =>
        WithMusicReadAsync(async userId =>
        {
            Playlist? playlist = await MusicRepository.GetPlaylistAsync(userId, id);

            if (playlist == null)
                return NotFoundResponse("Playlist not found");

            string language = Language();

            QueueMissingColorPalette("playlist", playlist.Id, playlist._colorPalette);

            return Ok(new PlaylistResponseDto { Data = new(playlist, language) });
        });

    [HttpPost]
    [Authorize(Policy = MediaPermissionKeys.PlaylistsManage)]
    public async Task<IActionResult> Create([FromBody] CreatePlaylistRequestDto request)
    {
        Guid userId = User.UserId();

        if (await MusicRepository.PlaylistNameExistsAsync(request.Name, userId))
            return ConflictResponse("You already have a playlist with that name");

        Playlist newPlaylist = new()
        {
            Name = request.Name,
            Description = request.Description,
            UserId = userId,
        };

        if (
            request.Cover is not null
            && await AttachCoverAsync(newPlaylist, request.Cover) is { } refusal
        )
            return refusal;

        Logger.LogInformation("{Playlist}", newPlaylist);

        await MusicRepository.CreatePlaylistAsync(newPlaylist, request.Tracks);

        Playlist? playlist = await MusicRepository.GetPlaylistByNameAsync(request.Name, userId);

        await PublishRefreshAsync("music-playlists");
        await PlaylistChangedAsync(newPlaylist.Id);

        return Ok(new StatusResponseDto<Playlist?> { Data = playlist, Status = "ok" });
    }

    private Task PlaylistChangedAsync(Guid id) =>
        EventBus.PublishAsync(
            new MusicPlaylistChangedEvent { UserId = User.UserId(), PlaylistId = id }
        );

    private async Task<IActionResult?> AttachCoverAsync(Playlist playlist, string dataUri)
    {
        (SavedMusicCover? saved, IActionResult? refusal) = await SaveRequestCoverAsync(
            $"playlist-{playlist.Id}",
            dataUri
        );

        if (saved is not null)
        {
            playlist.Cover = saved.Cover;
            playlist._colorPalette = saved.ColorPalette;
        }

        return refusal;
    }

    [HttpPatch]
    [Route("{id:guid}")]
    [Authorize(Policy = MediaPermissionKeys.PlaylistsManage)]
    public async Task<IActionResult> Edit(Guid id, [FromBody] CreatePlaylistRequestDto request)
    {
        Guid userId = User.UserId();
        Playlist? playlist = await MusicRepository.GetPlaylistForEditAsync(id, userId);

        if (playlist is null)
            return NotFoundResponse("Playlist not found");

        (SavedMusicCover saved, IActionResult? refusal) = await ResolveCoverAsync(
            $"playlist-{playlist.Id}",
            request.Cover,
            new(playlist.Cover.OrEmpty(), playlist._colorPalette.OrEmpty())
        );

        if (refusal is not null)
            return refusal;

        int result = await MusicRepository.UpdatePlaylistMetadataAsync(
            id,
            userId,
            request.Name,
            request.Description,
            saved.Cover,
            saved.ColorPalette
        );

        await PlaylistChangedAsync(id);
        return await UpdatedAsync(result, UpdatedMessage, "music", "playlists", id);
    }

    [HttpDelete]
    [Route("{id:guid}")]
    [Authorize(Policy = MediaPermissionKeys.PlaylistsManage)]
    public async Task<IActionResult> Destroy(Guid id)
    {
        int result = await MusicRepository.DeletePlaylistAsync(id, User.UserId());

        if (result == 0)
            return NotFoundResponse("Playlist not found");

        await PublishRefreshAsync("music-playlists");
        await PlaylistChangedAsync(id);

        return Ok(
            new StatusResponseDto<string>
            {
                Data = "Playlist deleted successfully".Localize(),
                Status = "ok",
            }
        );
    }

    [HttpPost]
    [Route("{id:guid}/cover")]
    [Consumes(MultipartForm)]
    [Authorize(Policy = MediaPermissionKeys.MusicManage)]
    public async Task<IActionResult> Cover(Guid id, IFormFile image)
    {
        Playlist? playlist = await MusicRepository.GetPlaylistForCoverAsync(id, User.UserId());

        if (playlist is null)
            return NotFoundResponse("Playlist not found");

        string slug = $"playlist-{playlist.Id}";

        SavedMusicCover saved = await SaveServedCopyAsync(image, slug);

        await MusicRepository.UpdatePlaylistCoverAsync(
            id,
            User.UserId(),
            saved.Cover,
            saved.ColorPalette
        );

        await PublishRefreshAsync("music", "playlists", playlist.Id);
        await PlaylistChangedAsync(playlist.Id);

        playlist._colorPalette = saved.ColorPalette;

        return CoverUpdatedResponse(
            "Playlist cover updated",
            $"/images/music/{slug}.jpg",
            playlist.ColorPalette
        );
    }

    [HttpPost]
    [Route("{id:guid}/tracks")]
    [Authorize(Policy = MediaPermissionKeys.PlaylistsManage)]
    public async Task<IActionResult> AddTrack(
        Guid id,
        [FromBody] CreatePlaylistTrackRequestDto request
    )
    {
        int result = await MusicRepository.AddPlaylistTrackAsync(id, request.Id, User.UserId());

        if (result < 0)
            return NotFoundResponse("Playlist not found");

        await PlaylistChangedAsync(id);
        return await UpdatedAsync(result, UpdatedMessage, "music", "playlists", id);
    }

    [HttpDelete]
    [Route("{id:guid}/tracks/{trackId:guid}")]
    [Authorize(Policy = MediaPermissionKeys.PlaylistsManage)]
    public async Task<IActionResult> RemoveTrack(Guid id, Guid trackId)
    {
        int result = await MusicRepository.RemovePlaylistTrackAsync(id, trackId, User.UserId());

        if (result < 0)
            return NotFoundResponse("Track not found in playlist");

        await PlaylistChangedAsync(id);
        return await UpdatedAsync(result, UpdatedMessage, "music", "playlists", id);
    }
}
