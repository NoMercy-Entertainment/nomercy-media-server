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
using NoMercy.Api.DTOs.Media;
using NoMercy.Api.Services.Music;
using NoMercy.Api.Services.Video;
using NoMercy.Authorization;
using NoMercy.Data.Repositories;
using NoMercy.Database.Models.Media;
using NoMercy.Encoder.LiveTranscode.Offers;

namespace NoMercy.Api.Controllers.V1.Streaming;

/// <summary>What a player asks per item: the choices for a file, and the tracks of another file of the item.</summary>
[ApiController]
[Tags("Streaming")]
[ApiVersion(1.0)]
[Authorize(Policy = "MediaAccess")]
[Route("api/v{version:apiVersion}/streaming/offers")]
public class PlaybackOffersController(
    IVideoFileRepository videoFiles,
    PlaybackOfferService offerService,
    IMusicRepository musicTracks,
    TrackOfferService trackOfferService
) : BaseController
{
    [HttpGet("track/{id:guid}")]
    public async Task<IActionResult> TrackOffer(Guid id, CancellationToken ct = default)
    {
        Guid userId = User.UserId();
        if (await musicTracks.GetTrackForUserAsync(id, userId, ct) is not { } track)
            return NotFoundResponse("Track not found");

        PlaybackOffer? offer = await trackOfferService.FindOfferAsync(track, userId, ct);
        return offer is null ? NotFoundResponse("There is no offer for this track") : Ok(offer);
    }

    [HttpGet("video/{id:ulid}")]
    public async Task<IActionResult> VideoOffer(Ulid id, CancellationToken ct = default)
    {
        if (await videoFiles.GetForUserWithMetadataAsync(id, User.UserId(), ct) is null)
            return NotFoundResponse("Video file not found");

        Dictionary<Ulid, PlaybackOffer> offers = await offerService.FindAsync([id], ct);
        return offers.TryGetValue(id, out PlaybackOffer? offer)
            ? Ok(offer)
            : NotFoundResponse("There is no offer for this video file");
    }

    [HttpGet("files/{id:ulid}/tracks")]
    public async Task<IActionResult> FileTracks(Ulid id, CancellationToken ct = default)
    {
        VideoFile? file = await videoFiles.GetForUserWithMetadataAsync(id, User.UserId(), ct);
        return file is null
            ? NotFoundResponse("Video file not found")
            : Ok(VideoPlaylistResponseDto.ListTracks(file));
    }
}
