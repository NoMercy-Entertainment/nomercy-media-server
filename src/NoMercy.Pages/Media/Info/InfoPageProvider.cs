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

using NoMercy.Database.Queries.People;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Extensions;
using NoMercy.NmSystem.Information;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.Pages.Media.Cards;
using NoMercy.Providers.TMDB.Client;
using NoMercy.Providers.TMDB.Models.Movies;
using NoMercy.Providers.TMDB.Models.Shared;
using NoMercy.Providers.TMDB.Models.TV;
using Serilog.Events;

namespace NoMercy.Pages.Media.Info;

/// <summary>
/// Page data for the viewer of the request; empty or null for a title the viewer cannot see.
/// </summary>
public sealed class InfoPageProvider(
    TitleInfoQueries infoQueries,
    TitleQueries titleQueries,
    TitleHeadQueries headQueries,
    SeasonEpisodeQueries episodeQueries,
    IMovieMetadataProvider movieMetadata,
    ITvShowMetadataProvider showMetadata,
    IServerConfiguration config
)
{
    public Task<TitleCardRow?> Title(string kind, int id, CancellationToken ct) =>
        infoQueries.Title(kind, id, ct);

    /// <summary>The hero of a title; a movie or show not held here comes from TMDB, adult only if allowed.</summary>
    public async Task<InfoHeroRow?> Hero(string kind, int id, string language, CancellationToken ct)
    {
        InfoHeroRow? held = await infoQueries.Hero(kind, id, ct);

        return (held, kind) switch
        {
            ({ } row, _) => row,
            (null, MediaTypes.MovieMediaType) => await RemoteMovie(id, language, ct),
            (null, MediaTypes.TvMediaType) => await RemoteShow(id, language, ct),
            _ => null,
        };
    }

    private async Task<InfoHeroRow?> RemoteMovie(int id, string language, CancellationToken ct)
    {
        TmdbMovieAppends? movie = await TryRemote(
            MediaTypes.MovieMediaType,
            id,
            () => movieMetadata.GetMovieAsync(id, language, ct),
            ct
        );

        return movie switch
        {
            null => null,
            { Adult: true } when !config.ShowAdultContent => null,
            _ => RemoteHero(
                new(
                    MediaTypes.MovieMediaType,
                    movie.Id,
                    movie.Title,
                    movie.ReleaseDate,
                    movie.Runtime * 60,
                    1,
                    movie,
                    movie.ImdbId,
                    null,
                    movie.Genres
                )
            ),
        };
    }

    private async Task<InfoHeroRow?> RemoteShow(int id, string language, CancellationToken ct)
    {
        TmdbTvShowAppends? show = await TryRemote(
            MediaTypes.TvMediaType,
            id,
            () => showMetadata.GetTvShowAsync(id, language, ct),
            ct
        );

        return show switch
        {
            null => null,
            { Adult: true } when !config.ShowAdultContent => null,
            _ => RemoteHero(
                new(
                    MediaTypes.TvMediaType,
                    show.Id,
                    show.Name,
                    show.FirstAirDate,
                    (show.EpisodeRunTime?.FirstOrDefault() ?? 0) * 60,
                    show.NumberOfEpisodes,
                    show,
                    show.ExternalIds.ImdbId,
                    show.ExternalIds.TvdbId?.ToString(),
                    show.Genres
                )
            ),
        };
    }

    // A provider that is down is the same answer as a title that is not there, as the old endpoint gives.
    // The failure is logged: it is the only trace of why a title is missing.
    private static async Task<T?> TryRemote<T>(
        string kind,
        int id,
        Func<Task<T?>> lookup,
        CancellationToken ct
    )
        where T : class
    {
        try
        {
            return await lookup();
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            Logger.MovieDb($"TMDB {kind} {id} failed: {e.Message}", LogEventLevel.Warning);
            return null;
        }
    }

    /// <summary>What a movie and a show from TMDB share on the hero.</summary>
    private sealed record RemoteTitle(
        string Kind,
        int Id,
        string Title,
        DateTime? Released,
        int DurationSeconds,
        int NumberOfItems,
        TmdbBase Details,
        string? ImdbId,
        string? TvdbId,
        TmdbGenre[] Genres
    );

    // Nothing of the viewer's own is known for a title the server does not hold, and it cannot play.
    private static InfoHeroRow RemoteHero(RemoteTitle title) =>
        new(
            new TitleCardRow
            {
                Kind = title.Kind,
                Id = title.Id,
                Title = title.Title,
                TitleSort = title.Title.TitleSort(title.Released),
                Overview = title.Details.Overview,
                Poster = title.Details.PosterPath,
                Backdrop = title.Details.BackdropPath,
                HaveItems = 0,
                NumberOfItems = title.NumberOfItems,
            },
            new TitleHeadFacts
            {
                Year = title.Released?.Year ?? 0,
                DurationSeconds = title.DurationSeconds,
                VoteAverage = title.Details.VoteAverage,
                ImdbId = title.ImdbId,
                TvdbId = title.TvdbId,
                Genres =
                [
                    .. title
                        .Genres.Select(genre =>
                            genre.Name switch
                            {
                                { } name => new HeadTag(genre.Id, name, null),
                                _ => null,
                            }
                        )
                        .OfType<HeadTag>(),
                ],
            },
            OnWatchList: false,
            Watched: false,
            Available: false,
            Lists: [],
            NextUp: null,
            Backdrop: null
        );

    public Task<TitleHeadFacts?> Facts(string kind, int id, CancellationToken ct) =>
        headQueries.Facts(kind, id, ct);

    public Task<bool> IsLiked(string kind, int id, CancellationToken ct) =>
        titleQueries.IsLiked(kind, id, ct);

    public Task<bool> OnWatchList(string kind, int id, CancellationToken ct) =>
        infoQueries.OnWatchList(kind, id, ct);

    public Task<List<PersonRow>> Cast(string kind, int id, CancellationToken ct) =>
        infoQueries.Cast(kind, id, ct);

    public Task<List<PersonRow>> Crew(string kind, int id, CancellationToken ct) =>
        infoQueries.Crew(kind, id, ct);

    public Task<List<PersonRow>> WriterAndDirector(string kind, int id, CancellationToken ct) =>
        infoQueries.WriterAndDirector(kind, id, ct);

    public Task<List<TitlePicture>> Images(
        string kind,
        int id,
        string type,
        CancellationToken ct
    ) => infoQueries.Images(kind, id, type, ct);

    public async Task<ShowSeasons> Seasons(int showId, bool withNextUp, CancellationToken ct)
    {
        List<SeasonRow> seasons = await infoQueries.Seasons(MediaTypes.TvMediaType, showId, ct);
        List<EpisodeRow> episodes = await episodeQueries.Episodes(showId, null, ct);
        ContinueTarget? nextUp = null;

        if (withNextUp)
            nextUp = await infoQueries.NextUp(MediaTypes.TvMediaType, showId, ct);

        return new(seasons, episodes, nextUp);
    }

    public Task<List<TitleCardRow>> Related(
        RelatedKind related,
        string kind,
        int id,
        CancellationToken ct
    ) => infoQueries.Related(related, kind, id, ct);
}
