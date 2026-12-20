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
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Database.Queries.TvShows;
using NoMercy.Events;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.MediaProcessing.Shows;
using NoMercy.NmSystem.Extensions;
using NoMercy.Providers.TMDB.Client;
using NoMercy.Providers.TMDB.Models.TV;
using IJobDispatcher = NoMercy.MediaProcessing.Jobs.IJobDispatcher;

namespace NoMercy.Api.Controllers.V1.Media;

[ApiController]
[Tags(tags: "Media TV Shows")]
[ApiVersion(1.0)]
[Authorize]
[Route("api/v{version:apiVersion}/tv/{id:int}")] // match themoviedb.org API
public class TvShowsController(
    TvShowQueries tvShowQueries,
    TvShowEdits tvShowEdits,
    TitleRemoval titleRemoval,
    ILibraryRepository libraryRepository,
    IJobDispatcher jobDispatcher,
    ITvShowMetadataProvider tvShowMetadataProvider,
    IEventBus eventBus,
    IMediaTypeClassifier mediaTypeClassifier,
    ILogger<TvShowsController> logger
) : TitleController(eventBus, logger, TitleKind.TvShow)
{
    [HttpGet]
    // Never stored: a rescan changes this per-user answer, and the RefreshLibrary
    // refetch must reach the server instead of the browser cache.
    [ResponseCache(NoStore = true)]
    public Task<IActionResult> Tv(
        int id,
        [FromQuery(Name = "version")] string? responseVersion = null,
        CancellationToken ct = default
    ) => ReadAsync(read => TvInfoAsync(read, id, responseVersion, ct));

    private async Task<IActionResult> TvInfoAsync(
        TitleRequestContext read,
        int id,
        string? responseVersion,
        CancellationToken ct
    )
    {
        TvDetail? tvDetail = await tvShowQueries.GetTvAsync(
            read.UserId,
            id,
            read.Language,
            read.Country,
            ct
        );

        if (tvDetail is not null)
            return InfoResponse(
                new(tvDetail.Tv, read.Country, tvDetail.Similars, tvDetail.Recommendations),
                responseVersion
            );

        TmdbTvShowAppends? tvShowAppends = await TryProviderAsync(() =>
            tvShowMetadataProvider.GetTvShowAsync(id, read.Language, ct)
        );

        if (tvShowAppends is null)
            return NotFoundResponse("Tv show not found");

        return InfoResponse(new(tvShowAppends, read.Country), responseVersion);
    }

    [HttpDelete]
    [Authorize(Policy = MediaPermissionKeys.TvManage)]
    public async Task<IActionResult> DeleteTv(int id, CancellationToken ct = default)
    {
        await PublishDeletedAsync(id, await titleRemoval.DeleteShowAsync(id, ct));

        return Ok(new StatusResponseDto<string> { Status = "ok", Message = "Show deleted" });
    }

    [HttpGet]
    [Route("available")]
    public Task<IActionResult> Available(int id, CancellationToken ct = default) =>
        AvailableAsync(userId => tvShowQueries.GetTvAvailableAsync(userId, id, ct));

    [HttpGet]
    [Route("watch")]
    public Task<IActionResult> Watch(int id, CancellationToken ct = default) =>
        ReadAsync(read => WatchShowAsync(read, id, ct));

    private async Task<IActionResult> WatchShowAsync(
        TitleRequestContext read,
        int id,
        CancellationToken ct
    )
    {
        Tv? tv = await tvShowQueries.GetPlaylistAsync(
            read.UserId,
            id,
            read.Language,
            read.Country,
            ct
        );

        if (tv is null)
            return NotFoundResponse("Tv show not found");

        VideoPlaylistResponseDto[] episodes = SeasonPlaylist(tv, id, read.Country, season =>
            season.SeasonNumber > 0
        );

        VideoPlaylistResponseDto[] extras = SeasonPlaylist(tv, id, read.Country, season =>
            season.SeasonNumber == 0
        );

        VideoPlaylistResponseDto[] result =
        [
            .. episodes.Concat(extras).Where(episode => episode.Id != 0),
        ];

        return Ok(result);
    }

    private static VideoPlaylistResponseDto[] SeasonPlaylist(
        Tv tv,
        int id,
        string country,
        Func<Season, bool> include
    ) =>
        [
            .. tv
                .Seasons.Where(include)
                .SelectMany(season => season.Episodes)
                .Select(episode => VideoPlaylistResponseDto.TryCreate(episode, "tv", id, country))
                .Where(dto => dto is not null)
                .Select(dto => dto!),
        ];

    [HttpPost]
    [Route("like")]
    public Task<IActionResult> Like(
        int id,
        [FromBody] LikeRequestDto request,
        CancellationToken ct = default
    ) =>
        LikeAsync(
            userId => tvShowEdits.LikeAsync(id, userId, request.Value, ct),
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
            userId => tvShowEdits.AddToWatchListAsync(id, userId, request.Add, ct),
            request.Add
        );

    [HttpPost]
    [Route("rescan")]
    [Authorize(Policy = MediaPermissionKeys.TvManage)]
    public async Task<IActionResult> Rescan(int id, CancellationToken ct = default)
    {
        Tv? tv = await tvShowQueries.GetTvWithLibraryAsync(id, ct);

        if (tv is null)
            return UnprocessableEntityResponse("Tv show not found");

        return QueueInBackground(
            () => jobDispatcher.DispatchJob<FileRescanJob>(id, tv.LibraryId),
            "Rescanning {0} for files in the background",
            tv.Title
        );
    }

    [HttpPost]
    [Route("refresh")]
    [Authorize(Policy = MediaPermissionKeys.TvManage)]
    public async Task<IActionResult> Refresh(
        int id,
        [FromQuery] Ulid? libraryId = null,
        CancellationToken ct = default
    )
    {
        Tv? tv = await tvShowQueries.GetTvWithLibraryAsync(id, ct);

        if (tv is null)
            return UnprocessableEntityResponse("Tv show not found");

        (Ulid? targetLibraryId, IActionResult? refusal) = await ResolveRefreshLibraryAsync(
            id,
            tv,
            libraryId,
            ct
        );

        if (targetLibraryId is null)
            return refusal!;

        // The owner pressed add, so the link records that. A show with nothing
        // on disk yet is still a show they asked for, and the listing shows it.
        jobDispatcher.DispatchJob(ManualShowImport(id, targetLibraryId.Value));

        return OkStatus("Refreshing {0} data in background", tv.Title);
    }

    private async Task<(Ulid? LibraryId, IActionResult? Refusal)> ResolveRefreshLibraryAsync(
        int id,
        Tv tv,
        Ulid? libraryId,
        CancellationToken ct
    )
    {
        if (libraryId is not null)
        {
            (Library? specified, IActionResult? refusal) = await FindSpecifiedLibraryAsync(
                libraryId.Value,
                ct
            );

            return (specified?.Id, refusal);
        }

        // A show already stored stays in its library when TMDB cannot answer.
        (bool found, string? mediaType) = await ClassifyShowAsync(id, ct);
        if (!found)
            return (tv.Library.Id, null);

        // null means the classification lookup was inconclusive, not "confirmed
        // not anime" — skip reclassification and keep the show where it already
        // is rather than bounce it on a lookup failure.
        Library? tvLibrary = mediaType switch
        {
            not null => await libraryRepository.GetLibraryByTypeAsync(mediaType, "tv", ct),
            _ => null,
        };

        return (tvLibrary?.Id ?? tv.Library.Id, null);
    }

    [HttpPost]
    [Route("add")]
    [Authorize(Policy = MediaPermissionKeys.TvManage)]
    public async Task<IActionResult> Add(
        int id,
        [FromQuery] Ulid? libraryId = null,
        CancellationToken ct = default
    )
    {
        (Library? library, IActionResult? refusal) = await ResolveAddLibraryAsync(
            id,
            libraryId,
            ct
        );

        if (library is null)
            return refusal!;

        return QueueInBackground(
            () => jobDispatcher.DispatchJob(ManualShowImport(id, library.Id)),
            "Adding {0} in the background",
            library.Title
        );
    }

    private static ShowImportJob ManualShowImport(int id, Ulid libraryId) =>
        new()
        {
            Id = id,
            LibraryId = libraryId,
            AddedBy = LibraryLinkOrigin.Manual,
        };

    private async Task<(Library? Library, IActionResult? Refusal)> ResolveAddLibraryAsync(
        int id,
        Ulid? libraryId,
        CancellationToken ct
    )
    {
        if (libraryId is not null)
            return await FindSpecifiedLibraryAsync(libraryId.Value, ct);

        (bool found, string? mediaType) = await ClassifyShowAsync(id, ct);
        if (!found)
            return (null, NotFoundResponse("Tv show not found"));

        // No existing placement to fall back to for a brand-new show, so an
        // inconclusive lookup defaults to "tv" the same way a confirmed "not
        // anime" already does.
        Library? library = await libraryRepository.GetLibraryByTypeAsync(
            mediaType ?? "tv",
            "tv",
            ct
        );

        if (library is null)
            return (null, UnprocessableEntityResponse("No Tv library found"));

        return (library, null);
    }

    private async Task<(Library? Library, IActionResult? Refusal)> FindSpecifiedLibraryAsync(
        Ulid libraryId,
        CancellationToken ct
    )
    {
        Library? specified = await libraryRepository.GetLibraryByIdLiteAsync(libraryId, ct);

        if (specified is null)
            return (null, NotFoundResponse("Library not found"));

        return (specified, null);
    }

    [HttpGet]
    [Route("missing")]
    public async Task<IActionResult> Missing(int id, CancellationToken ct = default)
    {
        Guid userId = User.UserId();
        if (!AuthPolicy.Holds(User, MediaPermissionKeys.MediaRead))
            return UnauthorizedResponse("You do not have permission to view library");
        string language = Language();

        IEnumerable<Episode> episodes = await tvShowQueries.GetMissingLibraryShows(
            userId,
            id,
            language,
            ct
        );

        List<IGrouping<long, MissingEpisodeDto>> concat =
        [
            .. episodes
                .Select(episode => new MissingEpisodeDto(episode))
                .OrderBy(episode => episode.SeasonNumber)
                .ThenBy(episode => episode.EpisodeNumber)
                .GroupBy(episode => episode.SeasonNumber),
        ];

        if (concat.Count == 0)
        {
            SeasonCardData noItems = new()
            {
                Id = 0,
                Title = "No missing episodes",
                SeasonNumber = 0,
                EpisodeNumber = 0,
                Overview = "There are no missing episodes in this season.",
                Available = false,
            };

            return Ok(
                ComponentResponse.From(
                    Component
                        .Grid()
                        .WithId("missing-episodes-empty")
                        .WithItems(Component.SeasonCard(noItems).WithWatch().Build())
                )
            );
        }

        return Ok(
            ComponentResponse.From(
                Component
                    .List()
                    .WithId("missing-episodes")
                    .WithItems(
                        concat.SelectMany(seasonGroup =>
                            new ComponentEnvelope[]
                            {
                                // Season title component
                                Component
                                    .SeasonTitle(new((int)seasonGroup.Key, seasonGroup.Count()))
                                    .WithId($"season-{seasonGroup.Key}-title"),
                                // Episodes grid for this season
                                Component
                                    .Grid()
                                    .WithId($"season-{seasonGroup.Key}-episodes")
                                    .WithProperties(new() { { "paddingTop", 16 } })
                                    .WithItems(
                                        seasonGroup.Select(episode =>
                                            Component.SeasonCard(new(episode)).WithWatch()
                                        )
                                    ),
                            }
                        )
                    )
            )
        );
    }

    /// <summary>
    /// The library type TMDB's details suggest for a show. Found is false when TMDB
    /// does not know the show; a null media type means the lookup was inconclusive.
    /// </summary>
    private async Task<(bool Found, string? MediaType)> ClassifyShowAsync(
        int id,
        CancellationToken ct
    )
    {
        TmdbTvShowDetails? show = await TryProviderAsync(() =>
            tvShowMetadataProvider.GetTvShowDetailsAsync(id, ct)
        );
        if (show is null)
            return (false, null);

        string? mediaType = await mediaTypeClassifier.ClassifyAsync(
            show.Name,
            show.FirstAirDate.ParseYear(),
            show.OriginCountry
        );
        return (true, mediaType);
    }
}
