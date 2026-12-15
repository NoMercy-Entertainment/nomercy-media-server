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
using NoMercy.Authorization;
using NoMercy.Data.Repositories;
using NoMercy.Data.Services.SegmentAnalysis;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Queries.Segments;

namespace NoMercy.Api.Controllers.V1.Media;

[ApiController]
[Tags("Media Content Segments")]
[ApiVersion(1.0)]
[Authorize]
[Route("api/v{version:apiVersion}/content-segments")]
public class ContentSegmentsController(
    IContentSegmentRepository repository,
    SegmentQueries queries
) : BaseController
{
    /// <summary>
    /// Paginated overview of every content segment. Handy for the moderator
    /// dashboard when auditing detector output across the library. Filter by
    /// <c>type</c> (Intro / Outro / Recap / Credits) to narrow.
    /// </summary>
    [HttpGet]
    [Authorize(Policy = MediaPermissionKeys.SegmentsManage)]
    public async Task<IActionResult> List(
        [FromQuery] int pageSize = 100,
        [FromQuery] int pageIndex = 0,
        [FromQuery] ContentSegmentType? type = null
    )
    {
        pageSize = Math.Clamp(pageSize, 1, 500);
        if (pageIndex < 0)
            pageIndex = 0;

        CancellationToken ct = HttpContext.RequestAborted;
        List<ContentSegment> segments = await queries.Listed(pageSize, pageIndex, type, ct);
        int total = await queries.Total(type, ct);

        return Ok(
            new
            {
                data = segments,
                meta = new
                {
                    total,
                    pageSize,
                    pageIndex,
                    totalPages = (int)Math.Ceiling((double)total / pageSize),
                },
            }
        );
    }

    /// <summary>
    /// The episode's segments, plus <c>credits_start</c> (where the "next
    /// episode" button may appear) and <c>content_end</c> (where auto-advance
    /// belongs, after any epilogue); each null when unknown. Additive:
    /// <c>data</c> is unchanged.
    /// </summary>
    [HttpGet("episode/{episodeId:int}")]
    [ResponseCache(NoStore = true)]
    [Authorize(Policy = MediaPermissionKeys.MediaRead)]
    public async Task<IActionResult> GetByEpisode(int episodeId)
    {
        List<ContentSegment> segments = await queries.ForEpisode(
            episodeId,
            HttpContext.RequestAborted
        );
        return Ok(
            new
            {
                data = segments,
                credits_start = ContentSegmentTimes.CreditsStart(segments),
                content_end = ContentSegmentTimes.ContentEnd(segments),
            }
        );
    }

    [HttpGet("movie/{movieId:int}")]
    [ResponseCache(NoStore = true)]
    [Authorize(Policy = MediaPermissionKeys.MediaRead)]
    public async Task<IActionResult> GetByMovie(int movieId)
    {
        List<ContentSegment> segments = await queries.ForMovie(
            movieId,
            HttpContext.RequestAborted
        );
        return Ok(
            new
            {
                data = segments,
                credits_start = ContentSegmentTimes.CreditsStart(segments),
                content_end = ContentSegmentTimes.ContentEnd(segments),
            }
        );
    }

    [HttpPost]
    [Authorize(Policy = MediaPermissionKeys.SegmentsManage)]
    public async Task<IActionResult> Create([FromBody] CreateContentSegmentRequest request)
    {
        if (request.EndSeconds <= request.StartSeconds)
            return BadRequestResponse("end_seconds must be greater than start_seconds");

        if (!request.EpisodeId.HasValue && !request.MovieId.HasValue)
            return BadRequestResponse("Either episode_id or movie_id must be set");

        if (request is { EpisodeId: not null, MovieId: not null })
            return BadRequestResponse("Provide exactly one of episode_id / movie_id, not both");

        ContentSegment segment = new()
        {
            EpisodeId = request.EpisodeId,
            MovieId = request.MovieId,
            SegmentType = request.SegmentType,
            StartSeconds = request.StartSeconds,
            EndSeconds = request.EndSeconds,
            Source = request.Source ?? "manual",
            Confidence = request.Confidence ?? 1.0,
        };

        ContentSegment saved = await repository.CreateAsync(segment);
        return Ok(saved);
    }

    [HttpPut("{id}")]
    [Authorize(Policy = MediaPermissionKeys.SegmentsManage)]
    public async Task<IActionResult> Update(
        string id,
        [FromBody] UpdateContentSegmentRequest request
    )
    {
        if (!Ulid.TryParse(id, out Ulid segmentId))
            return BadRequestResponse("Invalid segment id");

        ContentSegment? existing = await repository.GetByIdAsync(segmentId);
        if (existing is null)
            return NotFoundResponse("Content segment not found");

        double startSeconds = request.StartSeconds ?? existing.StartSeconds;
        double endSeconds = request.EndSeconds ?? existing.EndSeconds;
        if (startSeconds < 0 || endSeconds < 0)
            return BadRequestResponse("start_seconds and end_seconds must not be negative");
        if (endSeconds <= startSeconds)
            return BadRequestResponse("end_seconds must be greater than start_seconds");

        ContentSegment? updated = await repository.UpdateAsync(segmentId, seg =>
        {
            if (request.SegmentType.HasValue)
                seg.SegmentType = request.SegmentType.Value;
            if (request.StartSeconds.HasValue)
                seg.StartSeconds = request.StartSeconds.Value;
            if (request.EndSeconds.HasValue)
                seg.EndSeconds = request.EndSeconds.Value;
            if (request.Confidence.HasValue)
                seg.Confidence = request.Confidence.Value;
            // Manual edits flip the source so the next detector run
            // doesn't clobber the user's correction.
            seg.Source = "manual";
        });

        if (updated is null)
            return NotFoundResponse("Content segment not found");

        return Ok(updated);
    }

    [HttpDelete("{id}")]
    [Authorize(Policy = MediaPermissionKeys.SegmentsManage)]
    public async Task<IActionResult> Delete(string id)
    {
        if (!Ulid.TryParse(id, out Ulid segmentId))
            return BadRequestResponse("Invalid segment id");

        bool deleted = await repository.DeleteAsync(segmentId);
        return deleted switch
        {
            true => NoContent(),
            false => NotFoundResponse("Content segment not found"),
        };
    }
}
