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
using NoMercy.Authorization;
using NoMercy.Data.Repositories;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Movies;
using NoMercy.Events;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Information;
using NoMercy.Providers.TMDB.Client;
using NoMercy.Providers.TMDB.Models.Movies;
using IJobDispatcher = NoMercy.MediaProcessing.Jobs.IJobDispatcher;

namespace NoMercy.Api.Controllers.V1.Media;

[ApiController]
[Tags(tags: "Media Movies")]
[ApiVersion(1.0)]
[Authorize]
[Route("api/v{version:apiVersion}/movie/{id:int}")] // match themoviedb.org API
public class MoviesController(
    IMovieRepository movieRepository,
    ILibraryRepository libraryRepository,
    IJobDispatcher jobDispatcher,
    IMovieMetadataProvider movieMetadataProvider,
    IServerConfiguration config,
    IEventBus eventBus,
    ILogger<MoviesController> logger
) : TitleController(eventBus, logger, TitleKind.Movie)
{
    [HttpGet]
    [ResponseCache(NoStore = true)]
    public Task<IActionResult> Movie(
        int id,
        [FromQuery(Name = "version")] string? responseVersion = null,
        CancellationToken ct = default
    ) => ReadAsync(read => MovieInfoAsync(read, id, responseVersion, ct));

    private async Task<IActionResult> MovieInfoAsync(
        TitleRequestContext read,
        int id,
        string? responseVersion,
        CancellationToken ct
    )
    {
        Movie? movie = await movieRepository.GetMovieDetailAsync(
            read.UserId,
            id,
            read.Language,
            read.Country,
            ct
        );

        if (movie is not null)
            return InfoResponse(new(movie, read.Country), responseVersion);

        try
        {
            TmdbMovieAppends? movieAppends = await movieMetadataProvider.GetMovieAsync(
                id,
                read.Language,
                ct
            );

            if (movieAppends is null)
                return NotFoundResponse("Movie not found");

            if (movieAppends.Adult && !config.ShowAdultContent)
                return UnauthorizedResponse(
                    "Movie is adult which is not allowed by the server configuration"
                );

            return InfoResponse(new(movieAppends, read.Country), responseVersion);
        }
        catch (Exception)
        {
            return NotFoundResponse("Movie not found");
        }
    }

    [HttpDelete]
    [Authorize(Policy = MediaPermissionKeys.MoviesManage)]
    public async Task<IActionResult> DeleteMovie(int id, CancellationToken ct = default)
    {
        await movieRepository.DeleteAsync(id, ct);
        await PublishDeletedAsync(id);

        return Ok(new StatusResponseDto<string> { Status = "ok", Message = "Movie deleted" });
    }

    [HttpGet]
    [Route("available")]
    public Task<IActionResult> Available(int id, CancellationToken ct = default) =>
        AvailableAsync(userId => movieRepository.GetMovieAvailableAsync(userId, id, ct));

    [HttpGet]
    [Route("watch")]
    public Task<IActionResult> Watch(int id, CancellationToken ct = default) =>
        ReadAsync(read => WatchMovieAsync(read, id, ct));

    private async Task<IActionResult> WatchMovieAsync(
        TitleRequestContext read,
        int id,
        CancellationToken ct
    )
    {
        IEnumerable<VideoPlaylistResponseDto> playlist = (
            await movieRepository.GetMoviePlaylistAsync(
                read.UserId,
                id,
                read.Language,
                read.Country,
                ct
            )
        )
            .Select(movie =>
                VideoPlaylistResponseDto.TryCreate(
                    movie,
                    MediaTypes.MovieMediaType,
                    id,
                    read.Country
                )
            )
            .Where(dto => dto is not null)
            .Select(dto => dto!);

        if (!playlist.Any())
            return NotFoundResponse("Movie not found");

        return Ok(playlist);
    }

    [HttpPost]
    [Route("like")]
    public Task<IActionResult> Like(
        int id,
        [FromBody] LikeRequestDto request,
        CancellationToken ct = default
    ) =>
        LikeAsync(
            userId => movieRepository.LikeMovieAsync(id, userId, request.Value, ct),
            id,
            request.Value,
            ct
        );

    [HttpPost]
    [Route("watch-list")]
    public Task<IActionResult> AddToWatchList(
        int id,
        [FromBody] WatchListRequestDto request,
        CancellationToken ct = default
    ) =>
        WatchListAsync(
            userId => movieRepository.AddToWatchListAsync(id, userId, request.Add, ct),
            request.Add
        );

    [HttpPost]
    [Route("rescan")]
    [Authorize(Policy = MediaPermissionKeys.MoviesManage)]
    public async Task<IActionResult> Rescan(int id, CancellationToken ct = default)
    {
        Movie? movie = await movieRepository.GetMovieForRescanAsync(id, ct);

        if (movie is null)
            return UnprocessableEntityResponse("Movie not found");

        return QueueInBackground(
            () => jobDispatcher.DispatchJob<FileRescanJob>(id, movie.LibraryId),
            "Rescanning {0} for files in the background",
            movie.Title
        );
    }

    [HttpPost]
    [Route("refresh")]
    [Authorize(Policy = MediaPermissionKeys.MoviesManage)]
    public async Task<IActionResult> Refresh(int id, CancellationToken ct = default)
    {
        Movie? movie = await movieRepository.GetMovieForRefreshAsync(id, ct);

        if (movie is null)
            return UnprocessableEntityResponse("Movie not found");

        return QueueInBackground(
            () => jobDispatcher.DispatchJob<MovieImportJob>(id, movie.Library.Id),
            "Refreshing {0} in the background",
            movie.Title
        );
    }

    [HttpPost]
    [Route("add")]
    [Authorize(Policy = MediaPermissionKeys.MoviesManage)]
    public async Task<IActionResult> Add(
        int id,
        [FromQuery] Ulid? libraryId = null,
        CancellationToken ct = default
    )
    {
        (Library? library, IActionResult? refusal) = await ResolveLibraryAsync(libraryId, ct);

        if (library is null)
            return refusal!;

        return QueueInBackground(
            () => jobDispatcher.DispatchJob<MovieImportJob>(id, library.Id),
            "Adding {0} in the background",
            library.Title
        );
    }

    private async Task<(Library? Library, IActionResult? Refusal)> ResolveLibraryAsync(
        Ulid? libraryId,
        CancellationToken ct
    )
    {
        if (libraryId is not null)
        {
            Library? specified = await libraryRepository.GetLibraryByIdLiteAsync(
                libraryId.Value,
                ct
            );

            if (specified is null)
                return (null, NotFoundResponse("Library not found"));

            return (specified, null);
        }

        Library? movieLibrary = await libraryRepository.GetLibraryByTypeAsync(
            MediaTypes.MovieMediaType,
            null,
            ct
        );

        if (movieLibrary is null)
            return (null, UnprocessableEntityResponse("No movie library found"));

        return (movieLibrary, null);
    }
}
