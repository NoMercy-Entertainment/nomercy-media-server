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

/*
 * This file is part of the NoMercy Entertainment application.
 * Copyright (c) NoMercy Entertainment. All rights reserved.
 * Licensed under the MIT License.
 */

using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NoMercy.Api.DashboardWrites;
using NoMercy.Api.DTOs.Common;
using NoMercy.Api.DTOs.Dashboard;
using NoMercy.Authorization;
using NoMercy.Data.Services;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Queries.Inbox;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Events;
using NoMercy.Events.Inbox;
using NoMercy.MediaProcessing.Inbox;
using NoMercy.Pages.Dashboard.Actions;

namespace NoMercy.Api.Controllers.V1.Dashboard.Media;

[ApiController]
[Tags("Dashboard Inbox")]
[ApiVersion(1.0)]
[Authorize(Policy = MediaPermissionKeys.LibraryManage)]
[Route("api/v{version:apiVersion}/dashboard/inbox", Order = 10)]
public class InboxController(
    InboxQueries inboxQueries,
    InboxEdits inboxEdits,
    FolderQueries folderQueries,
    InboxAssigner inboxAssigner,
    IInboxMetadataProbe metadataProbe,
    IEventBus eventBus
) : BaseController
{
    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] string? status)
    {
        List<InboxItem> items = await inboxQueries.GetAllAsync(status, HttpContext.RequestAborted);

        return Ok(new { Data = items.Select(item => new InboxItemDto(item)) });
    }

    [HttpGet("{id:ulid}")]
    public async Task<IActionResult> Show(Ulid id)
    {
        InboxItem? item = await inboxQueries.GetByIdAsync(id, HttpContext.RequestAborted);

        if (item is null)
            return NotFoundResponse("Inbox item not found");

        return Ok(new InboxItemDto(item));
    }

    [HttpGet("{id:ulid}/matches")]
    public async Task<IActionResult> Matches(
        Ulid id,
        [FromQuery] string type,
        [FromQuery] string query
    )
    {
        if (string.IsNullOrWhiteSpace(type))
            return BadRequestResponse("type is required");

        if (string.IsNullOrWhiteSpace(query))
            return BadRequestResponse("query is required");

        CandidateMatch[] candidates;

        switch (type)
        {
            case "movie":
                candidates = await metadataProbe.SearchMoviesAsync(
                    query,
                    null,
                    HttpContext.RequestAborted
                );
                break;

            case "tv":
            case "anime":
                candidates = await metadataProbe.SearchTvAsync(
                    query,
                    null,
                    HttpContext.RequestAborted
                );
                break;

            case "music":
                candidates = [];
                break;

            default:
                return BadRequestResponse(
                    $"Unsupported type '{type}'. Expected: movie, tv, anime, music"
                );
        }

        return Ok(new { Data = candidates });
    }

    [HttpPost("{id:ulid}/assign")]
    public async Task<IActionResult> Assign(Ulid id, [FromBody] InboxAssignRequest request)
    {
        InboxWrites writes = new(inboxQueries, folderQueries, inboxEdits, inboxAssigner, eventBus);
        WriteResult<InboxItem> result = await writes.Assign(
            id,
            new(
                request.Type,
                request.Match,
                request.TargetLibraryId,
                request.TargetFolderId,
                request.TargetProfileId
            ),
            HttpContext.RequestAborted
        );

        if (result.Error is not null)
            return InternalServerErrorResponse(LogUnexpectedFailure(result.Error, result.Message));

        if (!result.IsDone)
            return RefusedResponse(result);

        return Ok(
            new StatusResponseDto<InboxItemDto>
            {
                Status = "ok",
                Message = result.Message,
                Data = new(result.Data!),
            }
        );
    }

    [HttpPost("{id:ulid}/dismiss")]
    public async Task<IActionResult> Dismiss(Ulid id)
    {
        if (!await inboxEdits.DismissAsync(id, HttpContext.RequestAborted))
            return NotFoundResponse("Inbox item not found");

        await eventBus.PublishAsync(
            new InboxItemUpdatedEvent { Id = id.ToString(), Status = InboxEdits.DismissedStatus }
        );

        return Ok(
            new StatusResponseDto<string> { Status = "ok", Message = "Inbox item dismissed." }
        );
    }

    [HttpDelete("{id:ulid}")]
    public async Task<IActionResult> Delete(Ulid id)
    {
        if (!await inboxEdits.DeleteAsync(id, HttpContext.RequestAborted))
            return NotFoundResponse("Inbox item not found");

        return Ok(new StatusResponseDto<string> { Status = "ok", Message = "Inbox item removed." });
    }
}
