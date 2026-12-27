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
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using NoMercy.Api.DTOs.Common;
using NoMercy.Api.DTOs.Media;
using NoMercy.Api.DTOs.Media.Components;
using NoMercy.Api.DTOs.Music;
using NoMercy.Authorization;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Queries.Music;
using NoMercy.Events;
using NoMercy.Events.Music;
using NoMercy.MediaProcessing.Images;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Api.Controllers.V1.Music;

[ApiController]
[Tags("Music Albums")]
[Authorize(Policy = MediaPermissionKeys.MusicRead)]
[Route("api/v{version:apiVersion}/music/albums")]
public class AlbumsController(
    ILogger<AlbumsController> logger,
    IMusicRepository musicRepository,
    IEventBus eventBus,
    IJobDispatcher jobDispatcher,
    IMusicCoverStore coverStore
) : MusicEntityController(logger, musicRepository, eventBus, jobDispatcher, coverStore)
{
    [HttpGet]
    [Route("/api/v{version:apiVersion}/music/albums/letter/{letter}")]
    public Task<IActionResult> Index(string letter, [FromQuery] PageRequestDto request) =>
        WithMusicReadAsync(userId => LettersAsync(userId, letter, request.Version));

    private async Task<IActionResult> LettersAsync(Guid userId, string letter, string? version)
    {
        string language = Language();

        if (IsAllLettersRequest(letter, version))
            return AllLettersResponse(
                "Albums",
                await MusicRepository.GetAllAlbumCardsAsync(userId, language),
                album => album.Name,
                AlbumCard
            );

        return LetterResponse(
            "Albums",
            letter,
            version,
            await MusicRepository.GetAlbumCardsAsync(userId, letter, language),
            AlbumCard
        );
    }

    private static ComponentEnvelope AlbumCard(AlbumCardDto album) =>
        Component.MusicCard(new MusicCardData(album));

    [HttpGet]
    [Route("{id:guid}")]
    public Task<IActionResult> Show(Guid id) =>
        WithMusicReadAsync(async userId =>
        {
            string language = Language();

            Album? album = await MusicRepository.GetAlbumAsync(userId, id);

            if (album is null)
                return NotFoundResponse("Albums not found");

            QueueMissingColorPalette("album", album.Id, album._colorPalette);

            return Ok(new AlbumResponseDto { Data = new(album, language) });
        });

    [HttpPost]
    [Route("{id:guid}/like")]
    public Task<IActionResult> Like(Guid id, [FromBody] LikeRequestDto request) =>
        WithMusicReadAsync(async userId =>
        {
            Album? album = await MusicRepository.GetAlbumAsync(userId, id);

            if (album is null)
                return UnprocessableEntityResponse("Albums not found");

            await MusicRepository.LikeAlbumAsync(userId, album, request.Value);

            return await PublishLikedAsync(userId, "album", album.Id, album.Name, request.Value);
        });

    [HttpPost]
    [Route("{id:guid}/rescan")]
    [Authorize(Policy = MediaPermissionKeys.MusicManage)]
    public async Task<IActionResult> Rescan(Guid id)
    {
        Album? album = await MusicRepository.GetAlbumWithLibraryFolderAsync(id);
        if (album is null)
            return NotFoundResponse("Album not found");

        JobDispatcher.DispatchJob<AudioImportJob>(
            album.LibraryId,
            album.FolderId,
            album.Id,
            album.HostFolder
        );

        return Ok(
            new StatusResponseDto<string>
            {
                Status = "ok",
                Message = "Rescan started",
                Args = [],
            }
        );
    }

    [HttpPatch]
    [Route("{id:guid}")]
    [Authorize(Policy = MediaPermissionKeys.MusicManage)]
    public async Task<IActionResult> Edit(Guid id, [FromBody] CreatePlaylistRequestDto request)
    {
        Album? album = await MusicRepository.GetAlbumForEditAsync(id);

        if (album is null)
            return NotFoundResponse("Album not found");

        (SavedMusicCover saved, IActionResult? refusal) = await ResolveCoverAsync(
            $"album-{album.Id}",
            request.Cover,
            new(album.Cover.OrEmpty(), album._colorPalette.OrEmpty())
        );

        if (refusal is not null)
            return refusal;

        int result = await MusicRepository.UpdateAlbumMetadataAsync(
            id,
            request.Name,
            request.Description,
            saved.Cover,
            saved.ColorPalette
        );

        await AlbumEditedAsync(album);
        return await UpdatedAsync(result, "Album updated successfully", "music", "album", id);
    }

    private Task AlbumEditedAsync(Album album) =>
        EventBus.PublishAsync(
            new MusicAlbumEditedEvent { LibraryId = album.LibraryId, AlbumId = album.Id }
        );

    [HttpPost]
    [Route("{id:guid}/cover")]
    [Consumes(MultipartForm)]
    [Authorize(Policy = MediaPermissionKeys.MusicManage)]
    public async Task<IActionResult> Cover(Guid id, IFormFile image)
    {
        Album? album = await MusicRepository.GetAlbumWithLibraryFolderAsync(id);

        if (album is null)
            return NotFoundResponse("Album not found");

        if (!await SaveLibraryCopyAsync(image, album.LibraryFolder, album.HostFolder, "cover.jpg"))
            return UnprocessableEntityResponse("Album library folder not found");

        SavedMusicCover saved = await SaveServedCopyAsync(image, $"album-{album.Id}");

        await MusicRepository.UpdateAlbumCoverAsync(id, saved.Cover, saved.ColorPalette);

        album._colorPalette = saved.ColorPalette;
        await AlbumEditedAsync(album);

        return CoverUpdatedResponse(
            "Album cover updated",
            $"/images/music{saved.Cover}",
            album.ColorPalette
        );
    }
}
