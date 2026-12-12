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
using NoMercy.Api.DTOs.Media;
using NoMercy.Api.DTOs.Media.Components;
using NoMercy.Api.DTOs.Music;
using NoMercy.Authorization;
using NoMercy.Data.Repositories;
using NoMercy.Database.Models.Music;
using NoMercy.Events;
using NoMercy.MediaProcessing.Images;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Api.Controllers.V1.Music;

[ApiController]
[ApiVersion(1.0)]
[Tags("Music Artists")]
[Authorize(Policy = MediaPermissionKeys.MusicRead)]
[Route("api/v{version:apiVersion}/music/artists")]
public class ArtistsController(
    ILogger<ArtistsController> logger,
    IMusicRepository musicRepository,
    IEventBus eventBus,
    IJobDispatcher jobDispatcher,
    IMusicCoverStore coverStore
) : MusicEntityController(logger, musicRepository, eventBus, jobDispatcher, coverStore)
{
    [HttpGet]
    [Route("/api/v{version:apiVersion}/music/artists/letter/{letter}")]
    public Task<IActionResult> Index(string letter, [FromQuery] PageRequestDto request) =>
        WithMusicReadAsync("view artists", userId => LettersAsync(userId, letter, request.Version));

    private async Task<IActionResult> LettersAsync(Guid userId, string letter, string? version)
    {
        if (IsAllLettersRequest(letter, version))
            return AllLettersResponse(
                "Artists",
                await MusicRepository.GetAllArtistCardsAsync(userId),
                artist => artist.Name,
                ArtistCard
            );

        return LetterResponse(
            "Artists",
            letter,
            version,
            await MusicRepository.GetArtistCardsAsync(userId, letter),
            ArtistCard
        );
    }

    private static ComponentEnvelope ArtistCard(ArtistCardDto artist) =>
        Component.MusicCard(new MusicCardData(artist));

    [HttpGet]
    [Route("{id:guid}")]
    public Task<IActionResult> Show(Guid id) => WithMusicReadAsync("view artists", async userId =>
        {
            Artist? artist = await MusicRepository.GetArtistAsync(userId, id);

            string country = Country();

            if (artist is null)
                return NotFoundResponse("Artist not found");

            QueueMissingColorPalette("artist", artist.Id, artist._colorPalette);

            return Ok(new ArtistResponseDto { Data = new(artist, userId, country) });
        });

    [HttpPost]
    [Route("{id:guid}/like")]
    public Task<IActionResult> Like(Guid id, [FromBody] LikeRequestDto request) =>
        WithMusicReadAsync("like artists", async userId =>
        {
            Artist? artist = await MusicRepository.GetArtistByIdAsync(id);

            if (artist is null)
                return UnprocessableEntityResponse("Artist not found");

            await MusicRepository.LikeArtistAsync(userId, artist, request.Value);

            return await PublishLikedAsync(userId, "artist", artist.Id, artist.Name, request.Value);
        });

    /// <summary>
    /// Nothing ever backfills an existing artist's FanArt images: they're only
    /// ever fetched once, at onboarding, and this stub — despite being the one
    /// endpoint named for exactly this — never actually did anything. An
    /// artist onboarded before <c>FanArtImageManager.Add</c> started persisting
    /// backgrounds/logos/banners (or one whose fetch failed then) stays without
    /// them forever otherwise.
    /// </summary>
    [HttpPost]
    [Route("{id:guid}/rescan")]
    [Authorize(Policy = MediaPermissionKeys.MusicManage)]
    public async Task<IActionResult> Rescan(Guid id)
    {
        Artist? artist = await MusicRepository.GetArtistByIdAsync(id);
        if (artist is null)
            return NotFoundResponse("Artist not found");

        await FanArtImageManager.Add(id, true);

        await PublishRefreshAsync("music", "artist", id);

        return Ok(
            new StatusResponseDto<string>
            {
                Status = "ok",
                Message = "{0} images refreshed",
                Args = [artist.Name],
            }
        );
    }

    [HttpDelete]
    [Route("{id:guid}")]
    [Authorize(Policy = MediaPermissionKeys.MusicManage)]
    public async Task<IActionResult> Destroy(Guid id)
    {
        bool deleted = await MusicRepository.DeleteArtistAsync(id);

        if (!deleted)
            return NotFoundResponse("Artist not found");

        await PublishRefreshAsync("music", "artist");

        return Ok(
            new StatusResponseDto<string>
            {
                Data = "Artist deleted successfully".Localize(),
                Status = "ok",
            }
        );
    }

    [HttpPatch]
    [Route("{id:guid}")]
    [Authorize(Policy = MediaPermissionKeys.MusicManage)]
    public async Task<IActionResult> Edit(Guid id, [FromBody] UpdateMusicMetadataRequestDto request)
    {
        Artist? artist = await MusicRepository.GetArtistForEditAsync(id);

        if (artist is null)
            return NotFoundResponse("Artist not found");

        (SavedMusicCover saved, IActionResult? refusal) = await ResolveCoverAsync(
            $"artist-{artist.Id}",
            request.Cover,
            new(artist.Cover.OrEmpty(), artist._colorPalette.OrEmpty())
        );

        if (refusal is not null)
            return refusal;

        int result = await MusicRepository.UpdateArtistMetadataAsync(
            id,
            request.Name ?? artist.Name,
            request.Description,
            saved.Cover,
            saved.ColorPalette
        );

        return await UpdatedAsync(result, "Artist updated successfully", "music", "artist", id);
    }

    [Authorize(Policy = MediaPermissionKeys.MusicManage)]
    [HttpPost]
    [Route("{id:guid}/cover")]
    [Consumes(MultipartForm)]
    public async Task<IActionResult> Cover(Guid id, IFormFile image)
    {
        Artist? artist = await MusicRepository.GetArtistWithLibraryFolderAsync(id);

        if (artist is null)
            return NotFoundResponse("Artist not found");

        if (
            !await SaveLibraryCopyAsync(
                image,
                artist.LibraryFolder,
                artist.HostFolder,
                artist.Name.ToSlug() + ".jpg"
            )
        )
            return UnprocessableEntityResponse("Artist library folder not found");

        SavedMusicCover saved = await SaveServedCopyAsync(image, $"artist-{artist.Id}");

        await MusicRepository.UpdateArtistCoverAsync(id, saved.Cover, saved.ColorPalette);

        await PublishRefreshAsync("music", "artist", artist.Id);

        artist._colorPalette = saved.ColorPalette;

        return CoverUpdatedResponse(
            "Artist cover updated",
            $"/images/music{saved.Cover}",
            artist.ColorPalette
        );
    }
}
