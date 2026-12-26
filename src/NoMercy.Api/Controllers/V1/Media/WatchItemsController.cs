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
using NoMercy.Api.Services;
using NoMercy.Authorization;
using NoMercy.Database.Viewers;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Api.Controllers.V1.Media;

/// <summary>The light playlist call of a watch page: the start item and its neighbors first, the rest by cursor.</summary>
[ApiController]
[Tags("Media Watch")]
[ApiVersion(1.0)]
[Authorize]
[Route("api/v{version:apiVersion}/{type:regex(^(movie|tv|collection|specials)$)}/{id}/watch/items")]
public class WatchItemsController(WatchItemsService items) : BaseController
{
    [HttpGet]
    // Never stored: the answer carries this user's progress.
    [ResponseCache(NoStore = true)]
    public async Task<IActionResult> Items(
        string type,
        string id,
        [FromQuery] int? start = null,
        [FromQuery] string? cursor = null,
        CancellationToken ct = default
    )
    {
        if (!AuthPolicy.Holds(User, MediaPermissionKeys.MediaRead))
            return UnauthorizedResponse("You do not have permission to view this title");

        Viewer viewer = new(User.UserId(), Language(), Country());
        WatchItemsResponseDto? answer = await items.Part(type, id, start, cursor, viewer, ct);
        if (answer is null)
            return NotFoundResponse(Missing(type));

        return Ok(answer);
    }

    // The words of the old call of each kind.
    private static string Missing(string type) =>
        type switch
        {
            MediaTypes.TvMediaType => "Tv show not found",
            MediaTypes.CollectionMediaType => "Collection not found",
            MediaTypes.SpecialMediaType => "Special not found",
            _ => "Movie not found",
        };
}
