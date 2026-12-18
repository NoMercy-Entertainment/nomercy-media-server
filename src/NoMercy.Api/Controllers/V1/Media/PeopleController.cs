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
using NoMercy.Api.DTOs.Media;
using NoMercy.Api.DTOs.Media.Components;
using NoMercy.Authorization;
using NoMercy.Database.Models.People;
using NoMercy.Database.Queries.People;
using NoMercy.NmSystem.Information;
using NoMercy.Providers.TMDB.Client;
using NoMercy.Providers.TMDB.Models.People;

namespace NoMercy.Api.Controllers.V1.Media;

[ApiController]
[Tags(tags: "Media People")]
[ApiVersion(1.0)]
[Authorize(Policy = MediaPermissionKeys.MediaRead)]
public class PeopleController(
    PersonQueries peopleRepository,
    IPersonMetadataProvider personMetadataProvider,
    IServerConfiguration config,
    ILogger<PeopleController> logger
) : BaseController
{
    [HttpGet]
    [Route("api/v{version:apiVersion}/person")] // match themoviedb.org API
    [ResponseCache(NoStore = true)]
    public async Task<IActionResult> Index([FromQuery] PageRequestDto request)
    {
        Guid userId = User.UserId();

        string language = Language();

        List<PeopleResponseItemDto> people = (
            await peopleRepository.GetPeopleAsync(userId, language, request.Take, request.Page)
        )
            .Select(person => new PeopleResponseItemDto(person))
            .ToList();

        return GetPaginatedResponse(people, request);
    }

    [HttpGet]
    [Route("/api/v{version:apiVersion}/person/{id:int}")] // match themoviedb.org API
    [ResponseCache(NoStore = true)]
    public async Task<IActionResult> Show(
        int id,
        [FromQuery(Name = "version")] string? responseVersion = null
    )
    {
        string country = Country();

        TmdbPersonAppends? personAppends = await FindPersonAsync(id);
        Person? person = await peopleRepository.GetPersonWithCreditsAsync(id);

        if (personAppends is null && person is null)
            return NotFoundResponse("Person not found");

        if ((personAppends?.Adult ?? person!.Adult) && !config.ShowAdultContent)
            return UnauthorizedResponse(
                "Person is adult which is not allowed by the server configuration"
            );

        PersonResponseItemDto item = personAppends switch
        {
            null => new(person!),
            _ => new(personAppends, country, person),
        };

        if (responseVersion == "lolomo")
            return Ok(ComponentResponse.From(PersonPage.Build(item)));

        return Ok(new PersonResponseDto { Data = item });
    }

    // A provider failure is logged and answers null: the stored person answers instead.
    private async Task<TmdbPersonAppends?> FindPersonAsync(int id)
    {
        try
        {
            return await personMetadataProvider.GetPersonAsync(id, default);
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Person metadata provider failed for {PersonId}", id);
            return null;
        }
    }
}
