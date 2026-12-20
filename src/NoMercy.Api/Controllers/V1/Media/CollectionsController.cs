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
using NoMercy.Authorization;
using NoMercy.Data.Services;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Queries.Collections;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Events;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Extensions;
using NoMercy.Providers.TMDB.Client;
using NoMercy.Providers.TMDB.Models.Collections;
using IJobDispatcher = NoMercy.MediaProcessing.Jobs.IJobDispatcher;

namespace NoMercy.Api.Controllers.V1.Media;

[ApiController]
[Tags(tags: "Media Collections")]
[ApiVersion(1.0)]
[Authorize]
[Route("api/v{version:apiVersion}/collection/{id:int}")] // match themoviedb.org API
public class CollectionsController(
    CollectionQueries collectionQueries,
    CollectionEdits collectionEdits,
    TitleRemoval titleRemoval,
    ILibraryRepository libraryRepository,
    IJobDispatcher jobDispatcher,
    ICollectionMetadataProvider collectionMetadataProvider,
    IEventBus eventBus,
    ILogger<CollectionsController> logger
) : TitleController(eventBus, logger, TitleKind.Collection)
{
    [HttpGet]
    [Route("/api/v{version:apiVersion}/collection")]
    [ResponseCache(NoStore = true)]
    public Task<IActionResult> Collections(
        [FromQuery] PageRequestDto request,
        CancellationToken ct = default
    ) => ReadAsync(read => CollectionsPageAsync(read, request, ct));

    private async Task<IActionResult> CollectionsPageAsync(
        TitleRequestContext read,
        PageRequestDto request,
        CancellationToken ct
    )
    {
        List<CollectionListDto> collectionDtos = await collectionQueries.GetCollectionsListAsync(
            read.UserId,
            read.Language,
            read.Country,
            request.Take,
            request.Page,
            ct
        );

        List<CardData> cards = collectionDtos.Select(dto => new CardData(dto)).ToList();

        if (request.Version != "lolomo")
            return Ok(ComponentResponse.From(CollectionsGrid(cards)));

        return Ok(ComponentResponse.From(LolomoPage("collections", LetterCarousels(cards))));
    }

    private static ComponentEnvelope CollectionsGrid(List<CardData> cards) =>
        Component.Grid().WithItems(cards.Select(card => Component.Card().WithData(card)));

    private static List<ComponentEnvelope> LetterCarousels(List<CardData> cards) =>
        Letters.Select((letter, index) => LetterCarousel(cards, letter, index)).ToList();

    private static ComponentEnvelope LetterCarousel(List<CardData> cards, string letter, int index)
    {
        IEnumerable<CardData> letterCards = cards
            .Where(card => AlphaBucket.Matches(card.TitleSort, letter))
            .OrderBy(card => card.TitleSort);

        return Component
            .Carousel()
            .WithId(letter)
            .WithTitle(letter)
            .WithNavigation(
                index switch
                {
                    0 => null,
                    _ => Letters[index - 1],
                },
                (index == Letters.Length - 1) switch
                {
                    true => null,
                    false => Letters[index + 1],
                }
            )
            .WithItems(letterCards.Select(card => Component.Card().WithData(card)))
            .Build();
    }

    [HttpGet]
    [ResponseCache(NoStore = true)]
    public Task<IActionResult> Collection(
        int id,
        [FromQuery(Name = "version")] string? responseVersion = null,
        CancellationToken ct = default
    ) => ReadAsync(read => CollectionInfoAsync(read, id, responseVersion, ct));

    private async Task<IActionResult> CollectionInfoAsync(
        TitleRequestContext read,
        int id,
        string? responseVersion,
        CancellationToken ct
    )
    {
        Collection? collection = await collectionQueries.GetCollectionAsync(
            read.UserId,
            id,
            read.Language,
            read.Country,
            ct
        );

        if (
            collection is not null
            && collection.CollectionMovies.Count > 0
            && collection.Images.Count > 0
        )
            return CollectionInfoResponse(new(collection), responseVersion);

        TmdbCollectionAppends? collectionAppends = await TryProviderAsync(() =>
            collectionMetadataProvider.GetCollectionAsync(id, read.Language, ct)
        );

        if (collectionAppends is null)
        {
            // TMDB has nothing: a partly stored collection still answers.
            if (collection is null)
                return NotFoundResponse("Collection not found");

            return CollectionInfoResponse(new(collection), responseVersion);
        }

        return CollectionInfoResponse(new(collectionAppends), responseVersion);
    }

    private IActionResult CollectionInfoResponse(
        CollectionResponseItemDto item,
        string? responseVersion
    ) =>
        responseVersion switch
        {
            "lolomo" => Ok(ComponentResponse.From(InfoPage.Build(item))),
            _ => Ok(new CollectionResponseDto { Data = item }),
        };

    [HttpGet]
    [Route("available")]
    // The query only returns a collection that has a movie with a stored file.
    public Task<IActionResult> Available(int id, CancellationToken ct = default) =>
        AvailableAsync(async userId =>
            await collectionQueries.GetAvailableCollectionAsync(userId, id, ct) is not null
        );

    [HttpGet]
    [Route("watch")]
    public Task<IActionResult> Watch(int id, CancellationToken ct = default) =>
        ReadAsync(read => WatchCollectionAsync(read, id, ct));

    [HttpPost]
    [Route("like")]
    public Task<IActionResult> Like(
        int id,
        [FromBody] LikeRequestDto request,
        CancellationToken ct = default
    ) =>
        LikeAsync(
            userId => collectionEdits.LikeAsync(id, userId, request.Value, ct),
            id,
            request.Value,
            ct
        );

    private async Task<IActionResult> WatchCollectionAsync(
        TitleRequestContext read,
        int id,
        CancellationToken ct
    )
    {
        Collection? collection = await collectionQueries.GetCollectionPlaylistAsync(
            read.UserId,
            id,
            read.Language,
            read.Country,
            ct
        );

        if (collection is null)
            return NotFoundResponse("Collection not found");

        return Ok(
            collection
                .CollectionMovies.Where(movie => movie.Movie.VideoFiles.Any(v => v.Folder != null))
                .Select(
                    (movie, index) =>
                        VideoPlaylistResponseDto.TryCreate(
                            movie.Movie,
                            "collection",
                            id,
                            read.Country,
                            index + 1,
                            collection
                        )
                )
                .Where(dto => dto is not null)
                .Select(dto => dto!)
        );
    }

    [HttpPost]
    [Route("watch-list")]
    public Task<IActionResult> AddToWatchList(
        int id,
        [FromBody] WatchListRequestDto request,
        CancellationToken ct = default
    ) =>
        WatchListAsync(
            userId => collectionEdits.AddToWatchListAsync(id, userId, request.Add, ct),
            request.Add
        );

    [HttpDelete]
    [Authorize(Policy = MediaPermissionKeys.CollectionsManage)]
    public async Task<IActionResult> DeleteMovie(int id, CancellationToken ct = default)
    {
        await PublishDeletedAsync(id, await titleRemoval.DeleteCollectionAsync(id, ct));

        return Ok(new StatusResponseDto<string> { Status = "ok", Message = "Movie deleted" });
    }

    [HttpPost]
    [Route("rescan")]
    [Authorize(Policy = MediaPermissionKeys.CollectionsManage)]
    public async Task<IActionResult> Rescan(int id, CancellationToken ct = default)
    {
        Collection? collection = await collectionQueries.GetCollectionForRescanAsync(id, ct);

        if (collection is null)
            return UnprocessableEntityResponse("Collection not found");

        return QueueInBackground(
            () => DispatchPerMovie<FileRescanJob>(collection),
            "Rescanning {0} for files in the background",
            collection.Title
        );
    }

    [HttpPost]
    [Route("refresh")]
    [Authorize(Policy = MediaPermissionKeys.CollectionsManage)]
    public Task<IActionResult> Refresh(int id, CancellationToken ct = default) =>
        QueueImportAsync(
            id,
            "Refreshing {0} in the background",
            collection => collection.Title,
            ct
        );

    [HttpPost]
    [Route("add")]
    [Authorize(Policy = MediaPermissionKeys.CollectionsManage)]
    public async Task<IActionResult> Add(int id, CancellationToken ct = default)
    {
        Library? library = await libraryRepository.GetLibraryByTypeAsync(
            MediaTypes.MovieMediaType,
            ct: ct
        );

        if (library is null)
            return UnprocessableEntityResponse("No movie library found");

        return await QueueImportAsync(id, "Adding {0} in the background", _ => library.Title, ct);
    }

    private async Task<IActionResult> QueueImportAsync(
        int id,
        string message,
        Func<Collection, string> titleOf,
        CancellationToken ct
    )
    {
        Collection? collection = await collectionQueries.GetCollectionWithMovieLibrariesAsync(
            id,
            ct
        );

        if (collection is null)
            return UnprocessableEntityResponse("Collection not found");

        return QueueInBackground(
            () => DispatchPerMovie<MovieImportJob>(collection),
            message,
            titleOf(collection)
        );
    }

    private void DispatchPerMovie<TJob>(Collection collection)
        where TJob : AbstractMediaJob, new()
    {
        foreach (CollectionMovie collectionMovie in collection.CollectionMovies)
            jobDispatcher.DispatchJob<TJob>(
                collectionMovie.MovieId,
                collectionMovie.Movie.LibraryId
            );
    }
}
